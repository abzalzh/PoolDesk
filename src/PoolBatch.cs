using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using static DeskUI;

internal sealed class PoolBatch : DarkForm
{
    internal record Group(string Name, List<Chart> Maps, bool Create);
    internal List<Group> Groups = new();

    internal static List<Group> Plan(Pool pool, IEnumerable<Stage> stages, IEnumerable<string> selected,
        bool split, string target, int mode, CollectionDocument doc)
    {
        var slots = selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var maps = stages.SelectMany(s => s.Maps.Where(m => slots.Count == 0 || slots.Contains(m.Slot?.Trim()))
            .Select(m => m.InRound(s.Name))).ToList();
        if (maps.Count == 0) throw new InvalidOperationException(T("Выбери стадии со слотами.", "Select stages containing these slots."));
        if (split && maps.Any(m=>string.IsNullOrWhiteSpace(m.Slot)))
            throw new InvalidOperationException(T("У некоторых карт нет слота. Выбери слоты для разделения.", "Some maps have no slot. Select specific slots to split."));
        var groups = new List<Group>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var batch in maps.GroupBy(m => split ? m.Slot?.Trim() ?? "" : "", StringComparer.OrdinalIgnoreCase))
        {
            string name = split ? AppSettings.Current.SlotPattern.Replace("{pool}", pool.Name).Replace("{slot}", batch.Key)
                .Replace("{stage}", string.Join(", ", batch.Select(m => m.Round).Distinct())).Trim() : target;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 240 || !names.Add(name.Normalize()))
                throw new InvalidOperationException(T("Проверь имена коллекций и шаблон {slot}.", "Check collection names and the {slot} template."));
            bool exists = CollectionStore.Target(doc, name) != null;
            if (!split && mode == 0 && exists) throw new InvalidOperationException(T("Уже есть. Выбери «Дополнить».", "Already exists. Choose Append."));
            if (!split && mode != 0 && !exists) throw new InvalidOperationException(T("Выбери существующую коллекцию.", "Choose an existing collection."));
            groups.Add(new Group(name, batch.ToList(), !exists));
        }
        return groups;
    }

    internal PoolBatch(Pool pool, CollectionDocument doc, LocalInventory local, bool repair = false)
    {
        Text = T("Стадии и слоты", "Stages and slots") + " · PoolDesk";
        StartPosition = FormStartPosition.CenterParent; Font = new Font(Design.Face, 10);
        MinimumSize = new Size(600, 410); Size = new Size(865, 565);
        var page = Page(); page.AutoScroll = true; Body.Controls.Add(page);
        var rounds = new HashSet<Stage>(pool.Stages);
        var slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var slotNames = pool.SlotNames();
        if (slotNames.Length > 0) slots.Add(slotNames[0]);
        var mode = Combo(T("Создать", "Create"), T("Дополнить", "Append"), T("Восстановить", "Repair"));
        mode.Width = Math.Max(180, TextRenderer.MeasureText(T("Восстановить","Repair"),Font).Width+46);
        mode.SelectedIndex = repair ? 2 : 0;
        var target = Combo(); target.Width = 236; target.DropDownStyle = ComboBoxStyle.DropDown;
        target.Items.AddRange(doc.Entries.Select(e => e.Name).Order().ToArray());
        target.AutoCompleteMode = AutoCompleteMode.SuggestAppend; target.AutoCompleteSource = AutoCompleteSource.ListItems;
        var separate = new CheckBox { Text = T("По коллекции на слот", "Split by slot"), AutoSize = true, Margin = new Padding(2, 8, 0, 0) };
        var warning = DeskUI.Text("", 9, Tone.Muted);
        var grid = Grid(T("Коллекция","Collection"), T("Было","Before"), T("Выбрано","Selected"), T("Внести","To add"), T("Нет в Songs","Not in Songs"));
        grid.Columns[0].FillWeight = 235; grid.Columns[0].MinimumWidth = 165;
        var run = Button(T("Установить", "Install"), () => DialogResult = DialogResult.OK, true);
        var cancel = Button(T("Отмена", "Cancel"), () => DialogResult = DialogResult.Cancel);
        void Preview()
        {
            run.Enabled = false; grid.Rows.Clear();
            try
            {
                Groups = Plan(pool, pool.Stages.Where(rounds.Contains), slots, separate.Checked, target.Text, mode.SelectedIndex, doc);
                int conflicts = 0;
                foreach (var g in Groups)
                {
                    var entry = doc.Entries.FirstOrDefault(e => e.Name == g.Name);
                    var known = entry?.Hashes.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new(StringComparer.OrdinalIgnoreCase);
                    var maps = g.Maps.DistinctBy(m => m.Key).ToList();
                    int add = 0, unknown = 0, missing = 0;
                    foreach (var m in maps)
                    {
                        var match = local.Match(m);
                        if (!match.Installed) missing++;
                        if (local.Different(m)) conflicts++;
                        string hash = !string.IsNullOrEmpty(m.Checksum) ? m.Checksum : match.File?.Hash;
                        if (string.IsNullOrEmpty(hash)) unknown++;
                        else if (known.Add(hash)) add++;
                    }
                    grid.Rows.Add(g.Name, entry?.Hashes.Count ?? 0, maps.Count, unknown > 0 ? $"{add} + ?" : add, missing);
                }
                run.Enabled = true;
                warning.Text = T("Другие версии", "Version conflicts") + $"  {conflicts}   ·   " +
                    T("Старые файлы и записи сохранятся. Без MD5 число добавлений ориентировочное.",
                      "Existing files and entries are kept. Counts without MD5 are estimates.");
            }
            catch (InvalidOperationException ex) { warning.Text = ex.Message; }
        }
        void Suggest()
        {
            if (mode.SelectedIndex == 0)
                target.Text = slots.Count == 1
                    ? AppSettings.Current.SlotPattern.Replace("{pool}", pool.Name).Replace("{slot}", slots.First()).Replace("{stage}", string.Join(", ",rounds.Select(s=>s.Name)))
                    : pool.Name;
            else if (slots.Count == 1)
            {
                var matches = doc.Entries.Where(e => e.Name.Equals(slots.First(), StringComparison.OrdinalIgnoreCase) ||
                    e.Name.Equals(pool.Name + " · " + slots.First(), StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 1) target.Text = matches[0].Name;
            }
            Preview();
        }
        var lists = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2, Margin = Padding.Empty };
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55)); lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        DataGridView Selector<X>(string caption, X[] data, HashSet<X> set)
        {
            var table = Grid("✓", caption); table.Columns[0].Width = 49;
            table.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            table.VirtualMode = true;
            table.CellValueNeeded += (_, e) => e.Value = e.ColumnIndex == 0 ? set.Contains(data[e.RowIndex]) ? "☑" : "☐" : data[e.RowIndex].ToString();
            table.RowCount = data.Length;
            void Toggle(int n)
            {
                if (n < 0) return;
                if (!set.Add(data[n])) set.Remove(data[n]);
                table.InvalidateRow(n); Suggest();
            }
            table.CellClick += (_, e) => Toggle(e.RowIndex);
            table.KeyDown += (_, e) => { if (e.KeyCode == Keys.Space) { Toggle(table.CurrentCell?.RowIndex ?? -1); e.Handled = true; } };
            return table;
        }
        var stageGrid = Selector(T("Стадии","Stages"), pool.Stages.ToArray(), rounds);
        var slotGrid = Selector(T("Слоты · пусто = все","Slots · none = all"), slotNames, slots);
        lists.Controls.Add(stageGrid, 0, 0); lists.Controls.Add(slotGrid, 1, 0);
        Add(page, lists, true); page.RowStyles[0].Height = 55;
        var stageOptions = Row(mode, target, separate);
        Add(page, stageOptions);
        Add(page, grid, true); page.RowStyles[2].Height = 45;
        Add(page, warning);
        Add(page, Row(run, cancel)); CancelButton = cancel;
        mode.SelectedIndexChanged += (_, _) => {
            run.Text = mode.SelectedIndex == 2 ? T("Восстановить коллекцию","Repair collection") : T("Установить","Install");
            Suggest();
        };
        if (repair) run.Text = T("Восстановить коллекцию","Repair collection");
        separate.CheckedChanged += (_, _) => { target.Enabled = mode.Enabled = !separate.Checked; Preview(); };
        target.TextChanged += (_, _) => Preview();
        Suggest();
    }
}

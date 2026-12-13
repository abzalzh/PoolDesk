using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using static DeskUI;

internal sealed class TeamSheet : DarkForm
{
    internal record Cell(Attempt[] Runs, decimal Median, decimal Value);
    internal static Dictionary<(string slot,string member), Cell> Calculate(TrainingProject project, string profile, string mods, int metric)
    {
        var active = project.Slots.Where(s => !s.Archived).ToDictionary(s => s.Id);
        var cells = new Dictionary<(string,string), Cell>();
        foreach (var group in project.Attempts.Where(a => a.Scoring == profile && active.TryGetValue(a.SlotId, out var s) &&
            a.Ruleset == s.Ruleset && string.Equals(a.Mods, mods == "*" ? Ratings.ModsForSlot(s.Slot) ?? "NM" : mods,
                StringComparison.OrdinalIgnoreCase)).GroupBy(a => (a.SlotId, a.PlayerId)))
        {
            var runs = group.OrderBy(a => a.Time).ToArray();
            decimal median = TrainingProject.Median(runs.Select(a => (decimal)a.Score));
            cells[group.Key] = new Cell(runs, median, metric switch {
                0 => runs.Max(a => a.Score), 1 => median, 2 => TrainingProject.Median(runs.Select(a => a.Accuracy)),
                3 => TrainingProject.Median(runs.Select(a => (decimal)a.Misses)), _ => runs.Length
            });
        }
        return cells;
    }

    internal static string Csv(string value)
    {
        string trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@＝＋－＠".Contains(trimmed[0])) value = "'" + value;
        return "\"" + value.Replace("\"","\"\"") + "\"";
    }
    internal TeamSheet(TrainingProject project, Action<Control,PracticeSlot,TeamMember,string,string> record)
    {
        Font = new Font(Design.Face, 10); Text = T("Таблица команды", "Team sheet") + " · " + project.Name;
        Size = new Size(980, 600); MinimumSize = new Size(590, 410); StartPosition = FormStartPosition.CenterParent;
        var slots = project.Slots.Where(s => !s.Archived).ToArray();
        var roster = project.Players.ToArray();
        var page = Page(); Body.Controls.Add(page);
        var profile = Combo(TrainingProject.Profiles); profile.SelectedIndex = 1; profile.Width = TextRenderer.MeasureText("Stable ScoreV2",Font).Width + 50;
        var mods = Combo(new[] { T("По слоту", "Slot mods") }.Concat(new[]{"NM","HD","HR","DT"}
            .Concat(project.Attempts.Select(a=>a.Mods)).Distinct(StringComparer.OrdinalIgnoreCase)).ToArray());
        mods.Width = Math.Max(130, TextRenderer.MeasureText(mods.Items[0].ToString(),Font).Width + 50);
        var metric = Combo(T("Лучший счёт","Best score"), T("Медиана счёта","Median score"), T("Точность · медиана","Accuracy · median"),
            T("Промахи · медиана","Misses · median"), T("Попытки","Attempts"));
        metric.Width = metric.Items.Cast<string>().Max(v=>TextRenderer.MeasureText(v,Font).Width) + 46;
        var grid = Grid(new[] { T("Стадия / слот","Stage / slot") }.Concat(roster.Select(p=>p.Name)).ToArray());
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.Columns[0].Width = 184; grid.Columns[0].Frozen = true;
        void Columns()
        {
            int free = grid.ClientSize.Width - grid.Columns[0].Width - SystemInformation.VerticalScrollBarWidth - 5;
            int width = Math.Clamp(free / roster.Length, 122, 275);
            for (int i=1; i<grid.Columns.Count; i++) grid.Columns[i].Width = width;
        }
        grid.Resize += (_,_) => Columns();
        Columns();
        grid.MultiSelect = false; grid.SelectionMode = DataGridViewSelectionMode.CellSelect; grid.VirtualMode = true;
        var lineup = DeskUI.Text(""); var context = DeskUI.Text("", 9, Tone.Muted);
        foreach (var label in new[]{lineup, context}) { label.Dock = DockStyle.Top; label.AutoSize = false; label.AutoEllipsis = true; label.Height = label.Font.Height + 5; }
        var graph = ThemeManager.Mark(new Panel { Dock = DockStyle.Top, Height = 66 }, Tone.Surface);
        Attempt[] series = Array.Empty<Attempt>();
        Dictionary<(string slot,string member), Cell> cells = new();
        Dictionary<string, decimal> best = new();
        string SelectedMods(PracticeSlot slot) => mods.SelectedIndex == 0 ? Ratings.ModsForSlot(slot.Slot) ?? "NM" : mods.Text;
        Cell Get(int row, int col) => col < 1 ? null : cells.GetValueOrDefault((slots[row].Id, roster[col-1].Id));
        void RefreshSheet()
        {
            cells = Calculate(project, profile.Text, mods.SelectedIndex == 0 ? "*" : mods.Text, metric.SelectedIndex);
            best = cells.GroupBy(x => x.Key.slot).ToDictionary(g => g.Key, g => metric.SelectedIndex == 3 ?
                g.Min(x => x.Value.Value) : g.Max(x => x.Value.Value));
            grid.Invalidate(); Details();
        }
        void Details()
        {
            if (grid.CurrentCell is not { } chosen || chosen.RowIndex >= slots.Length) return;
            var slot = slots[chosen.RowIndex]; int column = Math.Max(1, chosen.ColumnIndex);
            var players = roster.Select((p,i) => (p, cell:Get(chosen.RowIndex,i+1))).Where(x=>x.cell!=null)
                .OrderByDescending(x=>x.cell.Median).ThenByDescending(x=>x.cell.Runs.Length).Take(project.TeamSize).ToArray();
            lineup.Text = T("По медиане", "By median") + $"  {players.Length}/{project.TeamSize}   ·   " +
                (players.Length == project.TeamSize ? "≈ " + players.Sum(x=>x.cell.Median).ToString("N0") : T("Неполный состав","Incomplete lineup")) +
                "   ·   " + string.Join(", ", players.Select(x=>x.p.Name + " (" + x.cell.Runs.Length + ")"));
            series = Get(chosen.RowIndex, column)?.Runs ?? Array.Empty<Attempt>();
            context.Text = roster[column-1].Name + "  ·  " + SelectedMods(slot) + "  ·  " +
                (series.Length == 0 ? T("Двойной щелчок для ввода", "Double-click to record") :
                T("Счёт", "Score") + $"  {series.First().Score:N0} → {series.Last().Score:N0}  ·  {series.Length}×") + "  ·  " + slot.Title + " [" + slot.Difficulty + "]";
            graph.Invalidate();
        }
        graph.Paint += (_,e) => {
            if (series.Length == 0 || graph.Width < 12) return;
            var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(Palette.Current.Accent, 2); using var dot = new SolidBrush(Palette.Current.Accent);
            double min = series.Min(a=>a.Score), delta = Math.Max(1, series.Max(a=>a.Score)-min);
            PointF? last = null;
            int step = Math.Max(1, series.Length / graph.Width);
            for (int i = 0; i < series.Length; i=Math.Min(i+step,series.Length-1))
            {
                var point = new PointF(6+(graph.Width-12)*(float)i/Math.Max(1,series.Length-1),
                    series.Length == 1 ? graph.Height/2 : graph.Height - 7 - (float)((series[i].Score-min)/delta*(graph.Height-14)));
                if (last.HasValue) g.DrawLine(pen,last.Value,point);
                if (series.Length < 80) g.FillEllipse(dot,point.X-3,point.Y-3,6,6);
                last = point;
                if (i == series.Length-1) break;
            }
        };
        grid.CellToolTipTextNeeded += (_,e) => {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0) e.ToolTipText = slots[e.RowIndex].ToString();
            if (e.ColumnIndex > 0) e.ToolTipText = roster[e.ColumnIndex-1].Name;
        };
        grid.CellValueNeeded += (_,e) => {
            var slot = slots[e.RowIndex];
            if (e.ColumnIndex == 0) e.Value = slot.Stage + " / " + slot.Slot;
            else if (Get(e.RowIndex,e.ColumnIndex) is Cell c)
                e.Value = (c.Value == best[slot.Id] ? "★ " : "") + c.Value.ToString(metric.SelectedIndex == 2 ? "0.00'%'" : "#,0.#");
            else e.Value = "—";
        };
        grid.CellFormatting += (_,e) => {
            if (e.RowIndex >= 0 && Get(e.RowIndex,e.ColumnIndex) is Cell c && c.Value == best[slots[e.RowIndex].Id])
            { e.CellStyle.ForeColor = Palette.Current.Accent; e.CellStyle.BackColor = Palette.Current.Selected; }
        };
        grid.CellDoubleClick += (_,e) => Guard(this, () => {
            if (e.RowIndex < 0 || e.ColumnIndex < 1) return;
            var slot = slots[e.RowIndex];
            record(this, slot, roster[e.ColumnIndex-1], profile.Text, SelectedMods(slot)); RefreshSheet();
        });
        grid.CurrentCellChanged += (_,_) => Details();
        void Export()
        {
            string path = PickFile(this, "CSV|*.csv", true, "PoolDesk-team.csv");
            if (path == null) return;
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(file, new UTF8Encoding(true));
            writer.WriteLine("Stage,Slot,Beatmap ID,Title,Ruleset,Scoring,Mods,Metric," + string.Join(",",roster.Select(p=>Csv(p.Name))));
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                writer.WriteLine(string.Join(",",new[]{s.Stage,s.Slot,s.MapId.ToString(),s.Title,s.Ruleset,profile.Text,SelectedMods(s),metric.Text}.Select(Csv)) +
                    "," + string.Join(",",roster.Select((_,j)=>Get(i,j+1)?.Value.ToString(CultureInfo.InvariantCulture) ?? "")));
            }
        }
        Add(page,Row(profile,mods,metric,Button(T("Экспорт CSV","Export CSV"),Export)));
        Add(page,grid,true); Add(page,lineup); Add(page,context); Add(page,graph);
        Add(page, DeskUI.Text(T("★ Лучший результат в строке. Двойной щелчок по ячейке добавит попытку.", "★ Best in row. Double-click a player cell to add an attempt."),9,Tone.Muted));
        foreach (var box in new[]{profile,mods,metric}) box.SelectedIndexChanged += (_,_) => RefreshSheet();
        RefreshSheet(); grid.RowCount = slots.Length;
        if (slots.Length>0) grid.CurrentCell = grid[1,0];
        FitGridPage(page,grid);
    }
}

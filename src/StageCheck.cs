using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using static DeskUI;

internal static class StageTools
{
    internal static MapState Inspect(Chart map, ILookup<int, LocalMap> files) => LocalInventory.Resolve(map, files).State;

    internal static string Share(IEnumerable<Chart> maps)
    {
        // Keep one line per slot and suppress Discord mentions and link previews.
        static string Line(string s) => (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace("@", "@\u200B").Trim();
        return string.Join(Environment.NewLine, maps.Select(m =>
            string.Join(" · ", new[] { Line(m.Slot), Line(m.Song), Line(m.Difficulty),
                m.Id > 0 ? "<" + m.Url + ">" : T("Нет ссылки", "No link") }.Where(s => s.Length > 0))));
    }
}

internal sealed class StageCheck : DarkForm
{
    static string Caption(MapState state) => new MapMatch(state).Caption;

    internal StageCheck(Stage stage, LocalInventory inventory, int errors, System.Collections.Generic.HashSet<string> index = null)
    {
        Text = T("Проверка стадии", "Stage check") + " · PoolDesk";
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(610, 420); Size = new Size(860, 580);
        MinimizeBox = false; ShowIcon = false;
        var files = inventory.Maps.ToLookup(x => x.Id);
        var rows = stage.Maps.Select(map => {
            var match = LocalInventory.Resolve(map, files);
            return (map, state: match.State, pending: index != null && match.Installed && !index.Contains(match.File.Hash));
        }).ToList();
        int verified = rows.Count(x => !x.pending && x.state == MapState.Verified);
        int idOnly = rows.Count(x => !x.pending && x.state == MapState.IdOnly);
        int issues = rows.Count - verified - idOnly;
        var layout = Page(); layout.AutoScroll = true; Body.Controls.Add(layout);
        var heading = DeskUI.Text(stage.ToString(), 18);
        heading.AutoSize = false; heading.AutoEllipsis = true;
        heading.Height = heading.Font.Height + 6; heading.Dock = DockStyle.Top;
        Add(layout, heading);
        var metrics = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty };
        void Metric(int col, int count, string name, Tone tone)
        {
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            var tile = ThemeManager.Mark(new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
                Padding = new Padding(12, 4, 0, 4), Margin = new Padding(0, 0, col == 2 ? 0 : 8, 8) }, Tone.Raised);
            Add(tile, DeskUI.Text(name, 10, Tone.Muted));
            Add(tile, DeskUI.Text(count.ToString(), 18, tone));
            metrics.Controls.Add(tile, col, 0);
        }
        Metric(0, verified, T("Проверено по MD5", "Verified by MD5"), Tone.Canvas);
        Metric(1, idOnly, T("Только по ID", "ID only"), Tone.Canvas);
        Metric(2, issues, T("Требуют внимания", "Needs attention"), issues > 0 ? Tone.Warning : Tone.Canvas);
        Add(layout, metrics);
        var onlyIssues = new CheckBox { AutoSize = true, Text = T("Только проблемные слоты", "Show issues only"), Enabled = issues > 0 };
        Add(layout, onlyIssues);
        var table = Grid(T("Слот", "Slot"), T("Трек", "Track"), T("Сложность", "Difficulty"), T("В Songs", "In Songs"));
        table.MinimumSize = new Size(0, 130);
        table.Columns[0].FillWeight = rows.Any(x=>x.map.Round != null) ? 125 : 48; table.Columns[1].FillWeight = 165; table.Columns[3].MinimumWidth = 150;
        Add(layout, table, true);
        if (errors > 0) Add(layout, DeskUI.Text(T("Не удалось прочитать файлов: ", "Unreadable files: ") + errors, 10, Tone.Warning));
        Add(layout, DeskUI.Text(T("Без MD5 нельзя подтвердить версию. Архивы .osz ещё нужно импортировать.",
            "ID alone cannot verify the version. Import .osz archives before playing."), 10, Tone.Muted));
        var close = DeskUI.Button(T("Закрыть", "Close"), Close);
        var copy = DeskUI.Button(T("Скопировать список", "Copy list"), () =>
        {
            Clipboard.SetText(StageTools.Share(table.Rows.Cast<DataGridViewRow>().Select(r => (Chart)r.Tag)));
            Text = T("Список скопирован", "List copied") + " · PoolDesk";
        }, true);
        Add(layout, Row(copy, close)); CancelButton = close;
        void RefreshRows()
        {
            table.Rows.Clear();
            foreach (var (map, state, pending) in rows)
            {
                if (onlyIssues.Checked && !pending && state is MapState.Verified or MapState.IdOnly) continue;
                var row = table.Rows[table.Rows.Add(map.Round == null ? map.Slot : map.Round + " · " + map.Slot, map.Song, map.Difficulty, pending ? T("Нужен импорт","Import required") : Caption(state))];
                row.Tag = map;
                row.Cells[3].ToolTipText = string.Join(Environment.NewLine, files[map.Id].Take(5).Select(f => f.Path));
            }
            copy.Enabled = table.RowCount > 0;
            ThemeManager.Apply(table);
        }
        FitGridPage(layout, table);
        onlyIssues.CheckedChanged += (s, e) => RefreshRows();
        ThemeManager.Apply(this); RefreshRows();
    }
}

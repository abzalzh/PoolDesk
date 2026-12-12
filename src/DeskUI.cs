using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;

internal static class DeskUI
{
    internal static string T(string ru, string en) => UiText.Pick(ru, en);
    internal static Label Text(string caption, float size = 10, Tone tone = Tone.Canvas)
    {
        var label = new Label { UseMnemonic = false, Text = caption, AutoSize = true, Font = new Font("Segoe UI", size, size >= 16 ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(0, 4, 12, 6) };
        return ThemeManager.Mark(label, tone);
    }
    internal static Button Button(string caption, Action action, bool primary = false)
    {
        var button = new ReadableButton { Text = caption, AutoSize = true, MinimumSize = new Size(0, 32), Padding = new Padding(8, 1, 8, 1), Margin = new Padding(0, 3, 8, 3), Cursor = Cursors.Hand };
        ThemeManager.Mark(button, primary ? Tone.Accent : Tone.Surface);
        button.Click += (s, e) => Guard(button, action);
        return button;
    }
    internal static void Guard(Control owner, Action action)
    {
        try { action(); } catch (Exception ex) { DarkForm.ShowMessage(owner.FindForm(), ex.Message); }
    }
    internal static async Task GuardAsync(Control owner, Func<Task> action)
    {
        try { await action(); } catch (OperationCanceledException) { } catch (Exception ex) { if (!owner.IsDisposed) DarkForm.ShowMessage(owner.FindForm(), ex.Message); }
    }
    internal static FlowLayoutPanel Row(params Control[] children)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        row.Controls.AddRange(children); return row;
    }
    internal static TableLayoutPanel Page()
    {
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty, Padding = new Padding(22, 12, 22, 16) };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); return page;
    }
    internal static void Add(TableLayoutPanel layout, Control control, bool fill = false)
    {
        int row = layout.RowStyles.Count;
        layout.RowCount = row + 1; layout.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(control, 0, row);
    }
    internal static TextBox Input(string hint, int width = 180) => new TextBox { PlaceholderText = hint, AccessibleName = hint, Width = width, Margin = new Padding(0, 7, 8, 3) };
    internal static ComboBox Combo(params string[] choices)
    {
        var combo = new DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            DrawMode = DrawMode.OwnerDrawFixed, Width = 146, Margin = new Padding(0, 6, 8, 3) };
        combo.DrawItem += (s, e) => DrawItem(e, e.Index < 0 ? combo.Text : combo.GetItemText(combo.Items[e.Index]));
        combo.Items.AddRange(choices); if (choices.Length > 0) combo.SelectedIndex = 0; return combo;
    }
    internal static void StyleList(ListBox list)
    {
        list.BorderStyle = BorderStyle.None; list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = list.LogicalToDeviceUnits(34);
        list.DrawItem += (s, e) => { if (e.Index >= 0) DrawItem(e, list.GetItemText(list.Items[e.Index])); };
    }
    static void DrawItem(DrawItemEventArgs e, string value)
    {
        var p = Palette.Current;
        bool selected = e.State.HasFlag(DrawItemState.Selected);
        using var bg = new SolidBrush(selected ? p.Selected : p.Surface);
        e.Graphics.FillRectangle(bg, e.Bounds);
        var area = Rectangle.Inflate(e.Bounds, -6, 0);
        TextRenderer.DrawText(e.Graphics, value, e.Font, area, p.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (e.State.HasFlag(DrawItemState.Focus) && !e.State.HasFlag(DrawItemState.NoFocusRect))
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(e.Bounds, -1, -1), p.Text, bg.Color);
    }
    internal static string Ask(Control owner, string caption, string value = "")
    {
        using var f = new Form { Text = caption, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(440, 116), MinimumSize = new Size(360, 150), Font = owner.Font, MaximizeBox = false, MinimizeBox = false };
        var input = Input(caption); input.Text = value; input.Dock = DockStyle.Top; input.MaxLength = 256;
        var ok = Button("OK", () => f.DialogResult = DialogResult.OK, true);
        var cancel = Button(T("Отмена", "Cancel"), () => f.DialogResult = DialogResult.Cancel);
        var row = Row(ok, cancel); row.Dock = DockStyle.Bottom;
        f.Padding = new Padding(14); f.Controls.Add(input); f.Controls.Add(row); f.AcceptButton = ok; f.CancelButton = cancel;
        ok.Enabled = !string.IsNullOrWhiteSpace(value); input.TextChanged += (s, e) => ok.Enabled = !string.IsNullOrWhiteSpace(input.Text);
        f.Shown += (s, e) => { input.Focus(); input.SelectAll(); }; ThemeManager.Apply(f);
        return f.ShowDialog(owner.FindForm()) == DialogResult.OK ? input.Text.Trim() : null;
    }
    internal static bool Confirm(Control owner, string message) => MessageBox.Show(owner.FindForm(), message, "PoolDesk", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK;
    internal static void EmptyState(DataGridView grid, DeskIcon icon, Func<(string title, string hint)> message)
    {
        grid.Resize += (s, e) => grid.Invalidate();
        grid.Paint += (s, e) =>
        {
            if (grid.RowCount > 0) return;
            int U(int n) => grid.LogicalToDeviceUnits(n);
            int top = grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0;
            int h = grid.ClientSize.Height - top, w = grid.ClientSize.Width;
            if (h < grid.Font.Height + U(6) || w < U(120)) return;
            var (title, hint) = message();
            var p = Palette.Current;
            int mid = top + h / 2;
            bool large = h > U(156);
            if (large)
            {
                using var brush = new SolidBrush(p.Selected);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.FillEllipse(brush, w / 2 - U(25), mid - U(60), U(50), U(50));
                NavigationIcon.Draw(e.Graphics, icon, new Rectangle(w / 2 - U(13), mid - U(48), U(26), U(26)), p.Accent);
            }
            using var font = new Font(grid.Font, FontStyle.Bold);
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
            bool detail = h >= U(65);
            int y = mid - (large ? 0 : detail ? font.Height + U(4) : font.Height / 2);
            TextRenderer.DrawText(e.Graphics, title, font, new Rectangle(0, y, w, font.Height + U(4)), p.Text, flags);
            if (detail) TextRenderer.DrawText(e.Graphics, hint, grid.Font,
                new Rectangle(U(10), y + font.Height + U(8), w - U(20), grid.Font.Height + U(4)), p.Muted, flags);
        };
    }
    internal static void SetRows(DataGridView grid, int count)
    {
        // RowCount shrinks by removing one row at a time. Clear shared rows in bulk.
        if (grid.RowCount - count > 64) grid.Rows.Clear();
        if (grid.RowCount != count) grid.RowCount = count;
        grid.Invalidate();
    }

    internal static void OnSearch(TextBox input, Func<int> size, Action apply)
    {
        var delay = new System.Windows.Forms.Timer { Interval = 145 };
        delay.Tick += (_, _) => { delay.Stop(); apply(); };
        input.TextChanged += (_, _) => {
            delay.Stop();
            if (input.Focused && size() > 1000 && input.TextLength > 0) delay.Start();
            else apply();
        };
        input.Disposed += (_, _) => delay.Dispose();
    }

    internal static DataGridView Grid(params string[] headers)
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            BorderStyle = BorderStyle.None,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersHeight = 40
        };
        g.RowTemplate.Height = 42;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(7, 7, 4, 7);
        g.DefaultCellStyle.Padding = new Padding(7, 0, 4, 0);
        g.DefaultCellStyle.Font = new Font("Segoe UI", 10);
        foreach (var h in headers) g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, MinimumWidth = 48, SortMode = DataGridViewColumnSortMode.NotSortable });
        return g;
    }
    internal static string StableRoot(Control owner)
    {
        string root = AppSettings.Current.OsuFolder;
        if (OsuLocator.Valid(root)) return root;
        var found = OsuLocator.Find(root);
        if (found.Count == 1) return found[0];
        using var f = new FolderBrowserDialog { Description = T("Выбери папку с osu!.exe", "Choose the folder containing osu!.exe") };
        if (f.ShowDialog(owner.FindForm()) != DialogResult.OK) return null;
        Stable.Songs(f.SelectedPath); AppSettings.Current.OsuFolder = f.SelectedPath; AppSettings.Current.Save(); return f.SelectedPath;
    }
    internal static string PickFile(Control owner, string filter, bool save, string name = "")
    {
        using FileDialog picker = save ? new SaveFileDialog() : new OpenFileDialog();
        picker.Filter = filter; picker.FileName = name;
        return picker.ShowDialog(owner.FindForm()) == DialogResult.OK ? picker.FileName : null;
    }
}

internal class GeometryPanel : Panel
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 125 };
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    internal GeometryPanel()
    {
        DoubleBuffered = true; ResizeRedraw = true; timer.Tick += (s, e) => Invalidate();
        VisibleChanged += (s, e) => RefreshMotion();
    }
    internal void RefreshMotion()
    {
        timer.Enabled = Visible && AppSettings.Current.Motion && AppSettings.Current.Geometry && SystemInformation.UIEffectsEnabled &&
            SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline;
        Invalidate();
    }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (!AppSettings.Current.Geometry) return;
        var palette = Palette.Current;
        using var fill = new SolidBrush(Color.FromArgb(16, palette.Accent));
        using var line = new Pen(Color.FromArgb(29, palette.Accent), 1f);
        var rng = new Random(6341);
        var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        for (int i = 0; i < 11; i++)
        {
            float x = (float)rng.NextDouble() * Width, y = (float)rng.NextDouble() * Height;
            float radius = Math.Min(Width, Height) * (float)(0.09 + 0.15 * rng.NextDouble());
            if (timer.Enabled) x += (float)Math.Sin(clock.Elapsed.TotalSeconds / 7 + i) * 8;
            var points = Enumerable.Range(0, 3).Select(j => new PointF(x + radius * (float)Math.Cos(i + j * 2 * Math.PI / 3), y + radius * (float)Math.Sin(i + j * 2 * Math.PI / 3))).ToArray();
            g.FillPolygon(fill, points); g.DrawPolygon(line, points); g.DrawLine(line, points[0], new PointF((points[1].X + points[2].X) / 2, (points[1].Y + points[2].Y) / 2));
        }
    }
}

using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;

internal static class DeskUI
{
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string ru, string en)> labels = new();
    internal static string T(string ru, string en)
    {
        if (ru != en && ru.Length > 0 && en.Length > 0)
        {
            labels.TryAdd(ru, (ru, en)); labels.TryAdd(en, (ru, en));
        }
        return L.English ? en : ru;
    }

    internal static string Caption(string text) => text != null && labels.TryGetValue(text, out var pair)
        ? (L.English ? pair.en : pair.ru) : text;

    internal static string Problem(Exception ex)
    {
        string message = ex.Message;
        if (labels.ContainsKey(message)) return Caption(message);
        if (L.Strings.ContainsKey(message)) return L.T(message);
        if (L.Strings.ContainsValue(message)) return message;
        if (message.StartsWith(T("Неподдерживаемая версия scores.db — ", "Unsupported scores.db version — "), StringComparison.Ordinal) ||
            message.StartsWith(T("Файл с таким именем уже существует. Выбери другую папку: ", "An unrelated file already exists. Choose a different folder: "), StringComparison.Ordinal))
            return message;
        if (message.StartsWith("All mirrors failed", StringComparison.Ordinal))
            return T("Ни одно зеркало не вернуло подходящий архив. Проверь сеть и версию карты.", "No mirror returned a matching archive. Check the network and map version.");
        CrashLog.Write(ex);
        return ex switch
        {
            UnauthorizedAccessException => T("Нет доступа. Проверь права на папку.", "Access denied. Check folder permissions."),
            FileNotFoundException or DirectoryNotFoundException => T("Файл или папка не найдены. Проверь путь.", "File or folder not found. Check the path."),
            InvalidDataException or EndOfStreamException or FormatException or System.Text.Json.JsonException or System.Text.DecoderFallbackException =>
                T("Не удалось прочитать данные. Проверь формат и целостность файла.", "Cannot read the data. Check the file format and integrity."),
            System.Net.Http.HttpRequestException http => (http.StatusCode == null ? "" : $"HTTP {(int)http.StatusCode} · ") +
                T("Нет ответа от сервиса. Проверь подключение и повтори позже.", "The service is unavailable. Check the connection and retry later."),
            IOException when (ex.HResult & 0xffff) is 39 or 112 => T("На диске недостаточно места.", "Insufficient disk space."),
            IOException when (ex.HResult & 0xffff) is 32 or 33 => T("Файл занят. Закрой osu! и другие редакторы, затем повтори.", "File in use. Close osu! and other editors, then retry."),
            IOException => T("Не удалось завершить операцию с файлом. Проверь путь, доступ и место на диске.", "File operation failed. Check the path, permissions and free space."),
            _ => T("Не удалось выполнить действие. Подробности в журнале PoolDesk.", "The action failed. See the PoolDesk log for details.")
        };
    }

    // Editable values, map names, list contents and project data are never translated.
    internal static void TranslateControls(Control c)
    {
        if (c is ButtonBase or Label && c is not WorkspaceButton) c.Text = Caption(c.Text);
        if (c is TextBox input) input.PlaceholderText = Caption(input.PlaceholderText);
        if (c is DataGridView grid)
        {
            foreach (DataGridViewColumn col in grid.Columns) col.HeaderText = Caption(col.HeaderText);
            grid.Invalidate();
        }
        if (c.AccessibleName != null) c.AccessibleName = Caption(c.AccessibleName);
        foreach (Control child in c.Controls) TranslateControls(child);
    }
    internal static Label Text(string caption, float size = Design.Body, Tone tone = Tone.Canvas)
    {
        var label = new Label { UseMnemonic = false, Text = caption, AutoSize = true, Font = new Font(Design.Face, size, size >= Design.Section ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(0, 4, 12, 6) };
        return ThemeManager.Mark(label, tone);
    }
    internal static Button Button(string caption, Action action, bool primary = false)
    {
        var button = new ReadableButton { Text = caption, AutoSize = true, MinimumSize = new Size(0, Design.ControlHeight), Padding = new Padding(Design.Gap, 1, Design.Gap, 1), Margin = new Padding(0, 3, 8, 3), Cursor = Cursors.Hand };
        ThemeManager.Mark(button, primary ? Tone.Accent : Tone.Surface);
        button.Click += (s, e) => Guard(button, action);
        return button;
    }
    internal static void Guard(Control owner, Action action)
    {
        try { action(); } catch (Exception ex) { DarkForm.ShowMessage(owner.FindForm(), Problem(ex)); }
    }
    internal static async Task GuardAsync(Control owner, Func<Task> action)
    {
        try { await action(); } catch (OperationCanceledException) { } catch (Exception ex) { if (!owner.IsDisposed) DarkForm.ShowMessage(owner.FindForm(), Problem(ex)); }
    }
    internal static FlowLayoutPanel Row(params Control[] children)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        row.Controls.AddRange(children); return row;
    }
    internal static TableLayoutPanel Page()
    {
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty, Padding = new Padding(Design.Inset, 10, Design.Inset, 14) };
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
        var tip = new ToolTip();
        list.Disposed += (_, _) => tip.Dispose();
        list.MouseMove += (_, e) => {
            int index = list.IndexFromPoint(e.Location);
            string text = index < 0 ? "" : list.GetItemText(list.Items[index]);
            if (tip.GetToolTip(list) != text) tip.SetToolTip(list, text);
        };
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
        using var f = new DarkForm { Text = caption, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(510, 182), MinimumSize = new Size(360, 174), Font = owner.Font, MaximizeBox = false, MinimizeBox = false };
        var input = Input(caption); input.Text = value; input.Dock = DockStyle.Top; input.MaxLength = 256;
        var ok = Button("OK", () => f.DialogResult = DialogResult.OK, true);
        var cancel = Button(T("Отмена", "Cancel"), () => f.DialogResult = DialogResult.Cancel);
        var row = Row(ok, cancel); row.Dock = DockStyle.Bottom;
        f.Body.Padding = new Padding(14); f.Body.Controls.Add(input); f.Body.Controls.Add(row); f.AcceptButton = ok; f.CancelButton = cancel;
        ok.Enabled = !string.IsNullOrWhiteSpace(value); input.TextChanged += (s, e) => ok.Enabled = !string.IsNullOrWhiteSpace(input.Text);
        f.Shown += (s, e) => { input.Focus(); input.SelectAll(); }; ThemeManager.Apply(f);
        return f.ShowDialog(owner.FindForm()) == DialogResult.OK ? input.Text.Trim() : null;
    }
    internal static bool Confirm(Control owner, string message)
    {
        using var dialog = new DarkForm { Text = T("Подтверждение", "Confirm") + " · PoolDesk", Size = new Size(640, 350),
            MinimumSize = new Size(420, 240), StartPosition = FormStartPosition.CenterParent, Font = new Font(Design.Face, Design.Body) };
        var text = new RichTextBox { Dock = DockStyle.Fill, Text = message, BorderStyle = BorderStyle.None,
            ReadOnly = true, DetectUrls = false, TabStop = true };
        var ok = Button(T("Подтвердить", "Confirm"), () => dialog.DialogResult = DialogResult.OK, true);
        var cancel = Button(T("Отмена", "Cancel"), () => dialog.DialogResult = DialogResult.Cancel);
        var row = Row(cancel, ok); row.Dock = DockStyle.Bottom; row.FlowDirection = FlowDirection.RightToLeft;
        dialog.Body.Padding = new Padding(Design.Inset);
        dialog.Body.Controls.Add(text); dialog.Body.Controls.Add(row);
        dialog.CancelButton = cancel; dialog.AcceptButton = cancel;
        dialog.Shown += (_, _) => cancel.Focus();
        return dialog.ShowDialog(owner.TopLevelControl) == DialogResult.OK;
    }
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
    internal static void FitGridPage(TableLayoutPanel page, Control table, bool hideHeading = false)
    {
        var parent = (ScrollableControl)page.Parent;
        parent.AutoScroll = true;
        page.AutoScroll = false;
        page.Dock = DockStyle.Top;
        var heading = hideHeading ? page.GetControlFromPosition(0, 0) : null;
        bool queued = false;
        void Fit()
        {
            if (queued || page.IsDisposed || !page.IsHandleCreated || !page.Visible) return;
            queued = true;
            page.BeginInvoke(new Action(() =>
            {
                queued = false;
                if (page.IsDisposed || !page.Visible) return;
                if (heading != null) heading.Visible = parent.ClientSize.Height > page.LogicalToDeviceUnits(420);
                int row = page.GetRow(table);
                int[] rows = page.GetRowHeights();
                if (row < 0 || row >= rows.Length) return;
                int min = Math.Max(table.MinimumSize.Height, page.LogicalToDeviceUnits(120));
                int height = Math.Max(parent.ClientSize.Height, page.Padding.Vertical + rows.Sum() - rows[row] + min + table.Margin.Vertical);
                if (height != page.Height) page.Height = height;
            }));
        }
        parent.Resize += (_, _) => Fit();
        page.Layout += (_, _) => Fit();
        page.VisibleChanged += (_, _) => Fit();
        page.HandleCreated += (_, _) => Fit();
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
        var delay = new System.Windows.Forms.Timer { Interval = Design.SearchDelay };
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
        var g = new DeskGrid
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
        g.RowTemplate.Height = Design.RowHeight;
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
        Stable.Songs(f.SelectedPath); var copy = AppSettings.Current.Copy(); copy.OsuFolder = f.SelectedPath; copy.Apply(); return f.SelectedPath;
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
    readonly System.Windows.Forms.Timer timer = new() { Interval = Design.MotionFrame };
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

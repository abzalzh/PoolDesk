using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal enum DeskIcon { Home, Collection, Tournament, Library, Practice, Downloads, Settings }

internal static class NavigationIcon
{
    internal static void Draw(Graphics g, DeskIcon icon, Rectangle box, Color color)
    {
        var state = g.Save();
        g.TranslateTransform(box.Left, box.Top);
        g.ScaleTransform(box.Width / 24f, box.Height / 24f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        void Line(params Point[] points) => g.DrawLines(pen, points);
        switch (icon)
        {
            case DeskIcon.Home:
                Line(new(2, 10), new(12, 3), new(22, 10)); Line(new(5, 9), new(5, 21), new(10, 21), new(10, 15), new(14, 15), new(14, 21), new(19, 21), new(19, 9)); break;
            case DeskIcon.Collection:
                g.DrawRectangle(pen, 4, 8, 16, 12); g.DrawLine(pen, 6, 4, 18, 4); g.DrawLine(pen, 9, 14, 15, 14); g.DrawLine(pen, 12, 11, 12, 17); break;
            case DeskIcon.Tournament:
                Line(new(6, 4), new(18, 4), new(17, 11), new(14, 14), new(10, 14), new(7, 11), new(6, 4)); g.DrawArc(pen, 2, 4, 7, 7, 75, 165); g.DrawArc(pen, 15, 4, 7, 7, -60, 165); g.DrawLine(pen, 12, 15, 12, 20); g.DrawLine(pen, 7, 21, 17, 21); break;
            case DeskIcon.Library:
                g.DrawRectangle(pen, 3, 5, 5, 15); g.DrawRectangle(pen, 9, 5, 4, 15); Line(new(15, 6), new(18, 5), new(22, 19), new(18, 20), new(15, 6)); break;
            case DeskIcon.Practice:
                g.DrawEllipse(pen, 3, 3, 18, 18); g.DrawEllipse(pen, 7, 7, 10, 10); g.DrawEllipse(pen, 11, 11, 2, 2); break;
            case DeskIcon.Downloads:
                g.DrawLine(pen, 12, 3, 12, 15); Line(new(7, 11), new(12, 16), new(17, 11)); Line(new(4, 16), new(4, 21), new(20, 21), new(20, 16)); break;
            case DeskIcon.Settings:
                g.DrawLine(pen, 4, 7, 20, 7); g.DrawLine(pen, 4, 16, 20, 16); g.DrawEllipse(pen, 7, 4, 5, 6); g.DrawEllipse(pen, 14, 13, 5, 6); break;
        }
        g.Restore(state);
    }
}

// A single native button keeps the whole card keyboard- and screen-reader-accessible.
internal sealed class WorkspaceButton : Button
{
    readonly DeskIcon icon;
    readonly bool compact;
    readonly Font titleFont;
    bool hover, active, pressed;
    double highlight;
    readonly Timer fade = new() { Interval = Design.SlideFrame };
    [System.ComponentModel.DefaultValue(false)]
    internal bool Current
    {
        get => active;
        set
        {
            if (active == value) return;
            active = value;
            if (Visible && Design.Animate) fade.Start();
            else { fade.Stop(); highlight = active ? 1 : 0; }
            Invalidate();
        }
    }
    internal WorkspaceButton(DeskIcon icon, string title, string detail, Action open, bool compact = false)
    {
        this.icon = icon; this.compact = compact;
        fade.Tick += (_,_) => {
            double end = active ? 1 : 0;
            highlight += (end - highlight) * 0.38;
            if (Math.Abs(end - highlight) < 0.035 || !Visible || !Design.Animate) { highlight = end; fade.Stop(); }
            Invalidate();
        };
        MouseDown += (_,_) => { pressed=true; Invalidate(); };
        MouseCaptureChanged += (_,_) => { pressed=false; Invalidate(); };
        Text = AccessibleName = title; AccessibleDescription = detail;
        Font = new Font("Segoe UI", 10); titleFont = new Font("Segoe UI Semibold", 11);
        Dock = DockStyle.Fill; Cursor = Cursors.Hand; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Margin = new Padding(0, 0, 0, 6); DoubleBuffered = true;
        Click += (s, e) => Guard(this, open);
    }
    protected override void Dispose(bool disposing) { if (disposing) { titleFont.Dispose(); fade.Dispose(); } base.Dispose(disposing); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var p = Palette.Current;
        g.Clear(Parent?.BackColor ?? p.Canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int U(int n) => LogicalToDeviceUnits(n);
        var bounds = Rectangle.Inflate(ClientRectangle, -1, -1);
        if (bounds.Width < 4 || bounds.Height < 4) return;
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(bounds, new Size(U(Design.Radius), U(Design.Radius)));
        using var fill = new SolidBrush(pressed ? p.Stroke : hover ? p.Selected : Design.Blend(compact ? p.Canvas : p.Surface, p.Selected, highlight));
        g.FillPath(fill, shape);
        if (!compact || Focused && ShowFocusCues)
        {
            using var border = new Pen(Focused && ShowFocusCues ? p.Accent : Design.Blend(p.Surface, p.Stroke, .48), Focused && ShowFocusCues ? 2f : 1f);
            g.DrawPath(border, shape);
        }
        bool expanded = compact && Width > U(108);
        var glyph = new Rectangle(compact && !expanded ? (Width - U(Design.Icon)) / 2 : U(14), (Height - U(Design.Icon)) / 2, U(Design.Icon), U(Design.Icon));
        var tint = icon switch {
            DeskIcon.Collection => p.SlotInk("NM"),
            DeskIcon.Practice => p.SlotInk("HR"),
            DeskIcon.Downloads => p.SlotInk("DT"),
            _ => p.Accent
        };
        if (!compact)
        {
            glyph.X += U(6);
            using var iconFill = new SolidBrush(Design.Blend(p.Surface, tint, .12));
            g.FillEllipse(iconFill, Rectangle.Inflate(glyph, U(8), U(8)));
        }
        NavigationIcon.Draw(g, icon, glyph, compact ? Current || hover ? p.Accent : p.Muted : tint);
        if (compact)
        {
            if (expanded)
            {
                var area = new Rectangle(glyph.Right + U(10), 0, Width - glyph.Right - U(14), Height);
                TextRenderer.DrawText(g, Text, Font, area, Current ? p.Accent : p.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
            return;
        }
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int left = glyph.Right + U(17), width = Math.Max(1, Width - left - U(30));
        int mid = Height / 2;
        TextRenderer.DrawText(g, Text, titleFont, new Rectangle(left, mid - titleFont.Height, width, titleFont.Height), p.Text, flags);
        TextRenderer.DrawText(g, AccessibleDescription, Font, new Rectangle(left, mid + U(1), width, Font.Height + U(2)), p.Muted, flags);
        using var arrow = new Pen(p.Muted, U(2));
        int x = Width - U(19);
        g.DrawLines(arrow, new[] { new Point(x - U(3), mid - U(4)), new Point(x + U(1), mid), new Point(x - U(3), mid + U(4)) });
    }
}

internal sealed class BeatmapArt : GeometryPanel
{
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 2 || Height < 2) return;
        var g = e.Graphics;
        var p = Palette.Current;
        var state = g.Save();
        using var background = new LinearGradientBrush(Rectangle.Inflate(ClientRectangle, 1, 1), p.Surface, Design.Blend(p.Selected, p.Accent, .12), 0f);
        g.FillRectangle(background, ClientRectangle);
        float scale = Math.Min(Width / 354f, Height / 210f);
        g.TranslateTransform((Width - 354 * scale) / 2, (Height - 210 * scale) / 2);
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var mint = p.SlotInk("NM");
        var rose = p.SlotInk("HR");
        using var dots = new SolidBrush(Color.FromArgb(58, p.Muted));
        for (int x = 16; x < 354; x += 16)
            for (int y = 9; y < 210; y += 16) g.FillEllipse(dots, x, y, 1.6f, 1.6f);

        void Hit(float x, float y, Color ink, string number, float approach)
        {
            using var ring = new Pen(ink, 2.2f);
            using var halo = new Pen(Color.FromArgb(124, ink), 1.7f);
            using var disc = new SolidBrush(Design.Blend(p.Raised, ink, .27));
            using var label = new SolidBrush(p.Text);
            using var font = new Font(Design.Face, 22, FontStyle.Bold, GraphicsUnit.Pixel);
            g.DrawEllipse(halo, x - approach, y - approach, approach * 2, approach * 2);
            g.FillEllipse(disc, x - 21, y - 21, 42, 42);
            g.DrawEllipse(ring, x - 21, y - 21, 42, 42);
            var size = g.MeasureString(number, font);
            g.DrawString(number, font, label, x - size.Width / 2, y - size.Height / 2);
        }
        using var curve = new GraphicsPath();
        curve.AddBezier(64, 133, 146, 174, 109, 23, 207, 57);
        using var edge = new LinearGradientBrush(new Point(40, 160), new Point(209, 24), p.Accent, rose);
        using var glow = new Pen(Color.FromArgb(32, p.Accent), 59) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var outline = new Pen(edge, 44) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var body = new Pen(Design.Blend(p.Surface, p.Accent, .16), 39) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawPath(glow, curve); g.DrawPath(outline, curve); g.DrawPath(body, curve);
        using var inner = new Pen(Color.FromArgb(130, rose), 1.5f);
        g.DrawEllipse(inner, 193, 43, 28, 28);
        using var follow = new SolidBrush(Color.FromArgb(190, p.Muted));
        for (int i = 1; i <= 4; i++) g.FillEllipse(follow, 221 + 10 * i, 72 + 11 * i, 4, 4);
        float pulse = (float)Math.Sin(Phase * 2.2) * 3;
        Hit(64, 133, p.Accent, "1", 36 + pulse);
        Hit(285, 143, mint, "2", 47 - pulse);
        float t = (float)(.5 - .32 * Math.Cos(Phase * 1.55 + Math.PI / 2)), u = 1 - t;
        float xPos = 64*u*u*u + 438*u*u*t + 327*u*t*t + 207*t*t*t;
        float yPos = 133*u*u*u + 522*u*u*t + 69*u*t*t + 57*t*t*t;
        using var ball = new SolidBrush(p.Accent);
        g.FillEllipse(ball, xPos - 7, yPos - 7, 14, 14);
        g.Restore(state);
    }
}

internal sealed class HomePage : UserControl
{
    readonly TableLayoutPanel recent = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
    readonly TableLayoutPanel shortcuts = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
    readonly BeatmapArt art = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    readonly Action<RecentPool> openRecent;
    readonly WorkspaceButton library, practice, downloads;
    string projectId, jobId;
    readonly ToolTip tips = new();
    internal void RefreshJob()
    {
        if (Jobs.Active == null) return;
        jobId = Jobs.Active.Id;
        downloads.Text = downloads.AccessibleName = Jobs.Active.Name;
        downloads.AccessibleDescription = Jobs.Control?.Paused == true ? T("На паузе", "Paused") : Jobs.ProgressText;
        tips.SetToolTip(downloads, downloads.Text + "\n" + downloads.AccessibleDescription);
        downloads.Invalidate();
    }
    internal readonly LinkLabel GameStatus = new() { AutoSize = true, Margin = new Padding(0, 10, 0, 4), LinkBehavior = LinkBehavior.HoverUnderline };
    int revision;

    readonly TextBox address = Input("", 380);
    readonly Label feedback = DeskUI.Text("", 10, Tone.Warning);
    readonly Button submit, browse, recentHistory;
    readonly Label recentTitle;
    void ShowRecent()
    {
        var items = RecentPool.Read();
        if (items.Count == 0) return;
        int index = Choice.Pick(FindForm(), T("Недавние ссылки", "Recent links"), items.Select(x => x.ToString()).ToArray());
        if (index >= 0) openRecent(items[index]);
    }
    internal void FocusAddress() { address.Focus(); address.SelectAll(); }
    internal void SetBusy(bool value) => submit.Enabled = browse.Enabled = address.Enabled = !value;

    internal HomePage(Action<int> navigate, Action<RecentPool> openRecent, Action<string> openProject, Action<string> openJob, Action settings, Action openFile)
    {
        this.openRecent = openRecent;
        Disposed += (_, _) => tips.Dispose();
        Dock = DockStyle.Fill;
        AutoScroll = true;
        var stack = Page();
        stack.Dock = DockStyle.Top;
        stack.AutoSize = true;
        stack.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        stack.Padding = new Padding(24, 18, 24, 18);
        Controls.Add(stack);
        var hero = ThemeManager.Mark(new TableLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 20), MinimumSize = new Size(0, 208)
        }, Tone.Surface);
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        var copy = ThemeManager.Mark(new TableLayoutPanel {
            Anchor = AnchorStyles.Left | AnchorStyles.Right, AutoSize = true, ColumnCount = 1,
            Padding = new Padding(24, 14, 10, 14), Margin = Padding.Empty
        }, Tone.Surface);
        copy.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        hero.Controls.Add(copy, 0, 0);
        var heading = DeskUI.Text(T("Маппулы и коллекции", "Mappools and collections"), 22);
        heading.Margin = new Padding(0, 0, 0, 4);
        Add(copy, heading);
        var hint = DeskUI.Text(T("Вставь ссылку на турнир или коллекцию osu!Collector.", "Paste an osu!Collector tournament or collection link."), 10, Tone.Muted);
        hint.Margin = new Padding(0, 0, 0, 9);
        Add(copy, hint);
        var source = ThemeManager.Mark(new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty }, Tone.Surface);
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        address.Dock = DockStyle.Fill;
        address.PlaceholderText = "https://osucollector.com/…";
        address.AccessibleName = T("Ссылка на турнир или коллекцию", "Tournament or collection link");
        address.Font = new Font(Design.Face, 11);
        address.TextChanged += (_, _) => feedback.Visible = false;
        address.KeyDown += (_, e) => {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; OpenAddress(); }
        };
        submit = Button(T("Открыть", "Open"), OpenAddress, true);
        submit.MinimumSize = new Size(105, 36);
        submit.Margin = new Padding(0, 2, 0, 0);
        source.Controls.Add(address, 0, 0);
        source.Controls.Add(submit, 1, 0);
        Add(copy, source);
        feedback.Margin = new Padding(0, 3, 0, 0);
        feedback.Visible = false;
        Add(copy, feedback);
        browse = Button(T("Открыть файл…", "Open file…"), openFile);
        browse.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        browse.Margin = new Padding(0, 6, 6, 0);
        var formats = DeskUI.Text("JSON / CSV", 9, Tone.Muted);
        formats.Margin = new Padding(4, 14, 0, 0);
        tips.SetToolTip(browse, "Ctrl+O");
        tips.SetToolTip(address, "Ctrl+L");
        var tournament = Button(T("Открыть турнир", "Open tournament"), () => navigate(2));
        var collection = Button(T("Скачать коллекцию", "Download collection"), () => navigate(1));
        tournament.Margin = collection.Margin = browse.Margin;
        Add(copy, ThemeManager.Mark(Row(browse, formats, tournament, collection), Tone.Surface));
        hero.Controls.Add(art, 1, 0);
        Add(stack, hero);
        var activity = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
        activity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        activity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        activity.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        activity.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        recentTitle = DeskUI.Text(T("Недавно открытые", "Recent pools"), Design.Section);
        var activityTitle = DeskUI.Text(T("Быстрый доступ", "Quick access"), Design.Section);
        activity.Controls.Add(recentTitle, 0, 0);
        activity.Controls.Add(activityTitle, 1, 0);
        recent.Margin = new Padding(0, 4, 16, 0);
        recent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        recent.AutoSize = false;
        var left = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Add(left, recent);
        var history = Button(T("Все недавние…", "All recent…"), ShowRecent);
        Add(left, history);
        recentHistory = history;
        activity.Controls.Add(left, 0, 1);
        library = new WorkspaceButton(DeskIcon.Library, T("Мои коллекции", "My collections"), T("Карты и резервные копии osu!stable", "osu!stable maps and backups"), () => navigate(3));
        practice = new WorkspaceButton(DeskIcon.Practice, T("Тренировки", "Practice"), T("Проекты, попытки и состав команды", "Projects, attempts and team lineups"), () => openProject(projectId));
        downloads = new WorkspaceButton(DeskIcon.Downloads, T("Загрузки", "Downloads"), T("Очередь пуста", "Queue is empty"), () => openJob(jobId));
        shortcuts.Margin = new Padding(0, 4, 0, 0);
        shortcuts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var button in new[] { practice, library, downloads })
        {
            int row = shortcuts.RowStyles.Count;
            shortcuts.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            shortcuts.Controls.Add(button, 0, row);
        }
        activity.Controls.Add(shortcuts, 1, 1);
        Add(stack, activity);
        Add(stack, GameStatus);
        GameStatus.LinkClicked += (_, _) => settings();
        void Fit()
        {
            bool showArt = Width >= LogicalToDeviceUnits(775);
            tournament.Visible = collection.Visible = !showArt;
            formats.Visible = showArt;
            hero.ColumnStyles[1].Width = showArt ? 36 : 0;
            hero.ColumnStyles[0].Width = showArt ? 64 : 100;
            art.Visible = showArt;
        }
        Resize += (_, _) => Fit();
        copy.Resize += (_, _) => {
            int available = Math.Max(1, copy.ClientSize.Width - copy.Padding.Horizontal);
            hint.MaximumSize = feedback.MaximumSize = new Size(available, 0);
        };
        VisibleChanged += (_, _) => { if (Visible) _ = RefreshRecent(); };
    }
    void OpenAddress()
    {
        var item = new RecentPool { Url = address.Text.Trim() };
        if (item.PageIndex > 0) { openRecent(item); return; }
        feedback.Text = T("Нужна ссылка osu!Collector с /tournaments/ или /collections/.", "Use an osu!Collector link with /tournaments/ or /collections/.");
        feedback.Visible = true;
        FocusAddress();
    }
    internal void ApplyLanguage()
    {
        if (feedback.Visible) feedback.Text = Caption(feedback.Text);
        library.Text = library.AccessibleName = T("Мои коллекции", "My collections");
        library.AccessibleDescription = T("Карты и резервные копии osu!stable", "osu!stable maps and backups");
        practice.Text = practice.AccessibleName = T("Тренировки", "Practice");
        _ = RefreshRecent();
    }
    internal void RefreshMotion() => art.RefreshMotion();
    internal async Task RefreshRecent()
    {
        int request = ++revision;
        var snapshot = await Task.Run(() =>
        {
            var items = RecentPool.Read().ToArray();
            BatchPlan job = null; TrainingProject project = null;
            try { job = Jobs.Read(1).FirstOrDefault(); } catch (Exception ex) { CrashLog.Write(ex); }
            try
            {
                if (Directory.Exists(TrainingProject.DirectoryName))
                    foreach (var path in Directory.EnumerateFiles(TrainingProject.DirectoryName, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
                    {
                        try { project = TrainingProject.Read(path); break; } catch (Exception ex) { CrashLog.Write(ex); }
                    }
            }
            catch (Exception ex) { CrashLog.Write(ex); }
            return (items, job, project);
        });
        if (IsDisposed || request != revision) return;
        var (items, job, project) = snapshot;
        job = Jobs.Active ?? job; jobId = job?.Id; projectId = project?.Id;
        downloads.Text = downloads.AccessibleName = string.IsNullOrWhiteSpace(job?.Name) ? T("Загрузки", "Downloads") : job.Name;
        downloads.AccessibleDescription = job == null ? T("Очередь пуста", "Queue is empty") : T("Загрузки", "Downloads") + " · " + UiText.State(job.State);
        practice.AccessibleDescription = project == null ? T("Проекты, попытки и состав команды", "Projects, attempts and team lineups") : T("Продолжить · ", "Continue · ") + project.Name;
        tips.SetToolTip(practice, practice.AccessibleDescription);
        tips.SetToolTip(downloads, downloads.Text + "\n" + downloads.AccessibleDescription);
        RefreshJob();
        downloads.Invalidate(); practice.Invalidate();
        bool examples = items.Length == 0;
        recentTitle.Text = examples ? T("Примеры osu!Collector", "osu!Collector examples") : T("Недавно открытые", "Recent pools");
        if (examples)
            items = new[] {
                new RecentPool { Name = T("Турнир", "Tournament"), Url = Pool.ExampleTournament },
                new RecentPool { Name = T("Коллекция карт", "Beatmap collection"), Url = Pool.ExampleCollection }
            };
        recentHistory.Visible = items.Length > 3;
        recent.SuspendLayout();
        try
        {
            while (recent.Controls.Count > 0) { tips.SetToolTip(recent.Controls[0], null); recent.Controls[0].Dispose(); }
            recent.RowStyles.Clear(); recent.RowCount = 0;
            recent.Height = LogicalToDeviceUnits(72 * Math.Clamp(items.Length, 1, 3));
            foreach (var item in items.Take(3))
            {
                bool tournament = item.PageIndex == 2;
                string subtitle = tournament ? T("Турнирный пул", "Tournament pool") : T("Коллекция osu!Collector", "osu!Collector collection");
                if (examples) subtitle = tournament
                    ? T("Посмотреть стадии и слоты", "Explore stages and slots")
                    : T("Попробовать поиск и фильтры", "Try search and filters");
                var button = new WorkspaceButton(tournament ? DeskIcon.Tournament : DeskIcon.Collection, string.IsNullOrWhiteSpace(item.Name) ? item.Url : item.Name,
                    subtitle, () => openRecent(item));
                tips.SetToolTip(button, item.Name + "\n" + item.Url);
                int row = recent.RowCount++; recent.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(72))); recent.Controls.Add(button, 0, row);
            }
            ThemeManager.Apply(recent);
        }
        finally { recent.ResumeLayout(true); }
    }
}

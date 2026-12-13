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
            using var border = new Pen(Focused && ShowFocusCues ? p.Accent : p.Stroke, Focused && ShowFocusCues ? 2f : 1f);
            g.DrawPath(border, shape);
        }
        var glyph = new Rectangle(compact ? (Width - U(Design.Icon)) / 2 : U(16), (Height - U(Design.Icon)) / 2, U(Design.Icon), U(Design.Icon));
        NavigationIcon.Draw(g, icon, glyph, compact && !Current && !hover ? p.Muted : p.Accent);
        if (compact) return;
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int left = glyph.Right + U(14), width = Math.Max(1, Width - left - U(30));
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
        if (Width < 1 || Height < 1) return;
        var g = e.Graphics; var p = Palette.Current; var state = g.Save();
        float scale = Math.Min(Width / 290f, Height / 178f);
        g.TranslateTransform((Width - 290 * scale) / 2, (Height - 178 * scale) / 2);
        g.ScaleTransform(scale, scale); g.SmoothingMode = SmoothingMode.AntiAlias;
        using var dots = new SolidBrush(Color.FromArgb(72, p.Muted));
        for (int x = 6; x < 290; x += 19)
            for (int y = 8; y < 178; y += 19) g.FillEllipse(dots, x, y, 1.6f, 1.6f);
        using var curve = new GraphicsPath();
        curve.AddBezier(44, 118, 101, 160, 113, 19, 177, 63);
        using var outline = new Pen(p.Accent, 23) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var body = new Pen(p.Selected, 19) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawPath(outline, curve); g.DrawPath(body, curve);
        using var ring = new Pen(p.Accent, 2); using var inside = new SolidBrush(p.Raised);
        foreach (var point in new[] { new Point(44, 118), new Point(177, 63), new Point(249, 110) })
        {
            g.FillEllipse(inside, point.X - 13, point.Y - 13, 26, 26);
            g.DrawEllipse(ring, point.X - 13, point.Y - 13, 26, 26);
        }
        using var timing = new Pen(Color.FromArgb(105, p.Accent), 1.6f);
        float pulse = (float)Math.Sin(Phase * 2.6) * 4;
        g.DrawEllipse(timing, 219 - pulse, 80 - pulse, 60 + 2 * pulse, 60 + 2 * pulse);
        g.DrawEllipse(timing, 20 + pulse, 94 + pulse, 48 - 2 * pulse, 48 - 2 * pulse);
        // Follow the cubic curve of the slider body.
        float t = (float)(0.5 - 0.5 * Math.Cos(Phase * 1.6)), u = 1 - t;
        float xPos = 44*u*u*u + 303*u*u*t + 339*u*t*t + 177*t*t*t;
        float yPos = 118*u*u*u + 480*u*u*t + 57*u*t*t + 63*t*t*t;
        using var ball = new SolidBrush(p.Accent);
        g.FillEllipse(ball, xPos - 5, yPos - 5, 10, 10);
        g.Restore(state);
    }
}

internal sealed class HomePage : UserControl
{
    readonly TableLayoutPanel recent = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
    readonly TableLayoutPanel shortcuts = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
    readonly BeatmapArt art = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    readonly Action<RecentPool> openRecent;
    readonly WorkspaceButton library, practice, downloads;
    string projectId, jobId;
    readonly ToolTip tips = new();
    readonly LinkLabel resume = new() { AutoSize = false, Dock = DockStyle.Top, Height = 28, AutoEllipsis = true, UseMnemonic = false,
        LinkBehavior = LinkBehavior.HoverUnderline, Visible = false, Margin = new Padding(0, 3, 0, 0) };
    RecentPool lastTournament;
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

    internal HomePage(Action<int> navigate, Action<RecentPool> openRecent, Action<string> openProject, Action<string> openJob, Action settings)
    {
        this.openRecent = openRecent;
        Disposed += (_, _) => tips.Dispose();
        resume.LinkClicked += (_, _) => { if (lastTournament != null) openRecent(lastTournament); };
        Dock = DockStyle.Fill; AutoScroll = true;
        var stack = Page(); stack.Dock = DockStyle.Top; stack.AutoSize = true; stack.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        stack.Padding = new Padding(Design.Inset, 12, Design.Inset, 16); Controls.Add(stack);
        var hero = ThemeManager.Mark(new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(0), Margin = new Padding(0, 0, 0, 14) }, Tone.Surface);
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63)); hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
        var copy = ThemeManager.Mark(new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Padding = new Padding(20, 12, 0, 12), Margin = Padding.Empty }, Tone.Surface);
        copy.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); hero.Controls.Add(copy, 0, 0);
        Add(copy, DeskUI.Text(T("Маппулы и коллекции", "Mappools and collections"), 19));
        var hint = DeskUI.Text(T("Открой ссылку osu!Collector или импортируй пул из файла.", "Open an osu!Collector link or import a pool from a file."), 11, Tone.Muted);
        Add(copy, hint); Add(copy, resume);
        var actions = ThemeManager.Mark(Row(Button(T("Открыть турнир", "Open tournament"), () => navigate(2), true), Button(T("Скачать коллекцию", "Download collection"), () => navigate(1))), Tone.Surface);
        actions.Margin = new Padding(0, 8, 0, 0); Add(copy, actions);
        hero.Controls.Add(ThemeManager.Mark(art, Tone.Raised), 1, 0); Add(stack, hero);
        library = new WorkspaceButton(DeskIcon.Library, T("Мои коллекции", "My collections"), T("Карты и резервные копии osu!stable", "osu!stable maps and backups"), () => navigate(3));
        practice = new WorkspaceButton(DeskIcon.Practice, T("Тренировки", "Training sheets"), T("Проекты, попытки и состав команды", "Projects, attempts and team lineups"), () => openProject(projectId));
        shortcuts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); shortcuts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        shortcuts.RowStyles.Add(new RowStyle(SizeType.Absolute, 72)); shortcuts.Controls.Add(library, 0, 0); shortcuts.Controls.Add(practice, 1, 0);
        library.Margin = new Padding(0, 0, 4, 0); practice.Margin = new Padding(4, 0, 0, 0); Add(stack, shortcuts);
        var activity = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 14, 0, 0) };
        activity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 59)); activity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 41));
        var heading = DeskUI.Text(T("Недавно открытые", "Recently opened"), Design.Section); activity.Controls.Add(heading, 0, 0);
        activity.Controls.Add(DeskUI.Text(T("Загрузки", "Downloads"), Design.Section), 1, 0);
        recent.Margin = new Padding(0, 0, 8, 0); recent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); activity.Controls.Add(recent, 0, 1);
        downloads = new WorkspaceButton(DeskIcon.Downloads, T("Центр загрузок", "Download center"), T("Очередь пуста", "Queue is empty"), () => openJob(jobId));
        downloads.Dock = DockStyle.Top; downloads.Height = 57; activity.Controls.Add(downloads, 1, 1);
        Add(stack, activity); Add(stack, GameStatus);
        recent.AutoSize = false;
        activity.RowCount = 2;
        activity.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        activity.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        GameStatus.LinkClicked += (s, e) => settings();
        void Fit()
        {
            bool showArt = ClientSize.Width >= LogicalToDeviceUnits(680);
            hero.ColumnStyles[1].Width = showArt ? 37 : 0; hero.ColumnStyles[0].Width = showArt ? 63 : 100; art.Visible = showArt;
            hint.MaximumSize = new Size(Math.Max(1, copy.ClientSize.Width - copy.Padding.Horizontal - hint.Margin.Horizontal), 0);
        }
        Resize += (s, e) => Fit(); copy.Resize += (s, e) => hint.MaximumSize = new Size(Math.Max(1, copy.ClientSize.Width - copy.Padding.Horizontal - hint.Margin.Horizontal), 0);
        VisibleChanged += (s, e) => { if (Visible) _ = RefreshRecent(); };
    }
    internal void ApplyLanguage()
    {
        library.Text = library.AccessibleName = T("Мои коллекции", "My collections");
        library.AccessibleDescription = T("Карты и резервные копии osu!stable", "osu!stable maps and backups");
        practice.Text = practice.AccessibleName = T("Тренировки", "Training sheets");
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
        lastTournament = items.FirstOrDefault(x => x.PageIndex == 2);
        resume.Visible = lastTournament != null;
        resume.Text = T("Продолжить турнир · ", "Continue tournament · ") + lastTournament?.Name;
        tips.SetToolTip(resume, resume.Text);
        job = Jobs.Active ?? job; jobId = job?.Id; projectId = project?.Id;
        downloads.Text = downloads.AccessibleName = string.IsNullOrWhiteSpace(job?.Name) ? T("Центр загрузок", "Download center") : job.Name;
        downloads.AccessibleDescription = job == null ? T("Очередь пуста", "Queue is empty") : UiText.State(job.State);
        practice.AccessibleDescription = project == null ? T("Проекты, попытки и состав команды", "Projects, attempts and team lineups") : T("Продолжить · ", "Continue · ") + project.Name;
        tips.SetToolTip(practice, practice.AccessibleDescription);
        tips.SetToolTip(downloads, downloads.Text + "\n" + downloads.AccessibleDescription);
        RefreshJob();
        downloads.Invalidate(); practice.Invalidate();
        recent.SuspendLayout();
        try
        {
            while (recent.Controls.Count > 0) { tips.SetToolTip(recent.Controls[0], null); recent.Controls[0].Dispose(); }
            recent.RowStyles.Clear(); recent.RowCount = 0;
            recent.Height = LogicalToDeviceUnits(58 * Math.Clamp(items.Length, 1, 3));
            foreach (var item in items.Take(3))
            {
                bool tournament = item.PageIndex == 2;
                var button = new WorkspaceButton(tournament ? DeskIcon.Tournament : DeskIcon.Collection, item.Name,
                    tournament ? T("Турнирный пул", "Tournament pool") : T("Коллекция osu!Collector", "osu!Collector collection"), () => openRecent(item));
                tips.SetToolTip(button, item.Name + "\n" + item.Url);
                int row = recent.RowCount++; recent.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(58))); recent.Controls.Add(button, 0, row);
            }
            if (items.Length == 0)
                Add(recent, DeskUI.Text(T("Здесь появятся турниры и коллекции, которые ты откроешь по ссылке.", "Tournaments and collections you open by URL will appear here."), 10, Tone.Muted));
            ThemeManager.Apply(recent);
        }
        finally { recent.ResumeLayout(true); }
    }
}

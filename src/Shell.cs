using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
using static DeskUI;

internal sealed class Shell : DarkForm
{
    readonly Panel host = new() { Dock = DockStyle.Fill };
    readonly Panel top = new() { Dock = DockStyle.Top, Height = 54 };
    readonly Panel curtain = new() { Dock = DockStyle.Fill, Visible = false };
    readonly FlowLayoutPanel drawer = new() { Dock = DockStyle.Left, Width = 270, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12), AutoScroll = true };
    readonly PictureBox scrim = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.StretchImage };
    readonly Button menu, appearance, center;
    readonly FlowLayoutPanel rail = new() { Dock = DockStyle.Left, Width = 62, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(6, 10, 4, 4), AutoScroll = true };
    readonly ToolTip tooltips = new();
    readonly WorkspaceButton[] shortcuts = new WorkspaceButton[7];
    readonly Label section = DeskUI.Text("", 12);
    readonly Control[] screens = new Control[6];
    readonly Button[] nav = new Button[7];
    readonly Window tournament;
    readonly HomePage home;
    int current;
    int expandedWidth;
    readonly System.Windows.Forms.Timer slide = new() { Interval = Design.SlideFrame };
    string[] Names() => new[] { T("Главная", "Home"), T("Скачать коллекцию", "Download collection"), T("Турнирные пулы", "Tournament pools"), T("Менеджер коллекций", "Collection manager"), T("Тренировки", "Training sheets"), T("Загрузки", "Downloads"), T("Настройки", "Settings") };
    internal Shell()
    {
        Text = "PoolDesk " + BuildInfo.Version; Font = new Font("Segoe UI", 10); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(760, 530); Size = new Size(1100, 780); StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); KeyPreview = true;
        menu = Button("☰", ToggleMenu); menu.AccessibleName = T("Открыть меню", "Open navigation");
        appearance = Button(T("Тема", "Theme"), ChooseTheme); appearance.AccessibleName = T("Сменить тему", "Change theme");
        appearance.MinimumSize = new Size(100, appearance.MinimumSize.Height);
        center = Button(T("Загрузки", "Downloads"), () => Navigate(5));
        var chrome = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Padding = new Padding(8, 2, 8, 2), Margin = Padding.Empty };
        foreach (var style in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize })
            chrome.ColumnStyles.Add(new ColumnStyle(style, style == SizeType.Percent ? 100 : 0));
        chrome.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var brand = DeskUI.Text("PoolDesk", 14); brand.Anchor = section.Anchor = AnchorStyles.Left;
        section.AutoSize = false;
        section.AutoEllipsis = true;
        section.Dock = DockStyle.Fill;
        section.TextAlign = ContentAlignment.MiddleLeft;
        chrome.Resize += (_, _) => brand.Visible = chrome.Width >= menu.Width + center.Width + appearance.Width + brand.Width + LogicalToDeviceUnits(190);
        menu.Anchor = appearance.Anchor = center.Anchor = AnchorStyles.Left;
        chrome.Controls.Add(menu, 0, 0); chrome.Controls.Add(brand, 1, 0); chrome.Controls.Add(section, 2, 0); chrome.Controls.Add(center, 3, 0); chrome.Controls.Add(appearance, 4, 0);
        top.Controls.Add(chrome); Body.Controls.Add(host); Body.Controls.Add(rail); Body.Controls.Add(top);
        tournament = new Window(); tournament.Embed(); screens[2] = tournament;
        home = new HomePage(Navigate, OpenRecent, id => { Navigate(4); ((TrainingPage)screens[4]).SelectProject(id); },
            id => { Navigate(5); ((DownloadsPage)screens[5]).SelectJob(id); }, () => OpenSettings(true)); screens[0] = home;
        curtain.Controls.Add(scrim); scrim.Controls.Add(drawer); host.Controls.Add(curtain);
        scrim.Click += (s, e) => CloseMenu();
        scrim.Paint += (s, e) => { using var b = new SolidBrush(Color.FromArgb(54, Color.Black)); e.Graphics.FillRectangle(b, scrim.ClientRectangle); };
        var heading = DeskUI.Text(T("Навигация", "Navigation"), 17); drawer.Controls.Add(heading);
        for (int i = 0; i < nav.Length; i++)
        {
            int n = i; nav[i] = Button(Names()[i], () => Navigate(n)); nav[i].Width = 235; nav[i].AutoSize = false; nav[i].Height = 42; nav[i].TextAlign = ContentAlignment.MiddleLeft; drawer.Controls.Add(nav[i]);
            var shortcut = new WorkspaceButton((DeskIcon)i, Names()[i], Names()[i], () => Navigate(n), true) { Dock = DockStyle.None, Size = new Size(46, 42) };
            shortcuts[i] = shortcut; rail.Controls.Add(shortcut); tooltips.SetToolTip(shortcut, Names()[i]);
        }
        Resize += (s, e) => rail.Visible = ClientSize.Width >= LogicalToDeviceUnits(980);
        tooltips.SetToolTip(menu, T("Меню (F10)", "Navigation (F10)"));
        slide.Tick += (s, e) => { drawer.Width = Math.Min(expandedWidth, drawer.Width + Math.Max(8, (expandedWidth - drawer.Width) / 3)); if (drawer.Width >= expandedWidth) slide.Stop(); };
        KeyDown += (s, e) => {
            if (e.KeyCode == Keys.Escape && curtain.Visible) { e.SuppressKeyPress = true; CloseMenu(); }
            else if (e.KeyCode == Keys.F10) { e.SuppressKeyPress = true; ToggleMenu(); }
            else if (e.KeyData == (Keys.Control | Keys.F) && !curtain.Visible) {
                if (current == 1) ((CollectionPage)screens[1]).FocusSearch();
                else if (current == 2) tournament.FocusSearch();
                else if (current == 3) ((ManagerPage)screens[3]).FocusSearch();
                else return;
                e.SuppressKeyPress = true;
            }
        };
        FormClosing += (s, e) => {
            var practice = screens[4] as TrainingPage;
            if (Jobs.Busy || tournament.Working || practice?.Working == true || screens[1] is CollectionPage { Working: true } || screens[3] is ManagerPage { Working: true })
            {
                e.Cancel = true;
                DarkForm.ShowMessage(this, T("Операция ещё идёт. Дождись окончания или отмени задание в загрузках.", "An operation is in progress. Wait or cancel the job in Downloads."));
            }
            else if (practice?.HasUnsaved == true)
                e.Cancel = !Confirm(this, T("В тренировочных проектах есть несохранённые правки. Закрыть и потерять их?", "Practice projects contain unsaved edits. Close and discard them?"));
        };
        FormClosed += (s, e) => { MapActions.Stop(); Jobs.Changed -= JobChanged; slide.Dispose(); tooltips.Dispose(); scrim.Image?.Dispose(); if (!tournament.IsDisposed) tournament.Dispose(); };
        Jobs.Changed += JobChanged; Navigate(0); ThemeManager.Apply(this);
        Shown += async (s, e) => {
            var area = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
            if (StartPosition != FormStartPosition.Manual)
                Location = new Point(Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
            await RefreshGameStatus();
        };
    }
    protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg == 0x001A && IsHandleCreated && AppSettings.Current.Theme == "System") BeginInvoke(new Action(() => { if (!IsDisposed) { Palette.RefreshSystem(); ApplyTheme(); } })); }
    void OpenRecent(RecentPool item)
    {
        int page = item.PageIndex;
        if (page < 1) return;
        Navigate(page);
        if (page == 2) tournament.OpenSource(item.Url);
        else ((CollectionPage)screens[1]).OpenSource(item.Url);
    }
    async Task RefreshGameStatus()
    {
        string saved = AppSettings.Current.OsuFolder;
        bool found;
        try { found = await Task.Run(() => OsuLocator.Valid(saved) || OsuLocator.Find(saved).Count > 0); }
        catch (Exception ex) { CrashLog.Write(ex); found = false; }
        if (!IsDisposed && saved == AppSettings.Current.OsuFolder)
            home.GameStatus.Text = found ? T("osu!stable найден · Папка игры", "osu!stable found · Game folder") : T("Указать папку osu!stable", "Choose osu!stable folder");
    }
    void OpenSettings(bool gameTab)
    {
        if (Jobs.Busy || tournament.Working || screens[1] is CollectionPage { Working: true } || screens[3] is ManagerPage { Working: true } || screens[4] is TrainingPage { Working: true })
        {
            ShowMessage(this, T("Дождись окончания операции перед изменением настроек.", "Wait for the current operation before changing settings."));
            return;
        }
        using var settings = new SettingsDialog();
        if (gameTab) settings.SelectGameTab();
        bool previous = L.English;
        string root = AppSettings.Current.OsuFolder;
        if (settings.ShowDialog(this) != DialogResult.OK) return;
        if (previous != L.English) ApplyLanguage();
        if (root != AppSettings.Current.OsuFolder)
        {
            tournament.ResetLibrary();
            (screens[1] as CollectionPage)?.ResetLibrary();
            (screens[3] as ManagerPage)?.ResetLibrary();
        }
        ApplyTheme(); _ = RefreshGameStatus();
    }
    internal void ApplyLanguage()
    {
        SuspendLayout();
        try
        {
            TranslateControls(this);
            RefreshChromeLanguage();
            var names = Names();
            section.Text = " / " + names[current];
            center.Text = names[5] + (Jobs.Busy ? "  ●" : "");
            tooltips.SetToolTip(menu, T("Меню (F10)", "Navigation (F10)"));
            for (int i = 0; i < names.Length; i++)
            {
                shortcuts[i].Text = shortcuts[i].AccessibleName = shortcuts[i].AccessibleDescription = nav[i].Text = names[i];
                tooltips.SetToolTip(shortcuts[i], names[i]);
            }
            tournament.ApplyLanguage();
            (screens[1] as CollectionPage)?.ApplyLanguage();
            (screens[3] as ManagerPage)?.ApplyLanguage();
            (screens[4] as TrainingPage)?.ApplyLanguage();
            (screens[5] as DownloadsPage)?.ApplyLanguage();
            home.ApplyLanguage();
            _ = RefreshGameStatus();
        }
        finally { ResumeLayout(true); }
    }
    internal void AddToPractice(string stage, Chart map)
    {
        Navigate(4);
        ((TrainingPage)screens[4]).AddChart(stage, map);
    }
    internal void Navigate(int i)
    {
        CloseMenu();
        if (i == 6) { OpenSettings(false); return; }
        screens[i] ??= i switch { 1 => new CollectionPage(), 3 => new ManagerPage(), 4 => new TrainingPage(() => tournament.OpenPool), 5 => new DownloadsPage(), _ => throw new ArgumentOutOfRangeException() };
        foreach (var c in screens.Where(c => c != null && c.Parent == host)) c.Visible = false;
        var next = screens[i]; if (next.Parent == null) { next.Dock = DockStyle.Fill; host.Controls.Add(next); ThemeManager.Apply(next); }
        current = i; next.Visible = true; next.BringToFront(); section.Text = " / " + Names()[i];
        for (int n = 0; n < shortcuts.Length; n++) { shortcuts[n].Current = i == n; shortcuts[n].Invalidate(); }
        if (next is ManagerPage manager) manager.ActivatePage();
        next.SelectNextControl(null, true, true, true, true);
    }
    void ChooseTheme()
    {
        int n = Choice.Pick(this, T("Тема оформления", "Appearance"), ThemeLabels(), Array.IndexOf(Palette.Themes, AppSettings.Current.Theme));
        if (n < 0) return; var next = AppSettings.Current.Copy(); next.Theme = Palette.Themes[n]; next.Apply(); ApplyTheme();
    }
    internal static string[] ThemeLabels() => new[] { T("Как в Windows", "System default"), T("Тёмная", "Dark"), T("Светлая", "Light"), T("Фиолетовая", "Purple") };
    void ApplyTheme() { ThemeManager.Apply(this); home.RefreshMotion(); Invalidate(true); }
    int lastJobRevision = -1;
    void JobChanged() {
        if (IsDisposed) return;
        if (lastJobRevision == Jobs.Revision) { if (home.Visible) home.RefreshJob(); return; }
        lastJobRevision = Jobs.Revision; center.Text = Jobs.Busy ? Names()[5] + "  ●" : Names()[5];
        if (home.Visible) _ = home.RefreshRecent();
    }
    internal void ToggleMenu()
    {
        if (curtain.Visible) { CloseMenu(); return; }
        var next = screens[current]; var bitmap = new Bitmap(Math.Max(1, next.Width), Math.Max(1, next.Height));
        try { next.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); } catch { using var g = Graphics.FromImage(bitmap); g.Clear(Palette.Current.Canvas); }
        scrim.Image = bitmap;
        scrim.SizeMode = PictureBoxSizeMode.Normal;
        scrim.Dock = DockStyle.Fill; drawer.Dock = DockStyle.None; drawer.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        curtain.Visible = true; curtain.BringToFront(); drawer.BringToFront(); expandedWidth = Math.Min(host.Width / 2, 285 * DeviceDpi / 96); drawer.Bounds = new Rectangle(0, 0, expandedWidth, curtain.ClientSize.Height);
        next.Visible = false;
        for (int i = 0; i < nav.Length; i++) { ((ReadableButton)nav[i]).NavigationActive = i == current; ThemeManager.Mark(nav[i], Tone.Surface); ThemeManager.Apply(nav[i]); }
        if (AppSettings.Current.Motion && SystemInformation.UIEffectsEnabled) { drawer.Width = expandedWidth / 2; slide.Start(); }
        nav[current].Focus();
    }
    void CloseMenu()
    {
        if (!curtain.Visible) return; slide.Stop(); curtain.Visible = false; var old = scrim.Image; scrim.Image = null; old?.Dispose(); screens[current].Visible = true; menu.Focus();
    }
}
internal static class BuildInfo
{
    internal static Bitmap Logo(int size)
    {
        using var stream = typeof(BuildInfo).Assembly.GetManifestResourceStream("PoolDesk.Logo");
        using var icon = stream == null ? Icon.ExtractAssociatedIcon(Application.ExecutablePath) : new Icon(stream, new Size(size, size));
        return icon.ToBitmap();
    }
    internal static string Version => typeof(BuildInfo).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().First().InformationalVersion.Split('+')[0];
}
internal sealed class Startup : ApplicationContext
{
    readonly Form splash;
    internal Startup()
    {
        splash = new Form { Text = "PoolDesk", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(360, 176), BackColor = Palette.Dark.Canvas };
        var mark = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.CenterImage, Image = BuildInfo.Logo(64) };
        var status = new Label { Dock = DockStyle.Bottom, Height = 52, Text = "PoolDesk", TextAlign = ContentAlignment.MiddleCenter, ForeColor = Palette.Dark.Text, Font = new Font("Segoe UI Semibold", 13) };
        splash.Disposed += (_, _) => mark.Image?.Dispose();
        splash.Controls.Add(mark); splash.Controls.Add(status);
        splash.Shown += async (s, e) =>
        {
            try { await Task.Run(() => { AppSettings.Load(); L.Load(); }); var shell = new Shell(); MainForm = shell; shell.Show(); splash.Close(); }
            catch (Exception ex) { MessageBox.Show(Problem(ex), "PoolDesk"); splash.Close(); ExitThread(); }
        };
        splash.Show();
    }
}

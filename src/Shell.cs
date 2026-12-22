using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
using static DeskUI;

internal sealed class Shell : DarkForm, IMessageFilter
{
    readonly Panel host = new() { Dock = DockStyle.Fill };
    bool readingFile;
    readonly FlowLayoutPanel drawer = new() { Visible = false, Dock = DockStyle.None, Width = 270, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12), AutoScroll = true };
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
    long slideStart;
    readonly System.Windows.Forms.Timer slide = new() { Interval = Design.SlideFrame };
    string[] Names() => new[] { T("Главная", "Home"), T("Скачать карты", "Download maps"), T("Турниры", "Tournaments"), T("Мои коллекции", "My collections"), T("Тренировки", "Practice"), T("Загрузки", "Downloads"), T("Настройки", "Settings") };
    internal Shell()
    {
        Text = "PoolDesk " + BuildInfo.Version; Font = new Font("Segoe UI", 10); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(760, 530); Size = new Size(1240, 800); StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); KeyPreview = true;
        TitleBar.Height = 58;
        caption.Visible = false;
        menu = Button("☰", ToggleMenu);
        menu.AutoSize = false;
        menu.Size = new Size(52, 36);
        menu.AccessibleName = T("Открыть меню", "Open navigation");
        appearance = Button(T("Тема", "Theme"), ChooseTheme);
        appearance.AccessibleName = T("Сменить тему", "Change theme");
        appearance.MinimumSize = new Size(82, appearance.MinimumSize.Height);
        center = Button(T("Загрузки", "Downloads"), () => Navigate(5));
        center.Visible = Jobs.Busy;
        var chrome = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Padding = new Padding(8, 2, 8, 2), Margin = Padding.Empty };
        for (int i = 0; i < chrome.ColumnCount; i++)
            chrome.ColumnStyles.Add(i == 3 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        chrome.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var logo = new PictureBox { Image = BuildInfo.Logo(36), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(30, 30), Anchor = AnchorStyles.Left, Margin = new Padding(5, 0, 6, 0) };
        logo.Disposed += (_, _) => logo.Image.Dispose();
        var brand = DeskUI.Text("PoolDesk", 14);
        brand.Margin = new Padding(0, 0, 16, 0);
        brand.Anchor = menu.Anchor = appearance.Anchor = center.Anchor = AnchorStyles.Left;
        section.AutoSize = false;
        section.AutoEllipsis = true;
        section.Dock = DockStyle.Fill;
        section.TextAlign = ContentAlignment.MiddleLeft;
        MakeDraggable(brand); MakeDraggable(logo); MakeDraggable(section); MakeDraggable(chrome);
        tooltips.SetToolTip(brand, Text);
        chrome.Controls.Add(menu, 0, 0);
        chrome.Controls.Add(logo, 1, 0);
        chrome.Controls.Add(brand, 2, 0);
        chrome.Controls.Add(section, 3, 0);
        chrome.Controls.Add(center, 4, 0);
        chrome.Controls.Add(appearance, 5, 0);
        TitleBar.Controls.Add(chrome);
        chrome.BringToFront();
        Body.Controls.Add(host);
        Body.Controls.Add(rail);
        tournament = new Window(); tournament.Embed(); screens[2] = tournament;
        home = new HomePage(Navigate, OpenRecent, id => { Navigate(4); ((TrainingPage)screens[4]).SelectProject(id); },
            id => { Navigate(5); ((DownloadsPage)screens[5]).SelectJob(id); }, () => OpenSettings(true), BrowsePool); screens[0] = home;
        host.Controls.Add(drawer);
        drawer.Paint += (_, e) => {
            using var edge = new Pen(Palette.Current.Stroke);
            e.Graphics.DrawLine(edge, drawer.Width - 1, 0, drawer.Width - 1, drawer.Height);
        };
        Disposed += (_, _) => Application.RemoveMessageFilter(this);
        var heading = DeskUI.Text(T("Навигация", "Navigation"), 17); drawer.Controls.Add(heading);
        for (int i = 0; i < nav.Length; i++)
        {
            int n = i; nav[i] = Button(Names()[i], () => Navigate(n)); nav[i].Margin = new Padding(0, 3, 0, 3); nav[i].Width = 235; nav[i].AutoSize = false; nav[i].Height = 42; nav[i].TextAlign = ContentAlignment.MiddleLeft; drawer.Controls.Add(nav[i]);
            var shortcut = new WorkspaceButton((DeskIcon)i, Names()[i], Names()[i], () => Navigate(n), true) { Dock = DockStyle.None, Size = new Size(46, 42) };
            shortcuts[i] = shortcut; rail.Controls.Add(shortcut); tooltips.SetToolTip(shortcut, Names()[i]);
        }
        Resize += (_, _) => FitNavigation();
        DpiChanged += (_, _) => BeginInvoke(new Action(FitNavigation));
        Shown += (_, _) => FitNavigation();
        tooltips.SetToolTip(menu, T("Меню (F10)", "Navigation (F10)"));
        slide.Tick += (s, e) => {
            double remaining = Math.Max(0, 1 - (Environment.TickCount64 - slideStart) / (double)Design.SlideDuration);
            drawer.Left = -(int)Math.Round(drawer.Width * remaining * remaining * remaining);
            if (drawer.Left == 0) slide.Stop();
        };
        KeyDown += (s, e) => {
            if (e.KeyCode == Keys.Escape && drawer.Visible) { e.SuppressKeyPress = true; CloseMenu(); }
            else if (e.KeyCode == Keys.F10) { e.SuppressKeyPress = true; ToggleMenu(); }
            else if (e.KeyData == (Keys.Control | Keys.L)) {
                e.SuppressKeyPress = true;
                Navigate(0);
                home.FocusAddress();
            }
            else if (e.KeyData == (Keys.Control | Keys.O)) {
                e.SuppressKeyPress = true;
                CloseMenu();
                BrowsePool();
            }
            else if (e.KeyData == (Keys.Control | Keys.F) && !drawer.Visible) {
                if (current == 0) home.FocusAddress();
                else if (current == 1) ((CollectionPage)screens[1]).FocusSearch();
                else if (current == 2) tournament.FocusSearch();
                else if (current == 3) ((ManagerPage)screens[3]).FocusSearch();
                else if (current == 5) ((DownloadsPage)screens[5]).FocusSearch();
                else return;
                e.SuppressKeyPress = true;
            }
        };
        FormClosing += (s, e) => {
            var practice = screens[4] as TrainingPage;
            if (readingFile || Jobs.Busy || tournament.Working || practice?.Working == true || screens[1] is CollectionPage { Working: true } || screens[3] is ManagerPage { Working: true })
            {
                e.Cancel = true;
                DarkForm.ShowMessage(this, T("Операция ещё идёт. Дождись окончания или отмени задание в загрузках.", "An operation is in progress. Wait or cancel the job in Downloads."));
            }
            else if (practice?.HasUnsaved == true)
                e.Cancel = !Confirm(this, T("В тренировочных проектах есть несохранённые правки. Закрыть и потерять их?", "Practice projects contain unsaved edits. Close and discard them?"));
        };
        notice.Tick += (_,_) => { notice.Stop(); section.Text = " / " + Names()[current]; section.ForeColor = Palette.Current.Text; };
        FormClosed += (s, e) => { MapActions.Stop(); Jobs.Changed -= JobChanged; slide.Dispose(); tooltips.Dispose(); if (!tournament.IsDisposed) tournament.Dispose(); };
        AllowDrop = true;
        DragEnter += (_,e) => { if (DroppedFile(e) != null) e.Effect = DragDropEffects.Copy; };
        DragDrop += (_, e) => {
            if (DroppedFile(e) is string file) OpenFile(file);
        };
        Jobs.Changed += JobChanged; Navigate(0); ThemeManager.Apply(this);
        Shown += async (s, e) => {
            var area = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
            if (StartPosition != FormStartPosition.Manual)
                Location = new Point(Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
            await RefreshGameStatus();
        };
    }
    void FitNavigation()
    {
        if (IsDisposed || shortcuts[^1] == null) return;
        bool expanded = ClientSize.Width >= LogicalToDeviceUnits(1140);
        rail.Visible = ClientSize.Width >= LogicalToDeviceUnits(890);
        menu.Visible = !expanded;
        rail.Width = LogicalToDeviceUnits(expanded ? 196 : 64);
        rail.Padding = new Padding(LogicalToDeviceUnits(7), LogicalToDeviceUnits(16), 0, 0);
        foreach (var shortcut in shortcuts)
        {
            shortcut.Width = rail.Width - LogicalToDeviceUnits(14);
            shortcut.Height = LogicalToDeviceUnits(43);
            shortcut.Invalidate();
        }
    }
    void BrowsePool()
    {
        if (readingFile) return;
        string path = PickFile(this, PoolFiles.Filter, false);
        if (path != null) OpenFile(path);
    }
    void OpenFile(string path) => _ = GuardAsync(this, () => ImportFile(path));
    internal async Task ImportFile(string path)
    {
        if (readingFile) return;
        readingFile = true;
        home.SetBusy(true);
        try
        {
            var parsed = await Task.Run(() => PoolFiles.Read(path, null));
            if (IsDisposed) return;
            int page = parsed.Tournament ? 2 : 1;
            if (!CanOpen(page)) return;
            Navigate(page);
            if (parsed.Tournament) tournament.ShowFile(parsed, path);
            else await ((CollectionPage)screens[1]).LoadMaps(path, parsed);
        }
        finally
        {
            readingFile = false;
            if (!IsDisposed) home.SetBusy(false);
        }
    }
    bool CanOpen(int page)
    {
        bool working = page == 2 ? tournament.Working : screens[1] is CollectionPage { Working: true };
        if (working) Notify(T("Дождись завершения текущей операции.", "Wait for the current operation to finish."));
        return !working;
    }
    internal bool CanUpdate => !readingFile && !Jobs.Busy && !tournament.Working && screens[4] is not TrainingPage { Working: true }
        && screens[4] is not TrainingPage { HasUnsaved: true } && screens[1] is not CollectionPage { Working: true }
        && screens[3] is not ManagerPage { Working: true };
    static string DroppedFile(DragEventArgs e) =>
        e.Data?.GetData(DataFormats.FileDrop) is string[] { Length:1 } files &&
        System.IO.Path.GetExtension(files[0]).ToLowerInvariant() is ".json" or ".csv" ? files[0] : null;
    protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg == 0x001A && IsHandleCreated && AppSettings.Current.Theme == "System") BeginInvoke(new Action(() => { if (!IsDisposed) { Palette.RefreshSystem(); ApplyTheme(); } })); }
    void OpenRecent(RecentPool item)
    {
        int page = item.PageIndex;
        if (page < 1 || !CanOpen(page)) return;
        Navigate(page);
        if (page == 2) tournament.OpenSource(item.Url);
        else ((CollectionPage)screens[1]).OpenSource(item.Url);
    }
    async Task RefreshGameStatus()
    {
        string saved = AppSettings.Current.OsuFolder;
        bool found;
        try { found = await Task.Run(() => OsuLocator.ConfiguredOrUnique(saved) != null); }
        catch (Exception ex) { CrashLog.Write(ex); found = false; }
        if (!IsDisposed && saved == AppSettings.Current.OsuFolder)
            home.GameStatus.Text = found ? T("osu!stable найден · Папка игры", "osu!stable found · Game folder") : T("Указать папку osu!stable", "Choose osu!stable folder");
    }
    void OpenSettings(bool gameTab)
    {
        if (readingFile || Jobs.Busy || tournament.Working || screens[1] is CollectionPage { Working: true } || screens[3] is ManagerPage { Working: true } || screens[4] is TrainingPage { Working: true })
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
        ApplyTheme(); _ = RefreshGameStatus(); Notify(T("Настройки сохранены","Settings saved"));
    }
    readonly System.Windows.Forms.Timer notice = new() { Interval = 2100 };
    protected override void Dispose(bool disposing)
    {
        if (disposing) notice.Dispose();
        base.Dispose(disposing);
    }
    internal void Notify(string message)
    {
        notice.Stop();
        section.Text = " / " + message;
        section.ForeColor = Palette.Current.Accent;
        notice.Start();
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
        notice.Stop(); section.ForeColor = Palette.Current.Text;
        current = i; next.Visible = true; next.BringToFront(); section.Text = " / " + Names()[i];
        for (int n = 0; n < shortcuts.Length; n++) { shortcuts[n].Current = i == n; shortcuts[n].Invalidate(); }
        if (next is ManagerPage manager) manager.ActivatePage();
        if (i == 0) home.FocusAddress();
        else next.SelectNextControl(null, true, true, true, true);
    }
    void ChooseTheme()
    {
        int n = Choice.Pick(this, T("Тема оформления", "Appearance"), ThemeLabels(), Array.IndexOf(Palette.Themes, AppSettings.Current.Theme));
        if (n < 0) return; var next = AppSettings.Current.Copy(); next.Theme = Palette.Themes[n]; next.Apply(); ApplyTheme();
    }
    internal static string[] ThemeLabels() => new[] { T("Как в Windows", "System default"), T("Тёмная", "Dark"), T("Светлая", "Light"), T("Фиолетовая", "Purple") };
    void ApplyTheme() { ThemeManager.Apply(this); home.RefreshMotion(); Invalidate(true); }
    internal void CollectionChanged() => (screens[1] as CollectionPage)?.MarkStale();
    internal void LibraryChanged()
    {
        CollectionChanged();
        tournament.MarkStale();
        (screens[3] as ManagerPage)?.MarkStale();
    }
    int lastJobRevision = -1;
    int libraryRevision = Jobs.LibraryRevision;
    void JobChanged() {
        if (IsDisposed) return;
        tournament.RefreshPause();
        if (lastJobRevision == Jobs.Revision) { if (home.Visible) home.RefreshJob(); return; }
        lastJobRevision = Jobs.Revision;
        if (libraryRevision != Jobs.LibraryRevision)
        {
            libraryRevision = Jobs.LibraryRevision;
            LibraryChanged();
        }
        center.Visible = Jobs.Busy;
        center.Text = Jobs.Busy ? Names()[5] + "  ●" : Names()[5];
        if (home.Visible) _ = home.RefreshRecent();
    }
    internal void ToggleMenu()
    {
        if (drawer.Visible) { CloseMenu(); return; }
        drawer.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        int height = drawer.Padding.Vertical + drawer.Controls.Cast<Control>().Sum(c => c.Height + c.Margin.Vertical);
        int width = drawer.Padding.Horizontal + nav.Max(b => b.Width + b.Margin.Horizontal);
        if (height > host.Height) width += SystemInformation.VerticalScrollBarWidth;
        bool animate = AppSettings.Current.Motion && SystemInformation.UIEffectsEnabled;
        drawer.Bounds = new Rectangle(animate ? -width : 0, 0, width, host.ClientSize.Height);
        for (int i = 0; i < nav.Length; i++) {
            ((ReadableButton)nav[i]).NavigationActive = i == current;
            nav[i].Invalidate();
        }
        drawer.BringToFront();
        drawer.Visible = true;
        Application.AddMessageFilter(this);
        nav[current].Focus();
        if (animate) { slideStart = Environment.TickCount64; slide.Start(); }
    }
    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        // Dismiss on a click in the workspace without activating the control underneath.
        if (message.Msg is not (0x201 or 0x204 or 0x207) || !drawer.Visible) return false;
        var target = Control.FromChildHandle(message.HWnd);
        if (target == null || !host.Contains(target) || target == drawer || drawer.Contains(target)) return false;
        CloseMenu();
        return true;
    }
    void CloseMenu()
    {
        if (!drawer.Visible) return;
        Application.RemoveMessageFilter(this);
        slide.Stop();
        drawer.Visible = false;
        if (menu.Visible) menu.Focus(); else shortcuts[current].Focus();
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
            try { await Task.Run(() => { AppSettings.Load(); L.Load(); }); var shell = new Shell(); MainForm = shell; shell.Show(); splash.Close(); _ = Updates.Check(shell, true); }
            catch (Exception ex) { MessageBox.Show(Problem(ex), "PoolDesk"); splash.Close(); ExitThread(); }
        };
        splash.Show();
    }
}

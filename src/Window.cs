using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

class Window : DarkForm {
    internal static readonly Color Bg = Color.FromArgb(16,19,27), Surface = Color.FromArgb(25,30,41),
        Ink = Color.FromArgb(237,241,249), Muted = Color.FromArgb(151,163,185), Pink = Color.FromArgb(174,158,255),
        Line = Color.FromArgb(43,51,68), Warn = Color.FromArgb(244,188,111);
    readonly TextBox link = new TextBox();
    string collectionName = "";
    bool editingSource;
    readonly Label title = new Label(), status = new Label(), count = new Label(), detailTitle = new Label(), detailMeta = new Label();
    readonly LinkLabel detailLink = new LinkLabel(), notice = new LinkLabel();
    readonly ComboBox stages = new DarkComboBox();
    readonly DataGridView list = new DeskGrid();
    readonly TextBox mapSearch = DeskUI.Input("", 258);
    readonly ComboBox slotFamily = DeskUI.Combo();
    readonly Dictionary<Chart, DataGridViewRow> visibleRows = new();
    bool changingStage;
    FlowLayoutPanel brand, toolbar, filters;
    TableLayoutPanel detail;
    readonly SmoothProgress bar = new SmoothProgress();
    readonly Button open = ButtonOf(L.T("Открыть пул"),true), add = ButtonOf("",true);
    readonly Button recent=ButtonOf("",false), slot=ButtonOf("",false), stagePicker=ButtonOf("",false);
    readonly Button stageActions = ButtonOf("", false);
    readonly Button checkStage, shareStage, files, sync, more;
    readonly Button languageButton = new Button();
    readonly Label subtitle;
    Pool pool;
    LocalInventory library;
    CancellationTokenSource indexing;
    MapMatch Match(Chart map) => library?.Match(map) ?? LocalInventory.Resolve(map, null);
    bool stale;
    internal void ResetLibrary() { library = null; RefreshPresence(); MarkStale(); }
    internal void MarkStale()
    {
        stale = true;
        if (Visible && !busy) _ = CheckLocalMaps();
    }
    async Task CheckLocalMaps()
    {
        stale = false;
        indexing?.Cancel();
        var source = pool;
        var saved = AppSettings.Current.OsuFolder;
        sync.Text = "Smart Sync";
        library = null;
        RefreshPresence();
        if (source == null || IsDisposed) return;
        using var request = new CancellationTokenSource();
        indexing = request;
        try
        {
            var info = await Task.Run(() => {
                var root = OsuLocator.ConfiguredOrUnique(saved);
                if (root == null) return (inventory: (LocalInventory)null, changes: 0);
                var inventory = LocalInventory.Scan(Stable.Songs(root), request.Token, _ => { });
                var snapshots = SmartSync.Latest(source, root);
                int changes = snapshots.Sum(r => r.Snapshot.Compare(PoolSnapshot.Capture(source, r.Snapshot.Scope)).Count);
                return (inventory, changes);
            }, request.Token);
            if (IsDisposed || request.IsCancellationRequested || source != pool || AppSettings.Current.OsuFolder != saved) return;
            library = info.inventory;
            sync.Text = info.changes == 0 ? "Smart Sync" : "Smart Sync · " + info.changes;
            RefreshPresence();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { CrashLog.Write(ex); }
        finally { if (indexing == request) indexing = null; }
    }
    void RefreshPresence()
    {
        foreach (var (map, row) in visibleRows) row.Cells[4].Value = Match(map).Caption;
        ShowDetails();
    }
    bool busy, compactToolbar;
    readonly Button toolsButton=new Button(), pauseButton=ButtonOf("Pause",false), cancelButton=ButtonOf("Cancel",false);
    CancellationTokenSource transferCancel;
    DownloadControl transferControl;

    CancellationTokenSource ratingCancel;
    static Button ButtonOf(string label,bool accent) {
        var b = new ReadableButton { Text = label, AutoSize = true, MinimumSize = new Size(96,36), FlatStyle = FlatStyle.Flat,
            Padding = new Padding(10,4,10,4), Margin = new Padding(0,0,10,0), BackColor = accent ? Pink : Surface,
            ForeColor = accent ? Bg : Ink, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
        b.FlatAppearance.BorderSize = accent ? 0 : 1; b.FlatAppearance.BorderColor = Line;
        b.FlatAppearance.MouseOverBackColor = accent ? Color.FromArgb(194,181,255) : Color.FromArgb(38,45,60);
        return b;
    }
    FlowLayoutPanel Row() { return new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty }; }
    void StyleInput(TextBox t) { t.BackColor = Surface; t.ForeColor = Ink; t.BorderStyle = BorderStyle.FixedSingle; t.Margin = new Padding(0,8,12,8); }
    static Label LabelOf(string text, Color color, float size) {
        return new Label { UseMnemonic = false, Text = text, ForeColor = color, AutoSize = true, Font = new Font("Segoe UI Variable Text",size), Margin = Padding.Empty };
    }
    public Window() {
        Text = "PoolDesk "+BuildInfo.Version+" · osu!stable"; AutoScaleDimensions = new SizeF(96,96); AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(780,640); Size = new Size(1120,880);
        StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI Variable Text",10); BackColor = Bg; ForeColor = Ink;
        DoubleBuffered = true;
        Shown += delegate {
            if (!TopLevel) return;
            var area=Screen.FromControl(this).WorkingArea;
            MinimumSize=new Size(Math.Min(MinimumSize.Width,area.Width),Math.Min(MinimumSize.Height,area.Height));
            Size=new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
        };
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var page = new TableLayoutPanel { Dock = DockStyle.Top, Padding = new Padding(Design.Inset,10,Design.Inset,14), ColumnCount = 1, RowCount = 10 };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); viewport.Controls.Add(page); Body.Controls.Add(viewport);
        for(int i=0;i<10;i++) page.RowStyles.Add(i == 5 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.AutoSize));
        brand = Row(); brand.Margin = new Padding(0,0,0,12);
        var mark = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(34,34), Margin = new Padding(0,0,10,0) };
        brand.Controls.Add(mark); var brandName = LabelOf("PoolDesk",Ink,17); brandName.Font = new Font("Segoe UI Semibold",17); brand.Controls.Add(brandName);
        subtitle = LabelOf(L.T("НЕОФИЦИАЛЬНЫЙ · OSU!STABLE"),Muted,9); subtitle.Margin = new Padding(16,10,0,0); brand.Controls.Add(subtitle); page.Controls.Add(brand,0,0);
        var source = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        StyleInput(link); link.TabIndex = 0; open.TabIndex = 1; recent.TabIndex = 2; link.Dock = DockStyle.Fill; link.AccessibleName = L.T("Ссылка на osu!Collector");
        link.PlaceholderText = "https://osucollector.com/tournaments/…";
        source.ColumnCount=4; source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        files = ButtonOf("", false); files.TabIndex = 3; source.Controls.Add(files,3,0);
        files.Click+=async(s,e)=>{
            int n=pool == null ? 0 : Choice.Pick(this,UiText.Pick("Файл маппула","Pool file"),new[]{UiText.Pick("Открыть JSON / CSV","Open JSON / CSV"),UiText.Pick("Экспорт JSON","Export JSON")});
            if(n==0){var f=DeskUI.PickFile(this,PoolFiles.Filter,false);if(f!=null)await OpenFilePool(f);}
            if(n==1&&pool!=null){var f=DeskUI.PickFile(this,"PoolDesk (*.json)|*.json",true,"pool.json");if(f!=null)await Run(()=>Task.Run(()=>PoolFiles.Save(pool,f)));}
        };
        source.Controls.Add(recent,2,0);
        recent.Click+=delegate {
            var entries=RecentPool.Read().Where(x=>Uri.TryCreate(x.Url,UriKind.Absolute,out var u)&&u.AbsolutePath.StartsWith("/tournaments/")).ToList();
            if(entries.Count==0) { DarkForm.ShowMessage(this,UiText.Pick("Здесь появятся открытые пулы.","Opened pools will appear here.")); return; }
            int i=Choice.Pick(this,recent.Text,entries.Select(x=>x.ToString()).ToArray());
            if(i>=0) OpenSource(entries[i].Url);
        };
        var sourceField = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 10, 3), Height = 38, MinimumSize = new Size(0, 38) };
        sourceField.Controls.Add(link);
        sourceField.Controls.Add(title);
        source.Controls.Add(sourceField,0,0); open.Margin = new Padding(0,0,10,0); source.Controls.Add(open,1,0); page.Controls.Add(source,0,1);
        source.Resize += (_, _) => {
            bool stack = source.Width < open.Width + recent.Width + files.Width + LogicalToDeviceUnits(188);
            if (stack == (source.GetRow(open) == 1)) return;
            source.SuspendLayout();
            source.SetColumnSpan(sourceField, 1);
            foreach (var button in new[] { open, recent, files }) source.SetRow(button, stack ? 1 : 0);
            if (stack) source.SetColumnSpan(sourceField, 4);
            source.ResumeLayout(true);
        };
        title.Text = L.T("Твой следующий маппул"); title.Font = new Font("Segoe UI Semibold",Design.Heading);
        title.UseMnemonic = detailTitle.UseMnemonic = status.UseMnemonic = false;
        title.AutoSize = false; title.AutoEllipsis = true; title.Dock = DockStyle.Fill;
        title.TextAlign = ContentAlignment.MiddleLeft;
        title.Visible = false;
        toolbar = Row(); toolbar.Margin = new Padding(0,0,0,5);
        stages.DropDownStyle = ComboBoxStyle.DropDownList; stages.Width = 230; stages.FlatStyle = FlatStyle.Flat;
        stages.BackColor = Surface; stages.ForeColor = Ink; stages.AccessibleName = L.T("Стадия турнира");
        stages.DrawMode = DrawMode.OwnerDrawFixed;
        stages.DrawItem += delegate(object sender,DrawItemEventArgs e) {
            using(var brush = new SolidBrush(stages.BackColor)) e.Graphics.FillRectangle(brush,e.Bounds);
            if(e.Index >= 0) TextRenderer.DrawText(e.Graphics,stages.Items[e.Index].ToString(),Font,
                new Rectangle(e.Bounds.X+6,e.Bounds.Y,e.Bounds.Width-6,e.Bounds.Height),stages.ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        };
        stages.Margin = new Padding(0,5,16,0); stages.Visible=false; toolbar.Controls.Add(stages); toolbar.Controls.Add(stagePicker);
        stagePicker.Click+=delegate {
            int i=Choice.Pick(this,L.T("Стадия турнира"),stages.Items.Cast<object>().Select(x=>x.ToString()).ToArray(),stages.SelectedIndex);
            if(i>=0) stages.SelectedIndex=i;
        };
        toolbar.Controls.Add(add); toolbar.Controls.Add(slot);
        toolbar.Controls.Add(stageActions);
        stageActions.Click += (_, _) => {
            if (stages.SelectedItem is not Stage stage || busy) return;
            var chosen = ListedMaps(true);
            var items = new List<(string Label, Action Run)>();
            if (compactToolbar)
            {
                if (list.RowCount > 0) items.Add((shareStage.Text, CopyMaps));
                items.Add((sync.Text, SyncPool));
            }
            if (chosen.Count > 0 && chosen.Count < list.RowCount)
                items.Add((UiText.Pick("Выделенные карты", "Selected maps") + $" · {chosen.Count}  →  .osz", () => _ = Transfer(false, selection:chosen)));
            if (list.RowCount > 0 && list.RowCount < stage.Maps.Count)
                items.Add((UiText.Pick("Карты по фильтру", "Filtered maps") + $" · {list.RowCount}  →  .osz", () => _ = Transfer(false, selection:ListedMaps(false))));
            items.Add((UiText.Pick("Скачать всю стадию .osz", "Download stage .osz"), () => _ = Transfer(false, selection:stage.Maps)));
            if (pool.Stages.Count > 1)
            {
                items.Add((UiText.Pick("Скачать весь турнир .osz", "Download tournament .osz"), () => _ = Transfer(false, wholePool:true)));
                items.Add((UiText.Pick("Установить весь турнир в одну коллекцию", "Install all stages to one collection"), () => {
                    string name = DeskUI.Ask(this, L.T("Название коллекции"), pool.Name);
                    if (name != null) _ = Transfer(true, selectedCollectionName:name, wholePool:true);
                }));
                items.Add((UiText.Pick("Проверить весь турнир", "Check entire tournament"), () => _ = CheckStage(true)));
            }
            items.Add((UiText.Pick("Установить недостающие карты турнира", "Install missing tournament maps"), () => _ = Transfer(true, wholePool:true, missingOnly:true)));
            items.Add((UiText.Pick("Восстановить коллекцию", "Repair collection"), () => _ = Batch(true)));
            int op = Choice.Pick(this, stage.Name, items.Select(x => x.Label).ToArray());
            if (op >= 0) DeskUI.Guard(this, items[op].Run);
        };
        slot.Click += async delegate { await Batch(false); };
        count.AutoSize = true; count.ForeColor = Muted; count.Margin = new Padding(4,9,8,0); page.Controls.Add(toolbar,0,3);
        notice.AutoSize = true; notice.LinkColor = Warn; notice.ActiveLinkColor = Ink; notice.VisitedLinkColor = Warn;
        notice.Margin = new Padding(0,0,0,12); notice.Visible = false;
        notice.LinkClicked += delegate { if(pool != null) ShowMissing(pool.Stages); };
        checkStage = DeskUI.Button("", () => _ = CheckStage());
        shareStage = DeskUI.Button("", CopyMaps);
        void SyncPool() => _ = Run(async () => {
            await SmartSync.Preview(this, pool);
            await CheckLocalMaps();
        });
        sync = DeskUI.Button("Smart Sync", SyncPool);
        toolbar.Controls.Add(sync);
        filters = DeskUI.Row(mapSearch, slotFamily, count, checkStage, shareStage, notice); page.Controls.Add(filters,0,4);
        DeskUI.OnSearch(mapSearch, () => (stages.SelectedItem as Stage)?.Maps.Count ?? 0, RefreshMapRows);
        slotFamily.SelectedIndexChanged += (s,e) => { if (!changingStage) RefreshMapRows(); };
        SetupGrid();
        MapActions.Attach(list, i => list.Rows[i].Tag as Chart, Match, () => stages.SelectedItem?.ToString() ?? "",
            (map, name) => Transfer(true, selectedCollectionName: name, selection: new List<Chart> { map }), () => busy);
        DeskUI.EmptyState(list, DeskIcon.Tournament, () => pool == null
            ? (UiText.Pick("Открой турнир", "Open a tournament"), UiText.Pick("Вставь ссылку osu!Collector или перетащи сюда JSON / CSV", "Paste an osu!Collector URL or drop a JSON / CSV file here"))
            : (UiText.Pick("Нет подходящих карт", "No matching maps"), UiText.Pick("Измени запрос или выбери другую группу слотов", "Change the search or choose a different slot group")));
        list.MinimumSize = new Size(0, 126); list.ScrollBars=ScrollBars.Both; page.Controls.Add(list,0,5);
        detail = ThemeManager.Mark(new TableLayoutPanel { Dock = DockStyle.Top, Height = 82, ColumnCount = 2, RowCount = 2,
            Padding = new Padding(12,4,8,4), Margin = new Padding(0,6,0,4) }, Tone.Surface);
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); detail.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        detail.RowStyles.Add(new RowStyle(SizeType.Percent,52)); detail.RowStyles.Add(new RowStyle(SizeType.Percent,48));
        detailTitle.Font = new Font("Segoe UI Semibold",12); detailTitle.Dock = detailMeta.Dock = DockStyle.Fill;
        detailTitle.TextAlign = detailMeta.TextAlign = ContentAlignment.MiddleLeft; detailTitle.AutoEllipsis = detailMeta.AutoEllipsis = true;
        ThemeManager.Mark(detailMeta, Tone.Muted); detail.Controls.Add(detailTitle,0,0); detail.Controls.Add(detailMeta,0,1);
        more = DeskUI.Button(UiText.Pick("Параметры карты", "Map details"), OpenDetails); more.Margin = new Padding(0); more.Anchor = AnchorStyles.Right; detail.Controls.Add(more,1,0);
        detailLink.AutoSize = true; detailLink.Anchor = AnchorStyles.Right; detail.Controls.Add(detailLink,1,1);
        detailLink.LinkClicked += delegate { if(detailLink.Tag != null) OpenUrl((string)detailLink.Tag); };
        page.Controls.Add(detail,0,6);
        bar.Visible = false; bar.Dock = DockStyle.Fill; bar.Height = 5; bar.Margin = new Padding(0,0,0,10); page.Controls.Add(bar,0,8);
        status.TextChanged += (_, _) => status.Visible = status.Text.Length > 0;
        status.Visible = false;
        status.Dock = DockStyle.Fill; status.AutoSize = true; status.ForeColor = Muted; status.Margin = Padding.Empty; page.Controls.Add(status,0,9);
        viewport.Resize += (_, _) => {
            bool compact = viewport.Width < LogicalToDeviceUnits(830);
            compactToolbar = viewport.Width < LogicalToDeviceUnits(734);
            sync.Visible = pool != null && !compactToolbar;
            shareStage.Visible = !compactToolbar;
            list.Columns[1].MinimumWidth = compactToolbar ? 106 : 140;
            list.Columns[2].MinimumWidth = compactToolbar ? 104 : 119;
            list.Columns[3].MinimumWidth = compactToolbar ? 110 : 126;
            mapSearch.Width = LogicalToDeviceUnits(compact ? 170 : 250);
            stagePicker.MaximumSize = new Size(compact ? LogicalToDeviceUnits(148) : Math.Max(LogicalToDeviceUnits(200),viewport.Width/4), 0);
        };
        open.Click += async delegate {
            if (pool != null && !editingSource) { EditSource(true); return; }
            await Run(async delegate {
            if(!TopLevel && (!Uri.TryCreate(link.Text.Trim(),UriKind.Absolute,out var u)||!u.AbsolutePath.StartsWith("/tournaments/")))
                throw new IOException(UiText.Pick("Вставь ссылку на турнир osu!Collector.","Paste an osu!Collector tournament URL."));
            using var request = new CancellationTokenSource();
            transferCancel = request;
            cancelButton.Text = UiText.Pick("Отмена", "Cancel");
            cancelButton.Visible = toolbar.Visible = true;
            status.Text = L.T("Получаю карты с osu!Collector…");
            try
            {
                var loaded = await Pool.Load(link.Text, request.Token);
                request.Token.ThrowIfCancellationRequested();
                PresentPool(loaded);
                try { RecentPool.Record(loaded); } catch(Exception ex) { CrashLog.Write(ex); }
            }
            finally { transferCancel = null; cancelButton.Visible = false; }
        }); };
        var stageTip = new ToolTip();
        stagePicker.Disposed += (_, _) => stageTip.Dispose();
        stagePicker.TextChanged += (_, _) => stageTip.SetToolTip(stagePicker, stagePicker.Text);
        stages.SelectedIndexChanged += delegate { stagePicker.Text=stages.SelectedItem?.ToString()??L.T("Стадия турнира"); ShowStage(); };
        add.Click += async (_, _) => {
            if (stages.SelectedItem is not Stage stage || list.RowCount == 0) return;
            using var picker = new StageInstall(stage, ListedMaps(false), ListedMaps(true), collectionName);
            if (picker.ShowDialog(TopLevelControl) != DialogResult.OK) return;
            if (picker.Collection.Length > 0) collectionName = picker.Collection;
            await Transfer(true, picker.Collection, picker.Maps == stage.Maps ? null : picker.Maps);
        };
        link.KeyDown += (_, e) => {
            if (e.KeyCode == Keys.Escape && pool != null && !busy) { e.SuppressKeyPress = true; EditSource(false); }
        };
        link.KeyDown += delegate(object sender,KeyEventArgs e) { if(e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; open.PerformClick(); } };
        FormClosing += delegate(object sender,FormClosingEventArgs e) { if(busy) { e.Cancel = true; status.Text = L.T("Дождись завершения операции."); } };
        Disposed += delegate { ratingCancel?.Cancel(); indexing?.Cancel(); mark.Image?.Dispose(); };
        languageButton.Size = new Size(100,36); languageButton.FlatStyle = FlatStyle.Flat;
        languageButton.FlatAppearance.BorderSize = 0; languageButton.BackColor = Color.FromArgb(20,24,34);
        languageButton.ForeColor = Pink; languageButton.Margin = new Padding(0,0,8,0); languageButton.Cursor = Cursors.Hand;
        languageButton.Click += delegate { L.English = !L.English; ApplyLanguage(); if(!L.Save()) status.Text = L.T("Не удалось сохранить язык. Выбор действует до закрытия программы."); };
        CaptionActions.Controls.Add(languageButton); CaptionActions.Controls.SetChildIndex(languageButton,0);
        toolsButton.Text="☰"; toolsButton.Size=new Size(46,36); toolsButton.FlatStyle=FlatStyle.Flat;
        toolsButton.FlatAppearance.BorderSize=0; toolsButton.BackColor=Color.FromArgb(20,24,34); toolsButton.ForeColor=Pink; toolsButton.Margin=Padding.Empty;
        CaptionActions.Controls.Add(toolsButton); CaptionActions.Controls.SetChildIndex(toolsButton,0);
        toolsButton.Click+=delegate { OpenTools(); };
        pauseButton.Visible=cancelButton.Visible=false; toolbar.Controls.Add(pauseButton); toolbar.Controls.Add(cancelButton);
        pauseButton.Click+=delegate {
            if(transferControl==null) return;
            if (Jobs.Control == transferControl) Jobs.Pause();
            else if (transferControl.Paused) transferControl.Resume(); else transferControl.Pause();
            RefreshPause();
        };
        cancelButton.Click+=delegate { transferCancel?.Cancel(); transferControl?.Resume(); };
        AllowDrop=true;
        DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        DragDrop+=async(s,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1)await OpenFilePool(paths[0]);};
        link.AllowDrop=true;link.DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.Text))e.Effect=DragDropEffects.Copy;};
        link.DragDrop+=(s,e)=>link.Text=e.Data.GetData(DataFormats.Text) as string??"";
        // WinForms can give a percentage row zero height when its auto-sized siblings wrap.
        // Give the table room for three rows and let the containing viewport scroll on small screens.
        bool resizePending = false;
        void FitPage() {
            if (resizePending || !page.IsHandleCreated || page.IsDisposed) return;
            resizePending = true;
            page.BeginInvoke(new Action(() => {
                resizePending = false;
                if (page.IsDisposed || !page.Visible) return;
                var rows = page.GetRowHeights();
                if (rows.Length < 10) return;
                int tableHeight = list.ColumnHeadersHeight + 3 * list.RowTemplate.Height + 2;
                int minimum = page.Padding.Vertical + rows.Sum() - rows[5] + tableHeight;
                int height = Math.Max(viewport.ClientSize.Height, minimum);
                if (page.Height != height) page.Height = height;
            }));
        }
        page.Layout += (s,e) => FitPage(); viewport.Resize += (s,e) => FitPage(); page.VisibleChanged += (s,e) => FitPage();
        VisibleChanged += (_, _) => { if (Visible && stale && !busy) _ = CheckLocalMaps(); };
        ApplyLanguage(); Toggle();
    }
    internal void ApplyLanguage() {
        SuspendLayout();
        more.Text = UiText.Pick("Параметры карты", "Map details");
        stageActions.Text = UiText.Pick("Ещё…", "More…");
        checkStage.Text = UiText.Pick("Проверить", "Check stage");
        shareStage.Text = UiText.Pick("Копировать ссылки", "Copy links");
        files.Text = UiText.Pick("Файл…","File…");
        languageButton.Text = L.English ? "English" : "Русский";
        recent.Text=UiText.Pick("Недавние","Recent pools"); slot.Text=UiText.Pick("Стадии и слоты","Stages and slots"); stagePicker.Text=stages.SelectedItem?.ToString()??L.T("Стадия турнира");
        mapSearch.PlaceholderText = mapSearch.AccessibleName = UiText.Pick("Слот, трек, маппер или ID", "Slot, track, mapper or ID");
        slotFamily.AccessibleName = UiText.Pick("Группа слотов", "Slot group");
        if (slotFamily.Items.Count == 0) slotFamily.Items.Add("");
        slotFamily.Items[0] = UiText.Pick("Все слоты", "All slots");
        if (slotFamily.SelectedIndex < 0) slotFamily.SelectedIndex = 0;
        languageButton.AccessibleName = L.English ? "Switch to Russian" : "Переключить на английский";
        RefreshChromeLanguage();
        RefreshPause();
        add.Text = UiText.Pick("Установить…", "Install…");
        UpdateSource();
        subtitle.Text=L.T("НЕОФИЦИАЛЬНЫЙ · OSU!STABLE");
        link.AccessibleName=L.T("Ссылка на osu!Collector"); stages.AccessibleName=L.T("Стадия турнира");
        string[] headers={"Слот","Исполнитель / трек","Сложность","★ с модами"};
        for(int i=0;i<headers.Length;i++) list.Columns[i].HeaderText=L.T(headers[i]);
        if(pool==null) title.Text=L.T("Твой следующий маппул");
        else { title.Text = pool.Name; UpdateNotice(); }
        var stage=stages.SelectedItem as Stage;
        if(stage!=null) UpdateMapCount(stage);
        foreach(DataGridViewRow row in list.Rows) {
            var map=row.Tag as Chart; if(map==null) continue;
            row.Cells[3].Value=map.StarText; row.Cells[3].ToolTipText=map.RatingDetails;
            if(!map.Available) { row.Cells[1].Value=L.Translate(map.Song); row.Cells[2].Value=L.T("Карта не найдена"); }
        }
        list.Columns[4].HeaderText = UiText.Pick("В Songs", "In Songs");
        stages.Invalidate(); RefreshPresence(); ShowDetails();
        if (!busy) status.Text = "";
        ResumeLayout(true); ThemeManager.Apply(this,AppSettings.Current.Theme=="Light");
    }
    async void OpenTools() {
        if(busy) return;
        var items=new[]{UiText.Pick("Настройки","Settings"),UiText.Pick("История установок","Installation history"),UiText.Pick("Открыть логи","Open logs"),UiText.Pick("Скопировать диагностику","Copy diagnostics"),UiText.Pick("Проверить обновления","Check for updates"),UiText.Pick("Журнал сбоев","Crash logs")};
        try {
            switch(Choice.Pick(this,UiText.Pick("Меню","Menu"),items)) {
                case 0: using(var dialog=new SettingsDialog()) dialog.ShowDialog(this); ThemeManager.Apply(this,AppSettings.Current.Theme=="Light"); break;
                case 1: using(var dialog=new HistoryDialog()) dialog.ShowDialog(this); break;
                case 2: SupportTools.OpenLogs(); break;
                case 3: if(!DeskUI.Confirm(this,SupportTools.Diagnostics()+"\n\n"+UiText.Pick("Скопировать?","Copy?"))) break; Clipboard.SetText(SupportTools.Diagnostics()); status.Text=UiText.Pick("Диагностика скопирована","Diagnostics copied"); break;
                case 4: await Updates.Check(this); break;
                case 5: Directory.CreateDirectory(CrashLog.Folder); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(CrashLog.Folder){UseShellExecute=true}); break;
            }
        } catch(Exception ex) { DarkForm.ShowMessage(this,DeskUI.Problem(ex)); }
    }
    void SetupGrid() {
        list.Dock = DockStyle.Fill; list.Margin = Padding.Empty; list.BackgroundColor = Surface; list.BorderStyle = BorderStyle.None;
        list.ReadOnly = true; list.AllowUserToAddRows = false; list.AllowUserToDeleteRows = false; list.AllowUserToResizeRows = false;
        list.RowHeadersVisible = false; list.MultiSelect = true; list.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        list.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill; list.EnableHeadersVisualStyles = false;
        list.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; list.GridColor = Line;
        list.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None; list.ColumnHeadersHeight = 42; list.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        list.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(31,37,50), ForeColor = Muted,
            Font = new Font("Segoe UI Semibold",9), Padding = new Padding(8,0,0,0), SelectionBackColor = Surface };
        list.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Surface, ForeColor = Ink, SelectionBackColor = Color.FromArgb(53,48,78),
            SelectionForeColor = Ink, Padding = new Padding(8,0,4,0), Font = new Font("Segoe UI Variable Text",10) };
        list.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(28,33,45); list.RowTemplate.Height = Design.RowHeight;
        string[] names = {L.T("Слот"),L.T("Исполнитель / трек"),L.T("Сложность"),L.T("★ с модами"), "Songs"}; int[] weights = {9,36,21,18,16};
        for(int i=0;i<names.Length;i++) list.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = names[i], FillWeight = weights[i],
            MinimumWidth = i == 1 ? 140 : i == 3 ? 126 : i == 4 ? 150 : i == 2 ? 119 : 72, SortMode = DataGridViewColumnSortMode.NotSortable });
        list.Columns[3].DefaultCellStyle.ForeColor = Pink;
        list.CellFormatting += (s, e) => {
            if (e.RowIndex < 0 || list.Rows[e.RowIndex].Tag is not Chart map) return;
            var p = Palette.Current;
            if (!map.Available) e.CellStyle.ForeColor = p.Warning;
            else if (e.ColumnIndex == 0) e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = p.SlotInk(map.Slot);
            else if (e.ColumnIndex == 4) DeskUI.SetPresenceColor(e.CellStyle, Match(map).State);
        };
        list.CurrentCellChanged += delegate { ShowDetails(); };
        list.CellPainting += DrawSlot;
    }
    void DrawSlot(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 0 || SystemInformation.HighContrast ||
            e.FormattedValue is not string slot || string.IsNullOrWhiteSpace(slot)) return;
        int height = Math.Min(e.CellBounds.Height - 6, LogicalToDeviceUnits(24));
        int width = Math.Max(LogicalToDeviceUnits(48), TextRenderer.MeasureText(slot, e.CellStyle.Font).Width + LogicalToDeviceUnits(12));
        if (width > e.CellBounds.Width - LogicalToDeviceUnits(12) || height < e.CellStyle.Font.Height) return;
        e.PaintBackground(e.ClipBounds, true);
        var tint = e.CellStyle.ForeColor;
        var bounds = new Rectangle(e.CellBounds.Left + LogicalToDeviceUnits(8), e.CellBounds.Top + (e.CellBounds.Height - height) / 2, width, height);
        using var shape = new System.Drawing.Drawing2D.GraphicsPath();
        shape.AddRoundedRectangle(bounds, new Size(5, 5));
        using var fill = new SolidBrush(Design.Blend(Palette.Current.Surface, tint, .13));
        var state = e.Graphics.Save();
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.FillPath(fill, shape);
        e.Graphics.Restore(state);
        TextRenderer.DrawText(e.Graphics, slot, e.CellStyle.Font, bounds, tint, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        e.Paint(e.ClipBounds, DataGridViewPaintParts.Border | DataGridViewPaintParts.Focus);
        e.Handled = true;
    }
    void ClearDetails() {
        if (detail != null) detail.Visible = false;
    }
    void OpenDetails() {
        if (list.CurrentRow?.Tag is not Chart map) return;
        DarkForm.ShowMessage(this, detailTitle.Text + "\n" + string.Join(" · ", new[]{ map.Creator, map.Mode, map.Status }.Where(x => !string.IsNullOrWhiteSpace(x))) +
            "\n\n" + detailMeta.Text + "\n\n" + map.RatingDetails + "\n\n" + (map.Checksum ?? "") + "\n" + map.Url);
    }
    internal static string MapStats(Chart map)
    {
        if (!map.Available) return L.T("osu!Collector пока не определил эту карту. Остальные карты будут установлены.");
        var stats = new List<string>();
        foreach (var (name, value) in new[] { ("CS", map.CS), ("AR", map.AR), ("OD", map.OD), ("HP", map.HP), ("BPM", map.BPM) })
            if (value.HasValue) stats.Add(name + " " + Chart.Display(value));
        if (map.Length is >= 0 and <= int.MaxValue)
        {
            stats.Add(Chart.Duration(map.Length));
        }
        if (stats.Count > 0) return string.Join("   ·   ", stats);
        return !string.IsNullOrWhiteSpace(map.Creator) ? UiText.Pick("Маппер · ", "Mapper · ") + map.Creator :
            UiText.Pick("Источник не указал параметры карты", "No map stats provided");
    }
    void ShowDetails() {
        var map = list.CurrentRow == null ? null : list.CurrentRow.Tag as Chart;
        if(map == null) { ClearDetails(); return; }
        detail.Visible = true;
        detailTitle.Text = string.Join(" · ", new[] { map.Slot, map.Available ? map.Song : L.Translate(map.Song), map.Difficulty }.Where(x => !string.IsNullOrWhiteSpace(x)));
        detailMeta.Text = MapStats(map) + (map.Available && string.IsNullOrEmpty(map.Checksum) ?
            UiText.Pick("   ·   Без MD5, проверка по ID", "   ·   No MD5, ID only") : "");
        detailLink.Tag = map.Id > 0 ? map.Url : null;
        detailLink.Text = map.Id > 0 ? UiText.Pick("Открыть на osu!", "Open on osu!") : "";
        ThemeManager.Mark(detailTitle,map.Available?Tone.Canvas:Tone.Warning);ThemeManager.Apply(detailTitle.Parent);
    }
    static string Family(Chart map) => (map.Slot ?? "").Trim().TrimEnd("0123456789".ToCharArray()).ToUpperInvariant();
    void UpdateMapCount(Stage stage) {
        count.Text = visibleRows.Count == stage.Maps.Count ? UiText.Pick("Карт: ", "Maps: ") + stage.Maps.Count :
            UiText.Pick("Видно ", "Showing ") + visibleRows.Count + " / " + stage.Maps.Count;
    }
    void RefreshMapRows() {
        if (changingStage || list.Columns.Count == 0) return;
        var stage = stages.SelectedItem as Stage;
        var selectedMap = list.CurrentRow?.Tag as Chart;
        var selection = list.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag as Chart).ToHashSet();
        visibleRows.Clear(); list.Rows.Clear();
        if (stage == null) { count.Text = ""; ClearDetails(); return; }
        var terms = Chart.SearchTerms(mapSearch.Text);
        string group = slotFamily.SelectedIndex > 0 ? (string)slotFamily.SelectedItem : null;
        var rows = new List<DataGridViewRow>();
        foreach(var map in stage.Maps) {
            if (group != null && Family(map) != group) continue;
            if (!map.Matches(terms)) continue;
            var row = new DataGridViewRow { Tag = map, Height = list.RowTemplate.Height };
            row.CreateCells(list, map.Slot, map.Available ? map.Song : L.Translate(map.Song), map.Available ? map.Difficulty : L.T("Карта не найдена"), map.StarText, Match(map).Caption);
            rows.Add(row);
            visibleRows[map] = row;
            row.Cells[1].ToolTipText = map.Song + " [" + map.Difficulty + "] · " + map.Creator;
            row.Cells[3].ToolTipText = map.RatingDetails;
            if(!map.Available) row.Cells[1].ToolTipText = map.Url;
        }
        if (rows.Count > 0) list.Rows.AddRange(rows.ToArray());
        list.CurrentCell = selectedMap != null && visibleRows.TryGetValue(selectedMap, out var current) ? current.Cells[0] : null;
        list.ClearSelection();
        foreach (var selected in selection) if (selected != null && visibleRows.TryGetValue(selected, out var row)) row.Selected = true;
        ShowDetails(); UpdateMapCount(stage); Toggle();
    }
    async void ShowStage() {
        if (changingStage) return;
        ratingCancel?.Cancel();
        var stage = stages.SelectedItem as Stage;
        string group = slotFamily.SelectedItem as string;
        changingStage = true;
        slotFamily.Items.Clear(); slotFamily.Items.Add(UiText.Pick("Все слоты", "All slots"));
        if (stage != null) slotFamily.Items.AddRange(stage.Maps.Select(Family).Where(x => x.Length > 0).Distinct().ToArray());
        slotFamily.SelectedIndex = Math.Max(0, slotFamily.Items.IndexOf(group ?? ""));
        changingStage = false; RefreshMapRows();
        if(stage == null) return;
        collectionName = pool.Tournament ? AppSettings.Current.NamePattern.Replace("{pool}",pool.Name).Replace("{stage}",stage.Name) : pool.Name;
        var request = new CancellationTokenSource(); ratingCancel = request;
        try {
            await Ratings.Update(stage,request.Token,delegate(Chart map) {
                if(IsDisposed || request.IsCancellationRequested || stages.SelectedItem != stage) return;
                if(visibleRows.TryGetValue(map, out var row)) {
                    row.Cells[3].Value = map.StarText;
                    row.Cells[3].ToolTipText = map.RatingDetails;
                }
                if(list.CurrentRow != null && list.CurrentRow.Tag == map) ShowDetails();
            });
        } catch(OperationCanceledException) { }
        catch(Exception e) { if(!IsDisposed && !request.IsCancellationRequested) status.Text = L.T("Расчёт звёзд: ") + DeskUI.Problem(e); }
        finally { if(ratingCancel == request) ratingCancel = null; request.Dispose(); }

    }
    void UpdateNotice() {
        int missing = pool.Stages.Sum(s=>s.Maps.Count(m=>!m.Available));
        notice.Text = L.T("Не удалось определить карты: ") + missing + L.T("  ·  Показать слоты и ссылки"); notice.Visible = missing > 0;
    }
    void ShowMissing(IEnumerable<Stage> selected) {
        using(var dialog = new DarkForm { Text = L.T("Неопределённые карты"), Size = new Size(760,440), MinimumSize = new Size(600,300),
            StartPosition = FormStartPosition.CenterParent, BackColor = Bg, ForeColor = Ink, Font = Font, Icon = Icon }) {
            var text = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = true, BorderStyle = BorderStyle.None,
                BackColor = Surface, ForeColor = Ink, Font = Font };
            text.Text = L.T("osu!Collector пока не определил следующие карты.\nПроверь ссылки или повтори загрузку пула позже.\n\n") +
                String.Join("\n\n",selected.SelectMany(s=>s.Maps.Where(m=>!m.Available).Select(m=>s.Name + " / " +
                    (String.IsNullOrEmpty(m.Slot) ? L.T("Без слота") : m.Slot) + L.T(" — карта не найдена\n") + m.Url)));
            text.LinkClicked += delegate(object sender,LinkClickedEventArgs e) { OpenUrl(e.LinkText); };
            dialog.Body.Padding = new Padding(20); dialog.Body.Controls.Add(text); ThemeManager.Apply(dialog); dialog.ShowDialog(this);
        }
    }
    void OpenUrl(string url) {
        if(!Privacy.AllowedLink(url))return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch(Exception e) { status.Text = L.T("Не удалось открыть браузер: ") + DeskUI.Problem(e); }
    }
    internal List<Chart> ListedMaps(bool selectedOnly) => list.Rows.Cast<DataGridViewRow>()
        .Where(row => !selectedOnly || row.Selected).Select(row => row.Tag).OfType<Chart>().ToList();

    void CopyMaps()
    {
        var maps = ListedMaps(true);
        if (maps.Count == 0) maps = ListedMaps(false);
        else if (maps.Count != list.RowCount)
        {
            int choice = Choice.Pick(this, shareStage.Text, new[] {
                UiText.Pick("Выделенные карты", "Selected maps") + " · " + maps.Count,
                UiText.Pick("Все видимые карты", "All visible maps") + " · " + list.RowCount });
            if (choice < 0) return;
            if (choice == 1) maps = ListedMaps(false);
        }
        if (maps.Count == 0) return;
        Clipboard.SetText(StageTools.Share(maps));
        status.Text = UiText.Pick("Скопировано строк: ", "Copied rows: ") + maps.Count;
    }

    Task Batch(bool repair) => Run(async () =>
    {
        if (pool == null) return;
        string root = DeskUI.StableRoot(this);
        if (root == null) return;
        Stable.Closed();
        using var scan = new CancellationTokenSource();
        transferCancel = scan; cancelButton.Visible = true;
        transferControl = new DownloadControl();
        try
        {
            status.Text = UiText.Pick("Проверяю карты и коллекции…", "Checking maps and collections…");
            var doc = await Task.Run(() => CollectionStore.Load(root), scan.Token);
            var inv = await Task.Run(() => LocalInventory.Scan(Stable.Songs(root), scan.Token, _ => {}), scan.Token);
            using var picker = new PoolBatch(pool, doc, inv, repair);
            if (picker.ShowDialog(TopLevelControl) != DialogResult.OK) { status.Text = ""; return; }
            var reports = new List<string>();
            bar.Visible = pauseButton.Visible = true;
            pauseButton.Text = UiText.Pick("Пауза","Pause");
            foreach (var batch in picker.Groups)
            {
                scan.Token.ThrowIfCancellationRequested();
                var plan = new BatchPlan { Name = pool.Name, Source = pool.Source, Root = root, Destination = AppPaths.Cache,
                    Stage = string.Join(", ",batch.Maps.Select(m=>m.Round).Distinct()), Collection = batch.Name,
                    Maps = batch.Maps, RequireNew = batch.Create };
                var progress = new Progress<TransferProgress>(p => {
                    if (IsDisposed || transferCancel != scan) return;
                    bar.Maximum = Math.Max(1,p.Total); bar.Value = p.Done;
                    status.Text = batch.Name + " · " + p.Summary;
                });
                var receipt = await Jobs.Run(plan, inv, transferControl, scan.Token, progress);
                inv = null;
                reports.Add(receipt.Outcome + " · " + receipt.Summary);
                if (picker.Groups.Count == 1) InstallResult.ShowFor(this, plan, receipt);
                if (receipt.State == "Cancelled") break;
            }
            await CheckLocalMaps();
            status.Text = string.Join("   ", reports);
            if (picker.Groups.Count > 1) DarkForm.ShowMessage(this, string.Join("\n", reports) + "\n\n" +
                UiText.Pick("Отчёты и копии .osz доступны в «Загрузки → Подробности».","For reports and .osz copies, open Downloads → Details."));
        }
        finally
        {
            bar.Visible = pauseButton.Visible = cancelButton.Visible = false;
            transferControl.Resume(); transferControl = null; transferCancel = null;
        }
    });

    Task CheckStage(bool whole = false) => Run(async () =>
    {
        if (stages.SelectedItem is not Stage stage) return;
        if (whole) stage = new Stage { Name = pool.Name, Maps = pool.Stages.SelectMany(s=>s.Maps.Select(m=>m.InRound(s.Name))).ToList() };
        var root = DeskUI.StableRoot(this);
        if (root == null) return;
        using var scan = new CancellationTokenSource();
        transferCancel = scan;
        cancelButton.Text = UiText.Pick("Отмена", "Cancel"); cancelButton.Visible = true;
        status.Text = UiText.Pick("Проверяю всю стадию в Songs…", "Checking the entire stage in Songs…");
        int errors = 0;
        try
        {
            var inventory = await Task.Run(() => LocalInventory.Scan(Stable.Songs(root), scan.Token, _ => errors++), scan.Token);
            scan.Token.ThrowIfCancellationRequested();
            status.Text = UiText.Pick("Проверка завершена · ", "Check complete · ") + stage;
            indexing?.Cancel(); library = inventory; RefreshPresence();
            using var report = new StageCheck(stage, inventory, errors, await Task.Run(() => StableIndex.Read(root, scan.Token)));
            report.ShowDialog(TopLevelControl);
        }
        finally { transferCancel = null; cancelButton.Visible = false; }
    });

    internal void RefreshPause()
    {
        if (transferControl != null)
            pauseButton.Text = transferControl.Paused ? UiText.Pick("Продолжить", "Resume") : UiText.Pick("Пауза", "Pause");
    }
    void Toggle() {
        toolbar.Visible = pool != null || transferCancel != null;
        foreach (var action in new[] { stagePicker, add, slot, stageActions }) action.Visible = pool != null;
        sync.Visible = pool != null && !compactToolbar;
        filters.Visible = list.ColumnHeadersVisible = pool != null;
        files.Enabled = !busy;
        shareStage.Enabled = !busy && list.RowCount > 0;
        sync.Enabled = stageActions.Enabled = checkStage.Enabled = slotFamily.Enabled = mapSearch.Enabled = !busy && pool != null;
        recent.Enabled = open.Enabled = link.Enabled = languageButton.Enabled = !busy;
        slot.Enabled = stagePicker.Enabled = stages.Enabled = !busy && pool != null;
        add.Enabled = !busy && list.RowCount > 0;
    }
    async Task Run(Func<Task> action) {
        if(busy) return; busy = true; Toggle();
        try { await action(); }
        catch(OperationCanceledException) { status.Text=UiText.Pick("Операция отменена.","Operation cancelled."); }
        catch(Exception e) {
            if(pool == null) title.Text = L.T("Твой следующий маппул");
            string problem = DeskUI.Problem(e);
            status.Text = L.T("Операция прервана. ") + problem.Split('\n')[0];
            NoticeSound.Play(true); DarkForm.ShowMessage(this,problem);
        } finally { busy = false; Toggle(); if (stale && Visible) _ = CheckLocalMaps(); }
    }
    async Task Transfer(bool install,string selectedCollectionName=null,List<Chart> selection=null,bool wholePool=false,bool missingOnly=false) {
        await Run(async delegate {
            if (stages.SelectedItem is not Stage stage) return;
            var settings=AppSettings.Current.Copy();
            string name = selectedCollectionName?.Trim() ?? "";
            bool merge = install && !missingOnly && name.Length > 0;
            if (wholePool) stage = new Stage { Name = UiText.Pick("Все стадии", "All stages"), Maps = pool.Stages.SelectMany(s => s.Maps.Select(m=>m.InRound(s.Name))).ToList() };
            var maps = selection ?? stage.Maps;
            string root="",destination="";
            if(install) {
                Stable.Closed();
                var found=OsuLocator.Find(settings.OsuFolder);
                if(OsuLocator.Valid(settings.OsuFolder)) root=settings.OsuFolder;
                else if(found.Count==1) root=found[0];
                else using(var picker=new FolderBrowserDialog{Description=L.T("Выбери папку osu!stable с файлом osu!.exe"),SelectedPath=found.FirstOrDefault()??""}) {
                    if(picker.ShowDialog(this)!=DialogResult.OK) return; root=picker.SelectedPath;
                }
                Stable.Songs(root); settings.OsuFolder=root; settings.Apply(); destination=AppPaths.Cache;
            } else using(var picker=new FolderBrowserDialog{Description=L.T("Куда скачать все карты?")}) {
                if(picker.ShowDialog(this)!=DialogResult.OK) return; destination=picker.SelectedPath;
            }
            transferCancel=new CancellationTokenSource(); transferControl=new DownloadControl();
            cancelButton.Text=UiText.Pick("Отмена","Cancel"); pauseButton.Text=UiText.Pick("Пауза","Pause");
            cancelButton.Visible=true;
            try {
                var token=transferCancel.Token; LocalInventory inventory=new LocalInventory();
                if(install) {
                    status.Text=UiText.Pick("Проверяю установленные карты…","Scanning installed maps…");
                    inventory=await Task.Run(()=>LocalInventory.Scan(Stable.Songs(root),token,_=>{}),token);
                    if (missingOnly)
                    {
                        maps = maps.Where(m => !inventory.Match(m).Installed).ToList();
                        if (maps.Count == 0) { status.Text = UiText.Pick("Все файлы уже в Songs. Для проверки импорта выбери «Проверить весь турнир».", "All files in Songs. Use Check entire tournament to verify import."); return; }
                        if (!DeskUI.Confirm(this, UiText.Pick("Добавить в Songs без изменения коллекций? Карт", "Install into Songs without changing collections? Maps") + " · " + maps.Count)) return;
                    }
                    var different=maps.Where(m=>m.Available&&inventory.Different(m)).ToList();
                    if(different.Count>0) {
                        string message=UiText.Pick("Установлены другие версии карт: ","Different map versions installed: ")+different.Count+"\n"+
                            string.Join("\n",different.Take(12).Select(m=>m.Slot+" · "+m.Song))+"\n\n"+
                            UiText.Pick("Попробовать скачать версии с MD5 из турнира? Старые файлы останутся. Недоступные точные версии будут пропущены.","Try downloading the tournament MD5 versions? Existing files will be preserved. Unavailable exact versions will be skipped.");
                        if(!DeskUI.Confirm(this,message)) return;
                    }
                }
                bar.Value=0; bar.Visible=pauseButton.Visible=true;
                long last=0; int lastDone=-1;
                var progress=new Progress<TransferProgress>(p=> {
                    if(IsDisposed || transferCancel?.Token != token) return;
                    long now=Environment.TickCount64; if(now-last<120&&p.Done==lastDone) return; last=now; lastDone=p.Done;
                    bar.Maximum=Math.Max(1,p.Total); bar.Value=p.Done;
                    status.Text=p.Summary;
                });
                var plan=new BatchPlan{Name=pool.Name,Stage=stage.Name,Source=pool.Source,Root=root,Destination=destination,Collection=merge?name:"",Maps=maps};
                if (merge && selection == null && (wholePool || pool.Stages.Count(s => s.Name == stage.Name) == 1 && !string.IsNullOrWhiteSpace(stage.Name)))
                    plan.Snapshot = PoolSnapshot.Capture(pool, wholePool ? "" : stage.Name);
                var receipt=await Jobs.Run(plan,inventory,transferControl,token,progress);
                if (install) await CheckLocalMaps();
                status.Text = receipt.Outcome + " · " + receipt.Summary;
                NoticeSound.Play(!receipt.Applied);
                InstallResult.ShowFor(this, plan, receipt);

            } finally {
                bar.Visible=pauseButton.Visible=cancelButton.Visible=false; transferControl?.Resume(); transferCancel.Dispose(); transferCancel=null; transferControl=null;
            }
        });
    }
    internal async Task OpenFilePool(string file){
        await Run(async()=>{
            var loaded=await Task.Run(()=>PoolFiles.Read(file));
            ShowFile(loaded, file);
        });
    }
    internal void ShowFile(Pool loaded, string file)
    {
        PresentPool(loaded);
        link.Clear();
        status.Text = Path.GetFileName(file);
    }
    void UpdateSource()
    {
        bool showUrl = pool == null || editingSource;
        title.Visible = !showUrl;
        link.Visible = showUrl;
        open.FlatAppearance.BorderSize = showUrl ? 0 : 1;
        open.Text = showUrl ? L.T("Открыть пул") : UiText.Pick("По ссылке…", "Open URL…");
        ThemeManager.Mark(open, showUrl ? Tone.Accent : Tone.Surface);
        ThemeManager.Apply(open);
    }
    void EditSource(bool edit)
    {
        editingSource = edit;
        UpdateSource();
        if (edit) { link.Focus(); link.SelectAll(); }
    }
    internal void PresentPool(Pool loaded) {
        if (loaded == null || !loaded.Stages.Any(stage => stage.Maps.Count > 0))
            throw new InvalidDataException(L.T("В пуле пока нет карт."));
        ratingCancel?.Cancel(); changingStage = true;
        stages.Items.Clear(); mapSearch.Clear(); slotFamily.Items.Clear();
        pool = loaded; title.Text = loaded.Name; EditSource(false); bar.Value = 0;
        foreach (var stage in loaded.Stages) stages.Items.Add(stage);
        changingStage = false; stages.SelectedIndex = pool.Stages.FindIndex(s => s.Maps.Count > 0); UpdateNotice(); Toggle();
        status.Text = "";
        _ = CheckLocalMaps();
    }
    internal Pool OpenPool=>pool;
    internal void OpenSource(string url) { if (!busy) { EditSource(true); link.Text = url; open.PerformClick(); } }
    internal void FocusSearch() { var input = pool == null || editingSource ? link : mapSearch; input.Focus(); input.SelectAll(); }
    internal bool Working=>busy;
    internal void Embed() {
        TopLevel=false; FormBorderStyle=FormBorderStyle.None; MinimumSize=Size.Empty; Padding=Padding.Empty;
        brand.Visible = false;
        foreach(Control c in Controls) if(c!=Body) c.Visible=false;
    }
    [STAThread] static void Main() {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException+=(s,e)=> DarkForm.ShowMessage(null,DeskUI.Problem(e.Exception));
        AppDomain.CurrentDomain.UnhandledException+=(s,e)=>CrashLog.Write(e.ExceptionObject as Exception??new Exception(e.ExceptionObject?.ToString()));
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        bool first;
        using(var mutex = new Mutex(true,@"Local\PoolDeskOsuStable",out first)) {
            if(!first) { DarkForm.ShowMessage(null,L.T("PoolDesk уже открыт.")); return; }
            Application.Run(new Startup());
        }
    }
}

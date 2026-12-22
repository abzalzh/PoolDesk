using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal sealed class CollectionPage : UserControl
{
    readonly TextBox link = Input("https://osucollector.com/collections/…", 375);
    readonly TextBox search = Input(T("Трек, маппер, сложность, ID", "Track, mapper, difficulty, ID"), 264);
    readonly NumericUpDown min = new() { Maximum = 100, DecimalPlaces = 1, Width = 74, Increment = 0.5m, AccessibleName = "Min SR" };
    readonly NumericUpDown max = new() { Maximum = 100, DecimalPlaces = 1, Width = 74, Increment = 0.5m, Value = 100, AccessibleName = "Max SR" };
    readonly ComboBox sort = Combo("★ ↑", "★ ↓", "BPM ↑", "BPM ↓", T("Длительность ↑", "Length ↑"), T("Длительность ↓", "Length ↓"));
    readonly ComboBox presence = Combo(T("Все карты", "All maps"), T("Установлены", "Installed"), T("Отсутствуют", "Missing"), T("Другая версия", "Other version"), T("Только .osz", "Archive only"), T("Только ID", "ID only"));
    readonly ComboBox status = Combo(T("Все статусы", "All statuses"));
    readonly ComboBox target = new DarkComboBox() { Width = 240, DropDownStyle = ComboBoxStyle.DropDown, AccessibleName = T("Коллекция назначения", "Target collection") };
    readonly Label summary = DeskUI.Text(""), counter = DeskUI.Text("");
    readonly DataGridView grid = Grid("✓", T("Исполнитель / трек", "Artist / track"), T("Сложность", "Difficulty"), T("Маппер", "Mapper"), "★", "BPM", T("Длина", "Length"), T("Библиотека", "Library"));
    readonly HashSet<(int Set, int Id, string Hash)> selected = new();
    LocalInventory library;
    MapMatch Match(Chart m) => library?.Match(m) ?? LocalInventory.Resolve(m, null);
    readonly Button install, save, load, refresh;
    readonly ToolTip description = new();
    readonly CancellationTokenSource lifetime = new();
    Pool pool;
    List<Chart> visibleMaps = new();
    bool loading, showSelected;
    readonly Action updateControls;
    internal bool Working => loading;

    internal CollectionPage()
    {
        Dock = DockStyle.Fill;
        var page = Page(); Controls.Add(page); page.AutoScroll = true; grid.MinimumSize = new Size(0, 120);
        link.AccessibleName = T("Ссылка на коллекцию osu!Collector", "osu!Collector collection link");
        load = Button(T("Открыть", "Load"), () => _ = GuardAsync(this, () => LoadMaps()), true);
        var fileButton = Button(T("Файл…", "File…"), () => _ = GuardAsync(this, async () =>
        {
            int i = pool == null ? 0 : Choice.Pick(FindForm(), T("Файл коллекции", "Collection file"), new[] { T("Открыть JSON / CSV", "Open JSON / CSV"), T("Экспорт JSON", "Export JSON") });
            if (i == 0) { string path = PickFile(this, PoolFiles.Filter, false); if (path != null) await LoadMaps(path); }
            if (i == 1 && pool != null) { string path = PickFile(this, "PoolDesk (*.json)|*.json", true, "collection.json"); if (path != null) await Task.Run(() => PoolFiles.Save(pool, path)); }
        }));
        AllowDrop = true; DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1) _ = GuardAsync(this, () => LoadMaps(files[0])); };
        var source = new TableLayoutPanel { ColumnCount = 3, Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        link.Dock = DockStyle.Fill;
        source.Controls.Add(link, 0, 0); source.Controls.Add(load, 1, 0); source.Controls.Add(fileButton, 2, 0);
        Add(page, source);
        summary.AutoSize = false; summary.Height = summary.Font.Height + 6; summary.AutoEllipsis = true; summary.Dock = DockStyle.Top;
        Add(page, summary);
        summary.Font = new Font("Segoe UI Semibold", 12);
        summary.Height = summary.Font.Height + 6;
        var advanced = Row(DeskUI.Text("SR"), min, DeskUI.Text("–"), max, sort, status);
        advanced.Visible = false;
        var filters = Button(T("Ещё фильтры", "More filters"), () => advanced.Visible = !advanced.Visible);
        refresh = Button(T("Обновить Songs", "Refresh Songs"), () => _ = GuardAsync(this, async () =>
        {
            var root = StableRoot(this);
            if (root != null) await RefreshLibrary(root);
        }));
        var reset = Button(T("Сбросить", "Reset"), ResetFilters);
        foreach (var action in new[] { filters,reset,refresh })
        {
            action.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            action.Padding = new Padding(4,1,4,1);
        }
        description.SetToolTip(refresh, T("Обновить Songs", "Refresh Songs"));
        description.SetToolTip(reset, T("Сбросить фильтры", "Reset filters"));
        var filterRow = Row(search, presence, filters, reset, refresh);
        Add(page, filterRow);
        Add(page, advanced);
        var selectAll = Button(T("Выбрать видимые", "Select visible"), () => Mark(true));
        var clear = Button(T("Снять с видимых", "Clear visible"), () => Mark(false));
        var selectedOnly = new CheckBox { Text = T("Только выбранные", "Selected only"), AutoSize = true, Margin = new Padding(0, 10, 10, 0) };
        var selectionRow = Row(selectAll, clear, selectedOnly, counter);
        Add(page, selectionRow);
        EmptyState(grid, DeskIcon.Collection, () => pool == null
            ? (T("Открой коллекцию", "Open a collection"), T("Вставь ссылку или перетащи сюда JSON / CSV", "Paste a link or drop a JSON / CSV file here"))
            : (T("Нет подходящих карт", "No matching maps"), T("Измени запрос или сбрось фильтры", "Try a different search or reset the filters")));
        grid.VirtualMode = true; grid.MultiSelect = false; grid.Columns[0].FillWeight = 30; grid.Columns[1].FillWeight = 210;
        grid.Columns[4].FillWeight = 45; grid.Columns[5].FillWeight = 50; grid.Columns[6].FillWeight = 65; grid.Columns[7].FillWeight = 140;
        grid.Columns[7].MinimumWidth = 145; grid.Columns[1].MinimumWidth = 122;
        grid.Columns[4].MinimumWidth = 65;
        grid.Columns[5].MinimumWidth = 72;
        grid.Columns[6].MinimumWidth = 76;
        grid.Columns[2].MinimumWidth = 115;
        grid.Columns[3].MinimumWidth = 100;
        grid.Columns[0].MinimumWidth = 42; grid.Columns[0].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter; grid.Columns[0].DefaultCellStyle.ForeColor = Palette.Current.Accent;
        grid.CellValueNeeded += (s, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= visibleMaps.Count) return;
            var m = visibleMaps[e.RowIndex]; e.Value = e.ColumnIndex switch
            {
                0 => selected.Contains(m.Key) ? "☑" : "☐",
                1 => m.Song,
                2 => m.Difficulty,
                3 => m.Creator,
                4 => Chart.Display(m.Stars),
                5 => Chart.Display(m.BPM),
                6 => Chart.Duration(m.Length),
                _ => Presence(m)
            };
        };
        grid.CellMouseClick += (_, e) => { if (e.Button == MouseButtons.Left && e.ColumnIndex == 0) ToggleMap(e.RowIndex); };
        grid.KeyDown += (_, e) => {
            if (e.KeyCode == Keys.Space && grid.CurrentCell != null) ToggleMap(grid.CurrentCell.RowIndex);
            else if (e.KeyData == (Keys.Control | Keys.A)) Mark(true);
            else return;
            e.SuppressKeyPress = true;
        };
        grid.CellToolTipTextNeeded += (s, e) => { if (e.RowIndex >= 0 && e.RowIndex < visibleMaps.Count) { var m = visibleMaps[e.RowIndex]; e.ToolTipText = $"{m.Song} [{m.Difficulty}] · {m.Creator}\n{Presence(m)} · {m.Status} · AR {Chart.Display(m.AR)} · OD {Chart.Display(m.OD)} · CS {Chart.Display(m.CS)} · HP {Chart.Display(m.HP)}\n{m.Url}"; } };
        grid.CellFormatting += (_, e) => {
            if (e.RowIndex < 0 || e.RowIndex >= visibleMaps.Count) return;
            var map = visibleMaps[e.RowIndex];
            if (e.ColumnIndex == 7) SetPresenceColor(e.CellStyle, Match(map).State);
            if (e.ColumnIndex == 0 && !map.Available) e.Value = "—";
        };
        MapActions.Attach(grid, i => visibleMaps[i], Match, () => pool.Name, AddToCollection, () => loading);
        Add(page, grid, true);
        install = Button(T("Установить выбранные", "Install selected"), () => _ = GuardAsync(this, () => Transfer(true)), true);
        save = Button(T("Сохранить .osz", "Save .osz"), () => _ = GuardAsync(this, () => Transfer(false)));
        install.AutoSizeMode = save.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var destinationRow = Row(DeskUI.Text(T("В коллекцию", "Target")), target, install, save);
        Add(page, destinationRow);
        summary.Text = T("Открой ссылку osu!Collector или выбери файл JSON / CSV.", "Open an osu!Collector link or select a JSON / CSV file.");
        OnSearch(search, () => pool?.Stages[0].Maps.Count ?? 0, Filter); sort.SelectedIndexChanged += (s, e) => Filter(); min.ValueChanged += (s, e) => Filter(); max.ValueChanged += (s, e) => Filter();
        presence.SelectedIndexChanged += (s, e) => Filter(); status.SelectedIndexChanged += (s, e) => { if (!loading) Filter(); };
        link.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { load.PerformClick(); e.SuppressKeyPress = true; } };
        link.AllowDrop = true; link.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.Text)) e.Effect = DragDropEffects.Copy; };
        link.DragDrop += (s, e) => link.Text = e.Data.GetData(DataFormats.Text) as string ?? "";
        FitGridPage(page, grid);
        selectedOnly.CheckedChanged += (_, _) => { showSelected = selectedOnly.Checked; Filter(); };
        reset.Click += (_, _) => selectedOnly.Checked = false;
        updateControls = () =>
        {
            if (pool == null || !showSelected && selectedOnly.Checked) selectedOnly.Checked = false;
            filterRow.Visible = selectionRow.Visible = destinationRow.Visible = grid.ColumnHeadersVisible = pool != null;
            summary.Visible = loading || pool != null;
            filterRow.Enabled = selectionRow.Enabled = advanced.Enabled = target.Enabled = link.Enabled = fileButton.Enabled = !loading;
            selectAll.Enabled = visibleMaps.Count != 0 && !showSelected;
            clear.Enabled = selected.Count > 0 && visibleMaps.Count > 0;
            selectedOnly.Visible = selected.Count > 0 || showSelected;
        };
        Resize += (_, _) => {
            // ClientSize changes as the scrollbar appears. Using it here could switch
            // the filter row between one and two lines indefinitely at 760 px.
            bool compact = Width - SystemInformation.VerticalScrollBarWidth < LogicalToDeviceUnits(750);
            filters.Text = compact ? T("Фильтры","Filters") : T("Ещё фильтры","More filters");
            reset.Text = compact ? T("Сброс","Reset") : T("Сбросить","Reset");
            refresh.Text = compact ? T("Обновить","Refresh") : T("Обновить Songs","Refresh Songs");
            search.Width = LogicalToDeviceUnits(compact ? 142 : 245);
            target.Width = LogicalToDeviceUnits(compact ? 150 : 225);
            install.Text = compact ? T("Установить", "Install") : T("Установить выбранные", "Install selected");
            save.Text = compact ? T("В .osz", "Save .osz") : T("Сохранить .osz", "Save .osz");
            grid.Columns[3].Visible = !compact;
            grid.Columns[5].Visible = grid.Columns[6].Visible = Width >= LogicalToDeviceUnits(825);
        };
        VisibleChanged += (_, _) => { if (Visible && stale) MarkStale(); };
        Disposed += ReleaseResources;
        UpdateCount();
    }
    void ReleaseResources(object sender, EventArgs e)
    {
        Disposed -= ReleaseResources;
        lifetime.Cancel(); lifetime.Dispose(); description.Dispose();
    }
    string Presence(Chart m) => Match(m).Caption;
    bool stale;
    internal void MarkStale()
    {
        if (pool == null) return;
        stale = true;
        if (loading || !Visible) return;
        stale = false;
        _ = GuardAsync(this, () => RefreshLibrary(null));
    }
    internal void ResetLibrary()
    {
        library = null; target.Items.Clear(); indexFailed = false; Filter(); MarkStale();
    }
    internal void ApplyLanguage()
    {
        foreach (var combo in new[] { sort, presence, status })
        {
            int count = combo == status ? Math.Min(1, combo.Items.Count) : combo.Items.Count;
            for (int i = 0; i < count; i++) combo.Items[i] = Caption((string)combo.Items[i]);
        }
        if (pool != null && !loading) ShowSummary();
        if (!loading) updateControls();
        Filter();
    }
    bool indexFailed;
    void ShowSummary()
    {
        string author = string.IsNullOrWhiteSpace(pool.Author) ? "" : "  ·  " + pool.Author;
        string warning = indexFailed ? T(" · Библиотека не проверена", " · Library unchecked") : "";
        summary.Text = pool.Name + author + "  ·  " + T("Сложностей: ", "Difficulties: ") + pool.Stages[0].Maps.Count + warning;
        description.SetToolTip(summary, summary.Text + "\n" + pool.Description);
    }
    internal void OpenSource(string url) { if (!loading) { link.Text = url; load.PerformClick(); } }
    internal void FocusSearch() { var field = pool == null ? link : search; field.Focus(); field.SelectAll(); }
    void ResetFilters()
    {
        showSelected = false;
        search.Clear(); sort.SelectedIndex = 0; min.Value = 0; max.Value = max.Maximum; presence.SelectedIndex = 0; status.SelectedIndex = 0;
    }
    internal async Task LoadMaps(string file = null, Pool parsed = null)
    {
        if (loading) return;
        if (file == null && (!Uri.TryCreate(link.Text.Trim(), UriKind.Absolute, out var uri) || !uri.AbsolutePath.StartsWith("/collections/"))) throw new InvalidOperationException(T("Вставь ссылку на коллекцию osu!Collector.", "Paste an osu!Collector collection URL."));
        loading = true; summary.Visible = true; load.Enabled = false; UpdateCount();
        summary.Text = T("Получаю список карт…", "Fetching difficulties…");
        try
        {
            var token = lifetime.Token;
            var result = parsed ?? (file == null ? await Pool.Load(link.Text, token) : await Task.Run(() => PoolFiles.Read(file, false), token));
            string root = await Task.Run(() => OsuLocator.ConfiguredOrUnique(AppSettings.Current.OsuFolder), token);
            bool failed = false;
            if (root != null)
            {
                try { await Index(root, result, token); }
                catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.IO.InvalidDataException)
                {
                    library = null; target.Items.Clear(); CrashLog.Write(ex);
                    failed = true;
                }
            }
            else { library = null; target.Items.Clear(); }
            token.ThrowIfCancellationRequested(); pool = result; selected.Clear(); ResetFilters();
            if (file == null) { try { RecentPool.Record(result); } catch (Exception ex) { CrashLog.Write(ex); } }
            else link.Clear();
            target.Text = result.Name; status.Items.Clear(); status.Items.Add(T("Все статусы", "All statuses"));
            status.Items.AddRange(result.Stages[0].Maps.Select(m => m.Status).Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x).ToArray()); status.SelectedIndex = 0;
            indexFailed = failed;
            ShowSummary();
        }
        catch { summary.Text = pool == null ? T("Не удалось открыть источник.", "Could not open source.") :
            T("Новый источник не открылся. В таблице осталась коллекция «", "Could not open the new source. Still showing “") + pool.Name + T("».", "”."); throw; }
        finally { FinishOperation(); }
    }
    async Task<LocalInventory> Index(string root, Pool result, CancellationToken token)
    {
        stale = false;
        string previous = summary.Text;
        summary.Text = T("Проверяю локальные карты…", "Checking local maps…");
        try
        {
            var data = await Task.Run(() => (LocalInventory.Scan(Stable.Songs(root), token, _ => { }), CollectionStore.Load(root)), token);
            token.ThrowIfCancellationRequested();
            library = data.Item1;
            string name = target.Text;
            target.Items.Clear(); target.Items.AddRange(data.Item2.Entries.Select(e => e.Name).ToArray()); target.Text = name; return data.Item1;
        }
        finally { if (!IsDisposed) summary.Text = previous; }
    }
    void FinishOperation()
    {
        loading = false;
        if (IsDisposed) return;
        load.Enabled = true;
        Filter();
        if (stale && Visible) MarkStale();
    }
    internal async Task RefreshLibrary(string root)
    {
        if (loading || pool == null) return;
        loading = true; load.Enabled = false; UpdateCount();
        try
        {
            var token = lifetime.Token;
            if (root == null)
            {
                string saved = AppSettings.Current.OsuFolder;
                root = await Task.Run(() => OsuLocator.ConfiguredOrUnique(saved), token);
                token.ThrowIfCancellationRequested();
                if (saved != AppSettings.Current.OsuFolder) { stale = true; return; }
            }
            if (root != null) await Index(root, pool, token);
            else { library = null; target.Items.Clear(); }
            indexFailed = false;
            ShowSummary();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.IO.InvalidDataException)
        {
            library = null;
            target.Items.Clear();
            indexFailed = true;
            ShowSummary();
            throw;
        }
        finally { FinishOperation(); }
    }
    List<Chart> sortedSource, sorted;
    int sortOrder;
    List<Chart> countedMaps;
    LocalInventory countedLibrary;
    (int installed, int missing, int conflicts, int archives) cachedCounts;
    void Filter()
    {
        if (loading) return;
        var maps = pool?.Stages.FirstOrDefault()?.Maps;
        if (maps == null) { UpdateCount(); return; }
        if (sortedSource != maps || sort.SelectedIndex != sortOrder)
        {
            sortedSource = maps;
            sortOrder = sort.SelectedIndex;
            Func<Chart, double?> key = (sortOrder / 2) switch { 1 => m => m.BPM, 2 => m => m.Length, _ => m => m.Stars };
            sorted = (sortOrder % 2 == 0 ? maps.OrderBy(m => !key(m).HasValue).ThenBy(key) : maps.OrderByDescending(key)).ToList();
        }
        var query = showSelected ? sorted.Where(m => selected.Contains(m.Key)) : sorted.AsEnumerable();
        string term = search.Text.Trim();
        if (term.Length > 0)
        {
            var terms = Chart.SearchTerms(term);
            query = query.Where(m => m.Matches(terms));
        }
        double low = (double)min.Value, high = (double)max.Value;
        if (low > 0 || high < 100) query = query.Where(m => m.Stars >= low && m.Stars <= high);
        if (status.SelectedIndex > 0 && status.SelectedItem is string selectedStatus)
            query = query.Where(m => m.Status == selectedStatus);
        int filter = presence.SelectedIndex;
        if (filter > 0) query = query.Where(m => filter switch {
            1 => Match(m).Installed, 2 => Match(m).State == MapState.Missing,
            3 => Match(m).State == MapState.DifferentVersion, 4 => Match(m).State == MapState.ArchiveOnly,
            5 => Match(m).State == MapState.InstalledById, _ => true
        });
        visibleMaps = query == sorted ? sorted : query.ToList();
        SetRows(grid, visibleMaps.Count);
        int installed = 0, missing = 0, conflicts = 0, archives = 0;
        if (visibleMaps == sorted && maps == countedMaps && library == countedLibrary)
            (installed, missing, conflicts, archives) = cachedCounts;
        else if (library != null)
        {
            foreach (var m in visibleMaps)
            {
                switch (Match(m).State)
                {
                    case MapState.InstalledExact: case MapState.InstalledById: installed++; break;
                    case MapState.Missing: missing++; break;
                    case MapState.DifferentVersion: conflicts++; break;
                    case MapState.ArchiveOnly: archives++; break;
                }
            }
            if (visibleMaps == sorted)
            {
                countedMaps = maps; countedLibrary = library;
                cachedCounts = (installed, missing, conflicts, archives);
            }
        }
        totals = library == null ? T("Нет индекса Songs", "Songs unchecked") :
            T("Установлено ", "Installed ") + installed + T(" · нет ", " · missing ") + missing +
            T(" · другая версия ", " · conflicts ") + conflicts + " · .osz " + archives;
        UpdateCount();
    }
    void Mark(bool value)
    {
        if (loading) return;
        foreach (var map in visibleMaps.Where(m => m.Available))
        {
            if (value) selected.Add(map.Key);
            else selected.Remove(map.Key);
        }
        SelectionChanged();
    }
    void ToggleMap(int index)
    {
        if (loading || index < 0 || index >= visibleMaps.Count) return;
        var map = visibleMaps[index];
        if (!map.Available) return;
        if (!selected.Remove(map.Key)) selected.Add(map.Key);
        SelectionChanged();
    }
    void SelectionChanged()
    {
        if (showSelected)
        {
            if (selected.Count == 0) showSelected = false;
            Filter();
        }
        else
        {
            grid.Invalidate();
            UpdateCount();
        }
    }
    string totals = "";
    void UpdateCount()
    {
        updateControls?.Invoke();
        refresh.Enabled = !loading && pool != null;
        counter.Text = T("Выбрано ", "Selected ") + selected.Count + T(" · видно ", " · visible ") + visibleMaps.Count +
            (pool == null ? "" : "  |  " + totals);
        install.Enabled = save.Enabled = !loading && selected.Count > 0;
    }
    string Estimate(IEnumerable<Chart> maps)
    {
        var sizes = maps.GroupBy(m => m.Set).Select(g => g.Select(m => m.DownloadBytes).FirstOrDefault(size => size.HasValue)).ToArray();
        return sizes.All(s => s.HasValue) ? $"≈ {sizes.Sum() / 1048576d:0.0} MiB" : T("размер неизвестен", "size unknown");
    }
    async Task AddToCollection(Chart map, string name)
    {
        string root = StableRoot(this);
        if (root == null || loading) return;
        loading = true; load.Enabled = false; UpdateCount();
        try
        {
            var plan = new BatchPlan { Name = pool.Name, Stage = pool.Stages[0].Name, Source = pool.Source,
                Root = root, Destination = AppPaths.Cache, Collection = name, Maps = new() { map } };
            var receipt = await Jobs.Run(plan);
            await Index(root, pool, lifetime.Token);
            summary.Text = receipt.Outcome + " · " + plan.Message;
            InstallResult.ShowFor(this, plan, receipt);
        }
        finally { FinishOperation(); }
    }

    async Task Transfer(bool toGame)
    {
        if (pool == null || loading) return;
        var maps = pool.Stages[0].Maps.Where(m => selected.Contains(m.Key) && m.Available).DistinctBy(m => m.Key).ToList();
        if (maps.Count == 0) return;
        string name = target.Text.Trim(), root = "", destination;
        if (toGame && name.Length == 0) throw new InvalidOperationException(T("Введи или выбери название коллекции.", "Enter or select the target collection name."));
        loading = true; load.Enabled = false; UpdateCount();
        try
        {
            LocalInventory inventory = null;
            if (toGame)
            {
                root = StableRoot(this); if (root == null) return;
                Stable.Closed(); inventory = await Index(root, pool, lifetime.Token); destination = AppPaths.Cache;
            }
            else { using var dir = new FolderBrowserDialog(); if (dir.ShowDialog() != DialogResult.OK) return; destination = dir.SelectedPath; }
            int installed = maps.Count(m => Match(m).Installed), different = maps.Count(m => Match(m).State == MapState.DifferentVersion);
            string preview = pool.Name + "\n" + T("Выбрано сложностей: ", "Selected difficulties: ") + maps.Count + T(" · Наборов: ", " · Sets: ") + maps.Select(m => m.Set).Distinct().Count() +
                (toGame ? "\n" + T("Установлено / отсутствует / другая версия: ", "Installed / missing / other version: ") + installed + " / " + maps.Count(m => Match(m).State == MapState.Missing) + " / " + different + "\n" + T("В коллекцию: ", "Target: ") + name : "") + "\n" + destination;
            preview += "\n" + T("Загрузка: ", "Download: ") + Estimate(maps.Where(m => !toGame || !Match(m).Installed && Match(m).State != MapState.ArchiveOnly));
            preview += "\n" + T("Только архив: ", "Archive only: ") + maps.Count(m => Match(m).State == MapState.ArchiveOnly)
                + " · " + T("Без MD5 источника, проверка по ID: ", "No source MD5, ID check only: ") + maps.Count(m => string.IsNullOrEmpty(m.Checksum));
            if (!Confirm(this, preview)) return;
            var plan = new BatchPlan { Name = pool.Name, Stage = pool.Stages[0].Name, Source = pool.Source, Root = root, Destination = destination, Collection = toGame ? name : "", Maps = maps };
            var receipt = await Jobs.Run(plan, inventory);
            summary.Text = receipt.Outcome + " · " + plan.Message + " · " + T("Ошибок: ", "Errors: ") + receipt.Failed;
            InstallResult.ShowFor(this, plan, receipt);
            if (toGame) await Index(root, pool, lifetime.Token);
        }
        finally { FinishOperation(); }
    }
}

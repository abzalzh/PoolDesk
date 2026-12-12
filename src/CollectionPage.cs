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
    readonly ComboBox presence = Combo(T("Все карты", "All maps"), T("Установлены", "Installed"), T("Отсутствуют", "Missing"), T("Другая версия", "Other version"));
    readonly ComboBox status = Combo(T("Все статусы", "All statuses"));
    readonly ComboBox target = new() { Width = 240, DropDownStyle = ComboBoxStyle.DropDown, AccessibleName = T("Коллекция назначения", "Target collection") };
    readonly Label summary = DeskUI.Text(""), counter = DeskUI.Text("");
    readonly DataGridView grid = Grid("✓", T("Исполнитель / трек", "Artist / track"), T("Сложность", "Difficulty"), T("Маппер", "Mapper"), "★", "BPM", T("Секунды", "Seconds"), T("Библиотека", "Library"));
    readonly HashSet<int> selected = new();
    readonly Dictionary<int, string> local = new();
    readonly Button install, save, load, refresh;
    readonly ToolTip description = new();
    readonly CancellationTokenSource lifetime = new();
    Pool pool;
    List<Chart> visibleMaps = new();
    bool loading;
    internal bool Working => loading;

    internal CollectionPage()
    {
        Dock = DockStyle.Fill;
        var page = Page(); Controls.Add(page); page.AutoScroll = true; grid.MinimumSize = new Size(0, 120);
        Add(page, DeskUI.Text(T("Скачать коллекцию", "Download collection"), 22));
        link.Text = Pool.ExampleCollection;
        load = Button(T("Открыть", "Load"), () => _ = GuardAsync(this, () => LoadMaps()), true);
        var fileButton = Button(T("Файл…", "File…"), () => _ = GuardAsync(this, async () =>
        {
            int i = Choice.Pick(FindForm(), T("Файл коллекции", "Collection file"), new[] { T("Открыть JSON / CSV", "Open JSON / CSV"), T("Экспорт JSON", "Export JSON") });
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
        Add(page, source); Add(page, summary);
        var advanced = Row(DeskUI.Text("SR"), min, DeskUI.Text("–"), max, sort, status);
        advanced.Visible = false;
        var filters = Button(T("Ещё фильтры", "More filters"), () => advanced.Visible = !advanced.Visible);
        refresh = Button(T("Обновить Songs", "Refresh Songs"), () => _ = GuardAsync(this, async () =>
        {
            var root = StableRoot(this);
            if (root != null) await RefreshLibrary(root);
        }));
        Add(page, Row(search, presence, filters, Button(T("Сбросить", "Reset"), ResetFilters), refresh));
        Add(page, advanced);
        Add(page, Row(Button(T("Выбрать видимые", "Select visible"), () => Mark(true)), Button(T("Снять с видимых", "Clear visible"), () => Mark(false)), counter));
        EmptyState(grid, DeskIcon.Collection, () => pool == null
            ? (T("Открой коллекцию", "Open a collection"), T("Вставь ссылку или перетащи сюда JSON / CSV", "Paste a link or drop a JSON / CSV file here"))
            : (T("Нет подходящих карт", "No matching maps"), T("Измени запрос или сбрось фильтры", "Try a different search or reset the filters")));
        grid.VirtualMode = true; grid.MultiSelect = false; grid.Columns[0].FillWeight = 30; grid.Columns[1].FillWeight = 210;
        grid.Columns[4].FillWeight = 45; grid.Columns[5].FillWeight = 50; grid.Columns[6].FillWeight = 60;
        grid.CellValueNeeded += (s, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= visibleMaps.Count) return;
            var m = visibleMaps[e.RowIndex]; e.Value = e.ColumnIndex switch
            {
                0 => selected.Contains(m.Id) ? "☑" : "☐",
                1 => m.Song,
                2 => m.Difficulty,
                3 => m.Creator,
                4 => Chart.Display(m.Stars),
                5 => Chart.Display(m.BPM),
                6 => Chart.Display(m.Length),
                _ => Presence(m)
            };
        };
        grid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 0) ToggleMap(e.RowIndex); };
        grid.KeyDown += (s, e) => { if (e.KeyCode == Keys.Space && grid.CurrentRow != null) { ToggleMap(grid.CurrentRow.Index); e.SuppressKeyPress = true; } };
        grid.CellToolTipTextNeeded += (s, e) => { if (e.RowIndex >= 0 && e.RowIndex < visibleMaps.Count) { var m = visibleMaps[e.RowIndex]; e.ToolTipText = $"{m.Status} · AR {Chart.Display(m.AR)} · OD {Chart.Display(m.OD)} · CS {Chart.Display(m.CS)} · HP {Chart.Display(m.HP)}\n{m.Url}"; } };
        Add(page, grid, true);
        install = Button(T("Установить выбранные", "Install selected"), () => _ = GuardAsync(this, () => Transfer(true)), true);
        save = Button(T("Только .osz", "Save .osz"), () => _ = GuardAsync(this, () => Transfer(false)));
        Add(page, Row(DeskUI.Text(T("В коллекцию", "Target")), target, install, save));
        summary.Text = T("Открой ссылку osu!Collector или выбери файл JSON / CSV.", "Open an osu!Collector link or select a JSON / CSV file.");
        search.TextChanged += (s, e) => Filter(); sort.SelectedIndexChanged += (s, e) => Filter(); min.ValueChanged += (s, e) => Filter(); max.ValueChanged += (s, e) => Filter();
        presence.SelectedIndexChanged += (s, e) => Filter(); status.SelectedIndexChanged += (s, e) => { if (!loading) Filter(); };
        link.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { load.PerformClick(); e.SuppressKeyPress = true; } };
        link.AllowDrop = true; link.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.Text)) e.Effect = DragDropEffects.Copy; };
        link.DragDrop += (s, e) => link.Text = e.Data.GetData(DataFormats.Text) as string ?? "";
        Disposed += ReleaseResources;
        UpdateCount();
    }
    void ReleaseResources(object sender, EventArgs e)
    {
        Disposed -= ReleaseResources;
        lifetime.Cancel(); lifetime.Dispose(); description.Dispose();
    }
    string Presence(Chart m) => !m.Available ? T("Недоступна", "Unavailable") : local.TryGetValue(m.Id, out var text) ? text : T("Не проверено", "Unchecked");
    internal void OpenSource(string url) { if (!loading) { link.Text = url; load.PerformClick(); } }
    internal void FocusSearch() { search.Focus(); search.SelectAll(); }
    void ResetFilters()
    {
        search.Clear(); sort.SelectedIndex = 0; min.Value = 0; max.Value = max.Maximum; presence.SelectedIndex = 0; status.SelectedIndex = 0;
    }
    internal async Task LoadMaps(string file = null)
    {
        if (loading) return;
        if (file == null && (!Uri.TryCreate(link.Text.Trim(), UriKind.Absolute, out var uri) || !uri.AbsolutePath.StartsWith("/collections/"))) throw new InvalidOperationException(T("Вставь ссылку на коллекцию osu!Collector.", "Paste an osu!Collector collection URL."));
        loading = true; summary.Visible = true; load.Enabled = false; UpdateCount();
        summary.Text = T("Получаю список карт…", "Fetching difficulties…");
        try
        {
            var token = lifetime.Token;
            var result = file == null ? await Pool.Load(link.Text, token) : await Task.Run(() => PoolFiles.Read(file, false), token);
            string root = await Task.Run(() => OsuLocator.Valid(AppSettings.Current.OsuFolder) ? AppSettings.Current.OsuFolder : OsuLocator.Find("").FirstOrDefault(), token);
            string libraryWarning = "";
            if (root != null)
            {
                try { await Index(root, result, token); }
                catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.IO.InvalidDataException)
                {
                    local.Clear(); target.Items.Clear(); CrashLog.Write(ex);
                    libraryWarning = T(" · Локальная библиотека не проверена", " · Local library could not be checked");
                }
            }
            else { local.Clear(); target.Items.Clear(); }
            token.ThrowIfCancellationRequested(); pool = result; selected.Clear(); ResetFilters();
            if (file == null) { try { RecentPool.Record(result); } catch (Exception ex) { CrashLog.Write(ex); } }
            else link.Clear();
            target.Text = result.Name; status.Items.Clear(); status.Items.Add(T("Все статусы", "All statuses"));
            status.Items.AddRange(result.Stages[0].Maps.Select(m => m.Status).Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x).ToArray()); status.SelectedIndex = 0;
            summary.Text = result.Name + (!string.IsNullOrEmpty(result.Author) ? "  ·  " + result.Author : "") + "  ·  " + T("Сложностей: ", "Difficulties: ") + result.Stages[0].Maps.Count + libraryWarning;
            description.SetToolTip(summary, result.Description ?? "");
        }
        catch { summary.Text = pool == null ? T("Не удалось открыть источник.", "Could not open source.") :
            T("Новый источник не открылся. В таблице осталась коллекция «", "Could not open the new source. Still showing “") + pool.Name + T("».", "”."); throw; }
        finally { FinishOperation(); }
    }
    async Task<LocalInventory> Index(string root, Pool result, CancellationToken token)
    {
        string previous = summary.Text;
        summary.Text = T("Проверяю локальные карты…", "Checking local maps…");
        try
        {
            var data = await Task.Run(() => (LocalInventory.Scan(Stable.Songs(root), token, _ => { }), CollectionStore.Load(root)), token);
            token.ThrowIfCancellationRequested();
            var byId = data.Item1.Maps.ToLookup(m => m.Id);
            local.Clear();
            foreach (var m in result.Stages[0].Maps)
            {
                var matches = byId[m.Id]; local[m.Id] = matches.Any(x => string.IsNullOrEmpty(m.Checksum) || string.Equals(x.Hash, m.Checksum, StringComparison.OrdinalIgnoreCase)) ?
                    T("Установлена", "Installed") : matches.Any() ? T("Другая версия", "Other version") : T("Отсутствует", "Missing");
            }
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
    }
    internal async Task RefreshLibrary(string root)
    {
        if (loading || pool == null) return;
        loading = true; load.Enabled = false; UpdateCount();
        try { await Index(root, pool, lifetime.Token); }
        finally { FinishOperation(); }
    }
    void Filter()
    {
        if (loading) return;
        var query = (pool?.Stages.FirstOrDefault()?.Maps ?? new List<Chart>()).AsEnumerable();
        string term = search.Text.Trim();
        if (term.Length > 0)
        {
            var terms = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            query = query.Where(m => m.Matches(terms));
        }
        if (min.Value > 0 || max.Value < 100) query = query.Where(m => m.Stars >= (double)min.Value && m.Stars <= (double)max.Value);
        if (status.SelectedIndex > 0) query = query.Where(m => m.Status == (string)status.SelectedItem);
        string filter = presence.SelectedIndex switch { 1 => T("Установлена", "Installed"), 2 => T("Отсутствует", "Missing"), 3 => T("Другая версия", "Other version"), _ => null };
        if (filter != null) query = query.Where(m => Presence(m) == filter);
        Func<Chart, double?> key = (sort.SelectedIndex / 2) switch { 1 => m => m.BPM, 2 => m => m.Length, _ => m => m.Stars };
        visibleMaps = (sort.SelectedIndex % 2 == 0 ? query.OrderBy(m => !key(m).HasValue).ThenBy(key) : query.OrderByDescending(key)).ToList();
        grid.RowCount = visibleMaps.Count; grid.Invalidate(); UpdateCount();
    }
    void Mark(bool value) { foreach (var m in visibleMaps.Where(x => x.Available)) { if (value) selected.Add(m.Id); else selected.Remove(m.Id); } grid.Invalidate(); UpdateCount(); }
    void ToggleMap(int i) { var m = visibleMaps[i]; if (m.Available && !selected.Remove(m.Id)) selected.Add(m.Id); grid.InvalidateRow(i); UpdateCount(); }
    void UpdateCount() { refresh.Enabled = !loading && pool != null; counter.Text = T("Выбрано ", "Selected ") + selected.Count + "  ·  " + T("видно ", "visible ") + visibleMaps.Count; install.Enabled = save.Enabled = !loading && selected.Count > 0; }
    async Task Transfer(bool toGame)
    {
        if (pool == null || loading) return;
        var maps = pool.Stages[0].Maps.Where(m => selected.Contains(m.Id) && m.Available).DistinctBy(m => m.Id).ToList();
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
            int installed = maps.Count(m => Presence(m) == T("Установлена", "Installed")), different = maps.Count(m => Presence(m) == T("Другая версия", "Other version"));
            string preview = pool.Name + "\n" + T("Выбрано сложностей: ", "Selected difficulties: ") + maps.Count + T(" · Наборов: ", " · Sets: ") + maps.Select(m => m.Set).Distinct().Count() +
                (toGame ? "\n" + T("Установлено / отсутствует / другая версия: ", "Installed / missing / other version: ") + installed + " / " + (maps.Count - installed - different) + " / " + different + "\n" + T("В коллекцию: ", "Target: ") + name : "") + "\n" + destination;
            if (!Confirm(this, preview)) return;
            var plan = new BatchPlan { Name = pool.Name, Stage = pool.Stages[0].Name, Source = pool.Source, Root = root, Destination = destination, Collection = toGame ? name : "", Maps = maps };
            var receipt = await Jobs.Run(plan, inventory);
            summary.Text = UiText.State(receipt.State) + " · " + plan.Message + " · " + T("Ошибок: ", "Errors: ") + receipt.Failed;
            if (receipt.Errors.Count > 0) DarkForm.ShowMessage(FindForm(), string.Join("\n", receipt.Errors.Take(8)));
            if (toGame) await Index(root, pool, lifetime.Token);
        }
        finally { FinishOperation(); }
    }
}

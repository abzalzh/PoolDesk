using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal sealed class ManagerPage : UserControl
{
    readonly ListBox groups = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly DataGridView maps = Grid(T("Файл карты", "Difficulty file"), "ID", T("В Songs", "In Songs"), "MD5");
    readonly Button rename, details;
    readonly TextBox find = Input(T("Найти коллекцию", "Find collection")), mapFind = Input(T("Найти карту / MD5", "Find map / MD5"));
    readonly Label note = DeskUI.Text("");
    readonly CheckBox missingOnly = new() { AutoSize = true, Text = T("Только без файла", "Missing files only"), Margin = new Padding(0, 8, 14, 4) };
    readonly CancellationTokenSource cancel = new();
    CollectionDocument snapshot = new();
    Dictionary<string, LocalMap> index = new(StringComparer.OrdinalIgnoreCase);
    List<string> filtered = new();
    string root;
    bool loading, stale;
    DateTime databaseTime;
    CollectionEntry displayed;
    internal bool Working => loading;
    CollectionEntry Current => groups.SelectedItem as CollectionEntry;
    internal ManagerPage()
    {
        Dock = DockStyle.Fill; var page = Page(); Controls.Add(page);
        groups.AccessibleName = T("Коллекции osu!stable", "osu!stable collections");
        Button Command(string ru, string en, Func<Task> action) => Button(T(ru, en), () => _ = GuardAsync(this, action));
        rename = Command("Переименовать", "Rename", () => Edit("rename"));
        details = Button(T("Сведения о карте", "Map details"), ShowMapDetails);
        rename.Enabled = details.Enabled = false;
        Add(page, Row(find, Command("Обновить", "Refresh", Reload), Button(T("Создать", "Create"), () => _ = GuardAsync(this, () => Edit("new")), true), rename, Command("Ещё…", "More…", More)));
        Add(page, Row(mapFind, missingOnly, details));
        var split = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72)); split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        StyleList(groups); groups.DisplayMember = ""; groups.Format += (s, e) => { if (e.ListItem is CollectionEntry g) e.Value = g.Name + "  (" + g.Hashes.Count + ")"; }; groups.FormattingEnabled = true;
        split.Controls.Add(groups, 0, 0); split.Controls.Add(maps, 1, 0); Add(page, split, true); Add(page, note);
        FitGridPage(page, split);
        maps.Columns[0].FillWeight = 180;
        maps.Columns[1].FillWeight = 54;
        maps.Columns[1].MinimumWidth = 82;
        maps.Columns[2].FillWeight = 80;
        maps.Columns[2].MinimumWidth = 110;
        maps.Columns[3].FillWeight = 115;
        maps.VirtualMode = true;
        maps.Resize += (_, _) => maps.Columns[3].Visible = maps.Width >= LogicalToDeviceUnits(810);
        EmptyState(maps, DeskIcon.Library, () => {
            if (root == null) return (T("Коллекции osu!stable", "osu!stable collections"), note.Text);
            if (Current == null) return find.TextLength > 0
                ? (T("Коллекции не найдены", "No matching collections"), T("Измени запрос слева", "Try another collection name"))
                : (T("Здесь пока нет коллекций", "No collections yet"), T("Создай коллекцию или импортируй файл .db", "Create a collection or import a .db file"));
            return (T("Нет карт", "No maps"), missingOnly.Checked || mapFind.TextLength > 0
                ? T("Проверь поиск и фильтр отсутствующих файлов", "Check your search and missing files filter")
                : T("Добавь карту через меню «Ещё»", "Add a difficulty using More"));
        });
        maps.CellFormatting += (_, e) => {
            if (e.RowIndex >= 0 && e.RowIndex < filtered.Count && e.ColumnIndex == 2)
                SetPresenceColor(e.CellStyle, index.ContainsKey(filtered[e.RowIndex]) ? MapState.InstalledExact : MapState.Missing);
        };
        maps.CellToolTipTextNeeded += (_, e) => {
            if (e.RowIndex >= 0 && e.RowIndex < filtered.Count) e.ToolTipText = "MD5  " + filtered[e.RowIndex];
        };
        maps.CellValueNeeded += (s, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= filtered.Count) return; string h = filtered[e.RowIndex]; index.TryGetValue(h, out var m);
            e.Value = e.ColumnIndex switch { 0 => m == null ? h : Path.GetFileNameWithoutExtension(m.Path), 1 => m?.Id.ToString() ?? "—", 2 => m == null ? T("Нет файла", "Missing") : T("На месте", "Found"), _ => h };
        };
        groups.SelectedIndexChanged += (s, e) => ShowMaps(); find.TextChanged += (s, e) => ShowGroups(); OnSearch(mapFind, () => Current?.Hashes.Count ?? 0, ShowMaps);
        missingOnly.CheckedChanged += (s, e) => ShowMaps();
        maps.CurrentCellChanged += (_, _) => details.Enabled = maps.CurrentCell != null;
        maps.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) ShowMapDetails(); };
        maps.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ShowMapDetails(); } };
        VisibleChanged += (_, _) => { if (Visible) ActivatePage(); };
        Disposed += (_, _) => {
            if (cancel.IsCancellationRequested) return;
            cancel.Cancel();
            cancel.Dispose();
        };
        note.Text = T("Нажми «Обновить», чтобы прочитать коллекции osu!stable.", "Refresh to read your osu!stable collections.");
    }
    internal void ResetLibrary()
    {
        root = null; groups.Items.Clear(); index.Clear(); snapshot = new(); ShowMaps();
        if (Visible) ActivatePage();
    }
    internal void ApplyLanguage() { ShowMaps(); groups.Invalidate(); }
    internal void MarkStale()
    {
        stale = true;
        if (Visible) ActivatePage();
    }
    internal void ActivatePage()
    {
        if (loading) return;
        if (root == null && !OsuLocator.Valid(AppSettings.Current.OsuFolder)) return;
        if (root == null || stale || databaseTime != File.GetLastWriteTimeUtc(Path.Combine(root, "collection.db")))
            _ = GuardAsync(this, Reload);
    }
    async Task Reload()
    {
        if (loading) return;
        string dir = StableRoot(this); if (dir == null) return;
        stale = false;
        loading = true; Enabled = false; note.Text = T("Читаю коллекции и индексирую Songs…", "Reading collections and indexing Songs…");
        try
        {
            var token = cancel.Token;
            var time = File.GetLastWriteTimeUtc(Path.Combine(dir, "collection.db"));
            var data = await Task.Run(() => (CollectionStore.Load(dir), LocalInventory.Scan(Stable.Songs(dir), token, _ => { })), token);
            databaseTime = time;
            token.ThrowIfCancellationRequested(); root = dir; snapshot = data.Item1; index = data.Item2.Maps.Where(m => !m.IsArchive).DistinctBy(m => m.Hash, StringComparer.OrdinalIgnoreCase).ToDictionary(m => m.Hash, StringComparer.OrdinalIgnoreCase); ShowGroups();
        }
        catch { note.Text = T("Не удалось обновить коллекции.", "Could not refresh collections."); throw; }
        finally
        {
            loading = false;
            if (!IsDisposed) { Enabled = true; if (stale && Visible) ActivatePage(); }
        }
    }
    void ShowGroups(string preferred = null)
    {
        string old = preferred ?? Current?.Name; groups.BeginUpdate(); groups.Items.Clear();
        foreach (var g in snapshot.Entries.Where(x => x.Name.Contains(find.Text, StringComparison.OrdinalIgnoreCase))) groups.Items.Add(g);
        if (groups.Items.Count > 0) groups.SelectedIndex = Math.Max(0, groups.Items.Cast<CollectionEntry>().ToList().FindIndex(g => g.Name == old));
        groups.EndUpdate(); ShowMaps();
    }
    void ShowMaps()
    {
        var all = Current?.Hashes ?? new();
        string term = mapFind.Text.Trim();
        var chosen = displayed == Current ? maps.SelectedRows.Cast<DataGridViewRow>()
            .Where(r => r.Index >= 0 && r.Index < filtered.Count).Select(r => filtered[r.Index]).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
        string retained = displayed == Current && maps.CurrentCell is { RowIndex: >= 0 } cell && cell.RowIndex < filtered.Count ? filtered[cell.RowIndex] : null;
        displayed = Current;
        filtered = all.Where(h => (!missingOnly.Checked || !index.ContainsKey(h)) && (h.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            index.TryGetValue(h, out var m) && (Path.GetFileName(m.Path).Contains(term, StringComparison.OrdinalIgnoreCase) || m.Id.ToString() == term))).ToList();
        SetRows(maps, filtered.Count);
        rename.Enabled = Current != null;
        maps.ColumnHeadersVisible = Current != null;
        int position = retained == null ? -1 : filtered.IndexOf(retained);
        maps.CurrentCell = position >= 0 ? maps[0, position] : null;
        maps.ClearSelection();
        if (chosen?.Count > 0)
            for (int i = 0; i < filtered.Count; i++)
                if (chosen.Contains(filtered[i])) maps.Rows[i].Selected = true;
        details.Enabled = maps.CurrentCell != null;
        note.Text = root == null ? T("Нажми «Обновить» для выбора osu!stable.", "Refresh to select osu!stable.") :
            T("Коллекций: ", "Collections: ") + snapshot.Entries.Count + T("   ·   Видно карт: ", "   ·   Maps shown: ") + filtered.Count + " / " + all.Count;
    }
    internal void FocusSearch() { mapFind.Focus(); mapFind.SelectAll(); }
    void ShowMapDetails()
    {
        int row = maps.CurrentRow?.Index ?? -1;
        if (row < 0 || row >= filtered.Count) return;
        string hash = filtered[row];
        var members = snapshot.Entries.Where(g => g.Hashes.Contains(hash, StringComparer.OrdinalIgnoreCase)).Select(g => g.Name);
        string file = index.TryGetValue(hash, out var map) ? map.Path + "\nBeatmap ID  " + map.Id : T("Файл отсутствует в Songs.", "File is missing from Songs.");
        DarkForm.ShowMessage(FindForm(), file + "\nMD5  " + hash + "\n\n" + T("В коллекциях", "In collections") + "\n" + string.Join("\n", members));
    }
    async Task More()
    {
        var actions = new[] { ("duplicate", T("Дублировать коллекцию", "Duplicate collection")), ("merge", T("Объединить с другой", "Merge into another")), ("copy", T("Копировать выбранные карты", "Copy selected maps")), ("move", T("Переместить выбранные карты", "Move selected maps")), ("add", T("Добавить локальную карту", "Add local difficulty")), ("remove", T("Убрать выбранные карты", "Remove selected memberships")), ("delete", T("Удалить коллекцию", "Delete collection")), ("export", T("Экспорт коллекции", "Export collection")), ("import", T("Импорт коллекций", "Import collections")), ("backup", T("Резервная копия всех", "Back up all")), ("restore", T("Восстановить из копии", "Restore backup")) };
        bool hasSelection = maps.Rows.GetRowCount(DataGridViewElementStates.Selected) > 0;
        actions = actions.Where(x => x.Item1 switch {
            "import" or "restore" => true,
            "backup" => root != null,
            "copy" or "move" or "remove" => hasSelection,
            "merge" => Current != null && snapshot.Entries.Count > 1,
            _ => Current != null
        }).ToArray();
        int i = Choice.Pick(FindForm(), T("Действие", "Action"), actions.Select(x => x.Item2).ToArray());
        if (i >= 0) await Edit(actions[i].Item1);
    }
    async Task Edit(string op)
    {
        if (Jobs.Busy) throw new IOException(T("Дождись окончания установки.", "Wait for the current installation."));
        if (root == null) { await Reload(); if (root == null) return; }
        if (loading) return;
        loading = true;
        Enabled = false;
        try { await EditSnapshot(op); }
        finally
        {
            loading = false;
            if (!IsDisposed) { Enabled = true; if (stale && Visible) ActivatePage(); }
        }
    }
    async Task EditSnapshot(string op)
    {
        var current = Current;
        if (current == null && op is not ("new" or "restore" or "import" or "backup"))
            throw new InvalidOperationException(T("Выбери коллекцию.", "Choose a collection."));
        var doc = CollectionStore.Read(CollectionStore.Write(snapshot));
        var entry = current == null ? null : doc.Entries[snapshot.Entries.IndexOf(current)];
        var chosen = maps.SelectedRows.Cast<DataGridViewRow>().Select(r => filtered[r.Index]).Distinct().ToList();
        string summary = "";
        string preferred = current?.Name;
        if (op == "export" || op == "backup")
        {
            string file = PickFile(this, "PoolDesk / osu!stable (*.db)|*.db", true, op == "backup" ? "collections-backup.db" : "collection-export.db"); if (file == null) return;
            if (string.Equals(Path.GetFullPath(file), Path.Combine(root, "collection.db"), StringComparison.OrdinalIgnoreCase)) throw new IOException(T("Выбери отдельный файл копии.", "Choose a separate backup file."));
            var output = op == "backup" ? doc : new CollectionDocument { Version = doc.Version, Entries = new() { entry } };
            byte[] bytes = CollectionStore.Write(output); await Task.Run(() => CollectionStore.Export(file, bytes)); note.Text = file; return;
        }
        if (op == "restore" || op == "import")
        {
            var path = PickFile(this, "osu!stable / PoolDesk (*.db;*.bak)|*.db;*.bak", false); if (path == null) return;
            var incoming = await Task.Run(() => CollectionStore.Read(InputPolicy.ReadFile(path, 128 * 1024 * 1024)));
            if (op == "restore") { doc = incoming; summary = T("Заменить все коллекции: ", "Replace all collections: ") + snapshot.Entries.Count + " → " + doc.Entries.Count; }
            else { foreach (var g in incoming.Entries) CollectionStore.Add(doc, g.Name, g.Hashes); summary = T("Объединить импортированные коллекции: ", "Merge imported collections: ") + incoming.Entries.Count; }
        }
        else if (op is "new" or "rename" or "duplicate")
        {
            string name = Ask(this, T("Название коллекции", "Collection name"), op == "new" ? "" : entry.Name + (op == "duplicate" ? " (2)" : "")); if (name == null) return;
            if (op == "rename" && name == entry.Name) return;
            if (doc.Entries.Any(g => (op != "rename" || g != entry) && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase))) throw new IOException(T("Название уже используется.", "Name already in use."));
            preferred = name;
            if (op == "rename") entry.Name = name; else CollectionStore.Add(doc, name, op == "new" ? Array.Empty<string>() : entry.Hashes);
            summary = op switch { "rename" => current.Name + " → " + name, "duplicate" => T("Копия: ", "Duplicate: ") + name, _ => T("Новая коллекция: ", "New collection: ") + name };
        }
        else if (op == "delete") { summary = T("Удалить коллекцию ", "Delete collection ") + entry.Name + " (" + entry.Hashes.Count + ")"; doc.Entries.Remove(entry); }
        else if (op == "add")
        {
            string path = PickFile(this, "osu! difficulty (*.osu)|*.osu", false); if (path == null) return;
            string h = LocalInventory.Md5(InputPolicy.ReadFile(path, InputPolicy.DifficultyBytes)); if (!index.ContainsKey(h)) throw new IOException(T("Файл не найден в библиотеке Songs.", "Difficulty is absent from Songs."));
            CollectionStore.Add(doc, entry.Name, new[] { h }); summary = Path.GetFileName(path) + " → " + entry.Name;
        }
        else
        {
            if (op == "merge") chosen = entry.Hashes.ToList();
            if (chosen.Count == 0) throw new InvalidOperationException(T("Сначала выдели карты в таблице.", "Select maps in the table first."));
            if (op != "remove")
            {
                var others = doc.Entries.Where(x => x != entry).ToList(); if (others.Count == 0) throw new IOException(T("Сначала создай вторую коллекцию.", "Create a second collection first."));
                int pick = Choice.Pick(FindForm(), T("Коллекция назначения", "Target collection"), others.Select(g => g.Name).ToArray()); if (pick < 0) return;
                if (op == "merge") preferred = others[pick].Name;
                CollectionStore.Add(doc, others[pick].Name, chosen); summary = entry.Name + " → " + others[pick].Name;
            }
            else summary = T("Убрать из коллекции ", "Remove from collection ") + entry.Name;
            if (op == "move" || op == "remove") entry.Hashes.RemoveAll(new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase).Contains);
            if (op == "merge") doc.Entries.Remove(entry);
            summary += " · " + chosen.Count;
        }
        if (!Confirm(this, summary + "\n" + T("Изменится collection.db. Предыдущая версия сохраняется в .bak. Файлы Songs остаются на диске.", "Updates collection.db and backs up its previous version. Song files stay on disk."))) return;
        var before = snapshot; string currentRoot = root;
        await Task.Run(() => CollectionStore.ReplaceSnapshot(currentRoot, before, doc));
        snapshot = doc;
        databaseTime = File.GetLastWriteTimeUtc(Path.Combine(currentRoot, "collection.db"));
        if (preferred != null && !preferred.Contains(find.Text, StringComparison.OrdinalIgnoreCase)) find.Clear();
        ShowGroups(preferred);
        (TopLevelControl as Shell)?.CollectionChanged();
    }
}

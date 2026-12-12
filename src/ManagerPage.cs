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
    readonly DataGridView maps = Grid(T("Файл карты", "Difficulty file"), "ID", "MD5");
    readonly TextBox find = Input(T("Найти коллекцию", "Find collection")), mapFind = Input(T("Найти карту / MD5", "Find map / MD5"));
    readonly Label note = DeskUI.Text("");
    readonly CheckBox missingOnly = new() { AutoSize = true, Text = T("Только без файла", "Missing files only"), Margin = new Padding(0, 8, 14, 4) };
    readonly CancellationTokenSource cancel = new();
    CollectionDocument snapshot = new();
    Dictionary<string, LocalMap> index = new(StringComparer.OrdinalIgnoreCase);
    List<string> filtered = new();
    string root;
    bool loading;
    internal bool Working => loading;
    CollectionEntry Current => groups.SelectedItem as CollectionEntry;
    internal ManagerPage()
    {
        Dock = DockStyle.Fill; var page = Page(); Controls.Add(page);
        Add(page, DeskUI.Text(T("Менеджер коллекций", "Collection manager"), Design.Heading));
        Button Command(string ru, string en, Func<Task> action) => Button(T(ru, en), () => _ = GuardAsync(this, action));
        Add(page, Row(find, Command("Обновить", "Refresh", Reload), Command("Создать", "Create", () => Edit("new")), Command("Переименовать", "Rename", () => Edit("rename")), Command("Ещё…", "More…", More)));
        Add(page, Row(mapFind, missingOnly, Button(T("Сведения о карте", "Map details"), ShowMapDetails)));
        var split = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72)); split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        StyleList(groups); groups.DisplayMember = ""; groups.Format += (s, e) => { if (e.ListItem is CollectionEntry g) e.Value = g.Name + "  (" + g.Hashes.Count + ")"; }; groups.FormattingEnabled = true;
        split.Controls.Add(groups, 0, 0); split.Controls.Add(maps, 1, 0); Add(page, split, true); Add(page, note);
        FitGridPage(page, split, true);
        maps.Columns[0].FillWeight = 140; maps.Columns[1].FillWeight = 45; maps.Columns[2].FillWeight = 120; maps.VirtualMode = true;
        maps.CellValueNeeded += (s, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= filtered.Count) return; string h = filtered[e.RowIndex]; index.TryGetValue(h, out var m);
            e.Value = e.ColumnIndex switch { 0 => m == null ? T("Файл не найден", "Missing file") : Path.GetFileNameWithoutExtension(m.Path), 1 => m?.Id.ToString() ?? "—", _ => h };
        };
        groups.SelectedIndexChanged += (s, e) => ShowMaps(); find.TextChanged += (s, e) => ShowGroups(); OnSearch(mapFind, () => Current?.Hashes.Count ?? 0, ShowMaps);
        missingOnly.CheckedChanged += (s, e) => ShowMaps();
        maps.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) ShowMapDetails(); };
        maps.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ShowMapDetails(); } };
        VisibleChanged += (s, e) => { if (Visible && root == null && !loading && OsuLocator.Valid(AppSettings.Current.OsuFolder)) _ = GuardAsync(this, Reload); };
        Disposed += (s, e) => { cancel.Cancel(); cancel.Dispose(); }; note.Text = T("Нажми «Обновить», чтобы прочитать коллекции osu!stable.", "Refresh to read your osu!stable collections.");
    }
    internal void ResetLibrary()
    {
        root = null; groups.Items.Clear(); index.Clear(); snapshot = new(); ShowMaps();
        if (Visible) ActivatePage();
    }
    internal void ApplyLanguage() { ShowMaps(); groups.Invalidate(); }
    internal void ActivatePage()
    {
        if (!loading && OsuLocator.Valid(AppSettings.Current.OsuFolder) && !string.Equals(root, AppSettings.Current.OsuFolder, StringComparison.OrdinalIgnoreCase))
            _ = GuardAsync(this, Reload);
    }
    async Task Reload()
    {
        if (loading) return;
        string dir = StableRoot(this); if (dir == null) return;
        loading = true; Enabled = false; note.Text = T("Читаю коллекции и индексирую Songs…", "Reading collections and indexing Songs…");
        try
        {
            var token = cancel.Token;
            var data = await Task.Run(() => (CollectionStore.Load(dir), LocalInventory.Scan(Stable.Songs(dir), token, _ => { })), token);
            token.ThrowIfCancellationRequested(); root = dir; snapshot = data.Item1; index = data.Item2.Maps.Where(m => !m.IsArchive).DistinctBy(m => m.Hash, StringComparer.OrdinalIgnoreCase).ToDictionary(m => m.Hash, StringComparer.OrdinalIgnoreCase); ShowGroups();
        }
        finally { loading = false; if (!IsDisposed) Enabled = true; }
    }
    void ShowGroups()
    {
        string old = Current?.Name; groups.BeginUpdate(); groups.Items.Clear();
        foreach (var g in snapshot.Entries.Where(x => x.Name.Contains(find.Text, StringComparison.OrdinalIgnoreCase))) groups.Items.Add(g);
        if (groups.Items.Count > 0) groups.SelectedIndex = Math.Max(0, groups.Items.Cast<CollectionEntry>().ToList().FindIndex(g => g.Name == old));
        groups.EndUpdate(); ShowMaps();
    }
    void ShowMaps()
    {
        var all = Current?.Hashes ?? new();
        string term = mapFind.Text;
        filtered = all.Where(h => (!missingOnly.Checked || !index.ContainsKey(h)) && (h.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            index.TryGetValue(h, out var m) && m.Path.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
        SetRows(maps, filtered.Count);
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
        int i = Choice.Pick(FindForm(), T("Действие", "Action"), actions.Select(x => x.Item2).ToArray());
        if (i >= 0) await Edit(actions[i].Item1);
    }
    async Task Edit(string op)
    {
        if (Jobs.Busy) throw new IOException(T("Дождись окончания установки.", "Wait for the current installation."));
        if (root == null) { await Reload(); if (root == null) return; }
        var current = Current;
        if (current == null && op is not ("new" or "restore" or "import" or "backup")) return;
        var doc = CollectionStore.Read(CollectionStore.Write(snapshot));
        var entry = current == null ? null : doc.Entries[snapshot.Entries.IndexOf(current)];
        var chosen = maps.SelectedRows.Cast<DataGridViewRow>().Select(r => filtered[r.Index]).Distinct().ToList();
        string summary = "";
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
            if (chosen.Count == 0) return;
            if (op != "remove")
            {
                var others = doc.Entries.Where(x => x != entry).ToList(); if (others.Count == 0) throw new IOException(T("Сначала создай вторую коллекцию.", "Create a second collection first."));
                int pick = Choice.Pick(FindForm(), T("Коллекция назначения", "Target collection"), others.Select(g => g.Name).ToArray()); if (pick < 0) return;
                CollectionStore.Add(doc, others[pick].Name, chosen); summary = entry.Name + " → " + others[pick].Name;
            }
            else summary = T("Убрать из коллекции ", "Remove from collection ") + entry.Name;
            if (op == "move" || op == "remove") entry.Hashes.RemoveAll(new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase).Contains);
            if (op == "merge") doc.Entries.Remove(entry);
            summary += " · " + chosen.Count;
        }
        if (!Confirm(this, summary + "\n" + T("Изменится collection.db. Предыдущая версия сохраняется в .bak. Файлы Songs остаются на диске.", "Updates collection.db and backs up its previous version. Song files stay on disk."))) return;
        var before = snapshot; string currentRoot = root;
        Enabled = false; loading = true;
        try { await Task.Run(() => CollectionStore.ReplaceSnapshot(currentRoot, before, doc)); snapshot = doc; ShowGroups(); }
        finally { loading = false; if (!IsDisposed) Enabled = true; }
    }
}

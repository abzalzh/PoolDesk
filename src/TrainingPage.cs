using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;
using PracticeFocus = TrainingProject.Focus;

internal sealed class TrainingPage : UserControl
{
    readonly Func<Pool> currentPool;
    readonly Action updateActions;
    List<Attempt> results = new();
    Dictionary<string, string> names = new();
    readonly OsuScores api = new();
    readonly System.Threading.CancellationTokenSource lifetime = new();
    internal bool Working { get; private set; }
    internal bool HasUnsaved => projects.Items.Cast<TrainingProject>().Any(p => p.Unsaved);
    readonly ComboBox projects = DeskUI.Combo(), slots = DeskUI.Combo(), players = DeskUI.Combo(), mode = DeskUI.Combo("Solo", "Team");
    readonly DataGridView grid = DeskUI.Grid(T("Игрок", "Player"), T("Счёт", "Score"), T("Точность", "Accuracy"), T("Комбо", "Combo"), T("Промахи", "Miss"), T("Моды", "Mods"), T("Система", "Scoring"), T("Дата / источник", "Time / origin"));
    readonly Label evidence = DeskUI.Text(""), notes = DeskUI.Text("");
    TrainingProject project => projects.SelectedItem as TrainingProject;
    PracticeSlot slot => slots.SelectedItem as PracticeSlot;
    TeamMember player => players.SelectedItem as TeamMember;
    internal TrainingPage(Func<Pool> currentPool)
    {
        this.currentPool = currentPool; Dock = DockStyle.Fill; Disposed += (s, e) => { if (!lifetime.IsCancellationRequested) { lifetime.Cancel(); lifetime.Dispose(); api.Dispose(); } };
        var page = Page(); Controls.Add(page);
        projects.Width = 195; slots.Width = 330;
        page.AutoScroll = true; grid.MinimumSize = new Size(0, 132);
        EmptyState(grid, DeskIcon.Practice, () => project == null
            ? (T("Начни тренировку", "Start training"), T("Создай проект и импортируй маппул", "Create a project and import a pool"))
            : slot == null
                ? (T("Добавь карты", "Add maps"), T("Импортируй открытый пул, ссылку или файл", "Import an open pool, URL or file"))
                : (T("Пока нет попыток", "No attempts yet"), T("Запиши результат или импортируй его из scores.db или osu! API", "Record an attempt or import from scores.db or the osu! API")));
        grid.Columns[7].FillWeight = 260;
        grid.Columns[6].FillWeight = 145;
        grid.Columns[3].FillWeight = grid.Columns[4].FillWeight = grid.Columns[5].FillWeight = 80;
        evidence.AutoEllipsis = true;
        Resize += (_, _) => {
            int width = Math.Max(280, ClientSize.Width - LogicalToDeviceUnits(60));
            notes.MaximumSize = new Size(width, 0);
            evidence.MaximumSize = new Size(width, Height < LogicalToDeviceUnits(420) ? evidence.Font.Height + 4 : 0);
        };
        grid.Columns[7].MinimumWidth = 135;
        projects.AccessibleName = T("Проект", "Project");
        slots.AccessibleName = T("Стадия и карта", "Stage and map");
        players.AccessibleName = T("Игрок", "Player");
        mode.AccessibleName = T("Режим тренировки", "Practice mode");
        mode.Width = 94;
        var create = Button(T("Новый проект", "New project"), New);
        var import = Button(T("Импорт пула", "Import pool"), () => _ = GuardAsync(this, ImportPool));
        var projectFile = Button(T("Файл проекта…", "Project file…"), Files);
        var team = Button(T("Команда…", "Roster…"), Roster);
        var sheet = Button(T("Таблица", "Team sheet"), Sheet);
        var online = Button("osu! API…", () => _ = GuardAsync(this, Sync));
        var local = Button("scores.db…", () => _ = GuardAsync(this, ImportLocal));
        var record = Button(T("Записать попытку", "Record attempt"), Record, true);
        var mapPlan = Button(T("План карты", "Map plan"), Plan);
        var planner = Button(T("План тренировок", "Practice planner"), Planner);
        var history = Button(T("История версий", "Pool history"), () => {
            if (project != null) DarkForm.ShowMessage(FindForm(), string.Join("\n", project.Changes.AsEnumerable().Reverse()));
        });
        var stats = Button(T("Статистика", "Statistics"), () => AllEvidence(this, EventArgs.Empty));
        var edit = Button(T("Исправить", "Edit attempt"), EditSelected);
        var tools = Button(T("Ещё…", "More…"), () => {
            var items = new List<(string Label, Action Run)> {
                (create.Text, New), (projectFile.Text, Files), (team.Text, Roster)
            };
            if (project.Changes.Count > 0) items.Add((history.Text, () => DarkForm.ShowMessage(FindForm(), string.Join("\n", project.Changes.AsEnumerable().Reverse()))));
            if (slot != null)
            {
                items.Add((sheet.Text, Sheet));
                items.Add((local.Text, () => _ = GuardAsync(this, ImportLocal)));
                if (!slot.Archived && player != null) items.Add((online.Text, () => _ = GuardAsync(this, Sync)));
                items.Add((planner.Text, Planner));
                if (results.Count > 0) items.Add((stats.Text, () => AllEvidence(this, EventArgs.Empty)));
            }
            int index = Choice.Pick(FindForm(), project.Name, items.Select(x => x.Label).ToArray());
            if (index >= 0) items[index].Run();
        });
        var actions = Row(record, edit, mapPlan, planner, stats);
        Add(page, Row(projects, create, import, projectFile, history, tools));
        var options = Row(mode, slots, players, team, sheet, online, local);
        Add(page, options);
        Add(page, notes);
        Add(page, grid, true);
        Add(page, evidence);
        Add(page, actions);
        grid.MultiSelect = false;
        grid.VirtualMode = true;
        grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= results.Count) return;
            var attempt = results[e.RowIndex];
            e.Value = e.ColumnIndex switch {
                0 => names[attempt.PlayerId],
                1 => attempt.Score.ToString("N0"),
                2 => attempt.Accuracy.ToString("0.00") + "%",
                3 => attempt.Combo,
                4 => attempt.Misses,
                5 => attempt.Mods,
                6 => attempt.Scoring,
                _ => attempt.Time.LocalDateTime.ToString("g") + " · " + (attempt.Origin == "Manual" ? T("Вручную", "Manual") : attempt.Origin)
            };
        };
        grid.CellToolTipTextNeeded += (_, e) => {
            if (e.RowIndex < 0 || e.RowIndex >= results.Count) return;
            var attempt = results[e.RowIndex];
            e.ToolTipText = attempt.Scoring + " · " + attempt.Time.LocalDateTime.ToString("g") + " · " +
                (attempt.Origin == "Manual" ? T("Вручную", "Manual") : attempt.Origin) +
                (string.IsNullOrEmpty(attempt.Note) ? "" : "\n" + attempt.Note);
        };
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Guard(this, EditSelected); };
        grid.KeyDown += (_, e) => {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Guard(this, EditSelected); }
        };
        grid.CurrentCellChanged += (_, _) => edit.Enabled = SelectedAttempt?.Origin == "Manual";
        updateActions = () => {
            bool hasProject = project != null;
            bool hasSlot = hasProject && slot != null;
            bool active = hasSlot && !slot.Archived;
            bool compact = ClientSize.Width < LogicalToDeviceUnits(875);
            tools.Visible = hasProject && compact;
            create.Visible = projectFile.Visible = !hasProject || !compact;
            projectFile.Text = hasProject ? T("Файл проекта…", "Project file…") : T("Импорт проекта…", "Import project…");
            team.Visible = !compact;
            projects.Visible = hasProject;
            options.Visible = hasSlot || hasProject && !compact;
            history.Visible = !compact && hasProject && project.Changes.Count > 0;
            slots.Visible = players.Visible = mode.Visible = hasSlot;
            sheet.Visible = online.Visible = local.Visible = hasSlot && !compact;
            planner.Visible = !compact;
            slots.Width = LogicalToDeviceUnits(compact ? 238 : ClientSize.Width < LogicalToDeviceUnits(1050) ? 210 : ClientSize.Width < LogicalToDeviceUnits(1140) ? 260 : 330);
            grid.Columns[7].Visible = grid.Columns[6].Visible = !compact;
            grid.Columns[0].Visible = !compact || mode.SelectedIndex == 1;
            online.Enabled = record.Enabled = active && player != null;
            actions.Visible = grid.ColumnHeadersVisible = hasSlot;
            notes.Visible = hasSlot || !string.IsNullOrEmpty(notes.Text);
            evidence.Visible = results.Count > 0;
            stats.Visible = results.Count > 0 && !compact;
            edit.Visible = results.Any(a => a.Origin == "Manual");
            edit.Enabled = SelectedAttempt?.Origin == "Manual";
            ThemeManager.Mark(create, hasProject ? Tone.Surface : Tone.Accent);
            ThemeManager.Apply(create);
        };
        Resize += (_, _) => updateActions();
        FitGridPage(page, grid);
        int[] widths = { 92, 90, 115, 92, 110, 82, 150, 245 };
        for (int i = 0; i < widths.Length; i++) grid.Columns[i].MinimumWidth = widths[i];
        projects.SelectedIndexChanged += (s, e) => Bind();
        slots.SelectedIndexChanged += (s, e) => Display(); players.SelectedIndexChanged += (s, e) => Display(); mode.SelectedIndexChanged += (s, e) => Display();
        if (Directory.Exists(TrainingProject.DirectoryName)) foreach (var file in Directory.EnumerateFiles(TrainingProject.DirectoryName, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                try { projects.Items.Add(TrainingProject.Read(file)); } catch (Exception ex) { CrashLog.Write(ex); notes.Text = T("Не удалось открыть проект: ", "Could not load project: ") + Path.GetFileName(file); }
            }
        if (projects.Items.Count > 0) projects.SelectedIndex = 0;
        else updateActions();
    }
    void SaveProject(TrainingProject p)
    {
        try { p.Save(); }
        catch
        {
            projects.Invalidate();
            notes.Text = T("Изменения не сохранены. Экспортируй копию или перечитай проект.", "Unsaved edits. Export a copy or reload the project.");
            throw;
        }
    }
    internal void AddChart(string stage, Chart map)
    {
        if (Working) throw new InvalidOperationException(T("Дождись завершения импорта.", "Wait for the import to finish."));
        if (projects.Items.Count == 0) New();
        if (projects.Items.Count == 0) return;
        int i = Choice.Pick(FindForm(), T("Добавить в проект", "Add to project"), projects.Items.Cast<object>().Select(p => p.ToString()).ToArray(), projects.SelectedIndex);
        if (i < 0) return;
        projects.SelectedIndex = i;
        project.AddMap(stage, map); SaveProject(project); Bind();
        slots.SelectedItem = project.Slots.Last();
    }
    void AddProject(TrainingProject p) { p.Save(); projects.Items.Add(p); projects.SelectedItem = p; }
    internal void ApplyLanguage() { Display(); slots.Refresh(); }
    internal void SelectProject(string id)
    {
        var selected = projects.Items.Cast<TrainingProject>().FirstOrDefault(p => p.Id == id);
        if (!Working && selected != null) projects.SelectedItem = selected;
    }
    void New() { string name = Ask(this, T("Название проекта", "Project name")); if (name != null) AddProject(TrainingProject.Create(name)); }
    void Bind()
    {
        var s = slot?.Id; var who = player?.Id; slots.Items.Clear(); players.Items.Clear();
        if (project == null) { Display(); return; }
        slots.Items.AddRange(project.Slots.OrderBy(x => x.Archived).Cast<object>().ToArray()); players.Items.AddRange(project.Players.Cast<object>().ToArray());
        if (slots.Items.Count > 0) slots.SelectedIndex = Math.Max(0, slots.Items.Cast<PracticeSlot>().ToList().FindIndex(x => x.Id == s));
        if (players.Items.Count > 0) players.SelectedIndex = Math.Max(0, project.Players.FindIndex(x => x.Id == who)); Display();
    }
    async Task ImportPool()
    {
        if (Working) return;
        Working = true;
        Enabled = false;
        try { await LoadPracticePool(); }
        finally { Working = false; if (!IsDisposed) Enabled = true; }
    }
    async Task LoadPracticePool()
    {
        var p = project; if (p == null) { New(); p = project; if (p == null) return; }
        var open = currentPool();
        var choices = new List<string> { T("По ссылке osu!Collector", "osu!Collector URL"), T("Из файла JSON / CSV", "From JSON / CSV") }; if (open != null) choices.Insert(0, T("Открытый турнирный пул", "Current tournament pool"));
        int n = Choice.Pick(FindForm(), T("Источник маппула", "Pool source"), choices.ToArray()); if (n < 0) return;
        Pool pool;
        if (open != null && n == 0) pool = open;
        else if (n == choices.Count - 1) { string file = PickFile(this, PoolFiles.Filter, false); if (file == null) return; pool = await Task.Run(() => PoolFiles.Read(file, null), lifetime.Token); }
        else { string url = Ask(this, T("Ссылка на маппул osu!Collector", "osu!Collector mappool URL"), p.Source); if (url == null) return; pool = await Pool.Load(url, lifetime.Token); }
        if (IsDisposed || p != project) return;
        if (p.Slots.Count > 0 && !Confirm(this, T("Обновить состав пула? Прежние попытки сохраняются.", "Update pool membership? Prior attempts are retained."))) return;
        if (IsDisposed || p != project) return;
        p.ImportPool(pool); SaveProject(p); Bind();
    }
    void Files()
    {
        int i = project == null ? 0 : Choice.Pick(FindForm(), T("Файл проекта", "Project file"), new[] { T("Импортировать копию", "Import a copy"), T("Экспортировать проект", "Export project"), T("Пороги статистики", "Consistency thresholds"), T("Перечитать с диска", "Reload from disk") });
        if (i == 0) { string file = PickFile(this, "PoolDesk (*.json)|*.json", false); if (file == null) return; var p = TrainingProject.Read(file); p.Id = Guid.NewGuid().ToString("N"); AddProject(p); }
        if (i == 1 && project != null) { string file = PickFile(this, "PoolDesk (*.json)|*.json", true, "training.json"); if (file != null) { project.WriteTo(file, false); } }
        if (i == 3 && project != null && Confirm(this, T("Открыть сохранённую версию и отбросить несохранённые правки в этом окне?", "Reload the saved version and discard unsaved edits in this window?")))
        {
            var fresh = TrainingProject.Read(project.FileName); int selected = projects.SelectedIndex;
            projects.Items[selected] = fresh; projects.SelectedIndex = selected; Bind();
        }
        if (i == 2 && project != null)
        {
            using var f = new EntryForm(T("Пороги статистики", "Consistency thresholds"));
            var min = f.Number(T("Попыток для предварительного вывода", "Attempts for emerging data"), 0, 999, project.MinSamples); min.Minimum = 2;
            var enough = f.Number(T("Попыток для оценки разброса", "Attempts to assess spread"), 0, 1000, project.EstablishedSamples);
            var mad = f.Number(T("Предел стабильного MAD точности, п. п.", "Stable accuracy MAD limit, pp"), 2, 100, project.AccuracyMadLimit); mad.Minimum = 0.01m;
            if (!f.Accept(this)) return;
            if (enough.Value <= min.Value) throw new IOException(T("Второй порог должен быть выше первого.", "The second threshold must exceed the first."));
            project.MinSamples = (int)min.Value; project.EstablishedSamples = (int)enough.Value; project.AccuracyMadLimit = mad.Value;
            SaveProject(project); Display();
        }
    }
    static string ReviewLabel(string value) => value switch
    {
        "Draft" => T("Черновик", value), "Review" => T("На проверке", value),
        "Approved" => T("Одобрен", value), "Locked" => T("Заблокирован", value), _ => value
    };
    void Roster()
    {
        if (project == null) return;
        int i = Choice.Pick(FindForm(), T("Команда", "Team"), new[] { T("Добавить игрока по имени или ID", "Add username or user ID"), T("Доступность и готовность игрока", "Availability and readiness"), T("Состав на эту карту", "Lineup for this map"), T("Статус версии пула", "Pool review state") });
        if (i == 0)
        {
            string name = Ask(this, T("Имя osu! или ID", "osu! name or ID")); if (name == null) return;
            if (project.Players.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new IOException(T("Игрок уже в команде.", "Player is already on the team."));
            project.Players.Add(new TeamMember { Name = name });
        }
        else if (i == 1 && player != null)
        {
            using var f = new EntryForm(player.Name); var availability = f.Field(T("Доступность", "Availability"), player.Availability);
            var readiness = f.Field(T("Готовность", "Readiness"), player.Readiness); var role = f.Select(T("Роль", "Role"), new[] { "Player", "Captain", "Reserve" }, player.Role);
            if (!f.Accept(this)) return; player.Availability = availability.Text; player.Readiness = readiness.Text; player.Role = role.Text;
        }
        else if (i == 2 && slot != null)
        {
            using var f = new EntryForm(slot.ToString());
            var size = f.Number(T("Игроков на карту", "Players per map"), 0, 8, project.TeamSize); size.Minimum = 1;
            var members = f.Members(T("Состав", "Lineup"), project.Players, slot.LineupIds);
            if (!f.Accept(this)) return;
            if (members.CheckedItems.Count > size.Value) throw new IOException(T("Состав превышает выбранный формат.", "Lineup exceeds the team size."));
            project.TeamSize = (int)size.Value; slot.LineupIds = members.CheckedItems.Cast<TeamMember>().Select(m => m.Id).ToList();
        }
        else if (i == 3)
        {
            var states = new[] { "Draft", "Review", "Approved", "Locked" }; int choice = Choice.Pick(FindForm(), T("Статус пула", "Pool status"), states.Select(ReviewLabel).ToArray(), Array.IndexOf(states, project.ReviewState));
            if (choice < 0) return;
            project.Changes.Add(DateTimeOffset.Now.ToString("u") + "  " + project.ReviewState + " → " + states[choice]); project.ReviewState = states[choice];
        }
        else return;
        SaveProject(project); Bind();
    }
    void Planner()
    {
        if (project == null) return;
        using var f = CreatePlanner();
        f.ShowDialog(FindForm());
    }
    internal Form CreatePlanner()
    {
        var f = new DarkForm { ShowIcon = false, Text = project.Name + " · " + T("План тренировок", "Practice planner"), StartPosition = FormStartPosition.CenterParent, Size = new Size(1040, 550), MinimumSize = new Size(635, 390), Font = Font };
        var layout = Page(); f.Body.Controls.Add(layout); layout.AutoScroll = true;
        var filter = Combo(T("Все карты", "All maps"), T("На тренировку", "Practice queue"),
            T("Только без попыток", "Unplayed only"), T("Мало данных", "Insufficient data"), T("Высокий разброс", "Volatile"));
        filter.Width = 210; filter.AccessibleName = T("Фильтр плана", "Planner filter");
        var count = DeskUI.Text("", 10, Tone.Muted);
        var scope = DeskUI.Text(mode.SelectedIndex == 1 ? T("Вся команда", "Whole team") : player?.Name ?? "Solo", 12);
        Add(layout, Row(scope, filter, count));
        var table = DeskUI.Grid(T("Стадия / слот", "Stage / slot"), T("Карта", "Map"), T("Приоритет", "Priority"), "Pick / Ban", T("Попытки", "Attempts"), T("Для тренировки", "Practice focus"), T("Состав", "Lineup"), T("Заметка", "Notes"));
        table.Columns[1].FillWeight = 180; Add(layout, table, true);
        int[] minimum = { 126, 142, 110, 92, 96, 165, 85, 88 };
        for (int i = 0; i < minimum.Length; i++) table.Columns[i].MinimumWidth = minimum[i];
        table.MinimumSize = new Size(0, 125);
        EmptyState(table, DeskIcon.Practice, () => (T("Список пуст", "Nothing here"), T("Попробуй другой фильтр", "Try another filter")));
        var stats = project.PracticeSummary(mode.SelectedIndex == 1, player?.Id);
        var active = project.Slots.Where(x => !x.Archived).OrderBy(x => x.PriorityRank)
            .ThenBy(x => stats.GetValueOrDefault(x.Id).count).ToList();
        void RefreshRows()
        {
            table.Rows.Clear();
            foreach (var s in active)
            {
                var (attempts, focus) = stats.GetValueOrDefault(s.Id);
                bool include = filter.SelectedIndex switch
                {
                    1 => focus != PracticeFocus.Other, 2 => focus == PracticeFocus.Unplayed,
                    3 => focus == PracticeFocus.Few, 4 => focus == PracticeFocus.Volatile, _ => true
                };
                if (!include) continue;
                string reason = focus switch
                {
                    PracticeFocus.Unplayed => T("Нет попыток", "Unplayed"),
                    PracticeFocus.Few => T("Мало данных", "Insufficient data"),
                    PracticeFocus.Volatile => T("Высокий разброс", "Volatile"),
                    _ => "—"
                };
                var roster = project.Players.Where(p => s.LineupIds.Contains(p.Id)).Select(p => p.Name);
                int i = table.Rows.Add(s.Stage + " / " + s.Slot, s.Title, s.PriorityLabel, s.PickBan, attempts, reason, string.Join(", ", roster), s.Note);
                table.Rows[i].Tag = s;
            }
            count.Text = T("Карт: ", "Maps: ") + table.RowCount + " / " + active.Count;
            table.Invalidate();
        }
        void OpenSelected() { if (table.CurrentRow?.Tag is PracticeSlot selected) { slots.SelectedItem = selected; f.Close(); } }
        Add(layout, Button(T("Перейти к карте", "Open difficulty"), OpenSelected, true));
        filter.SelectedIndexChanged += (s, e) => RefreshRows(); RefreshRows();
        table.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; OpenSelected(); } };
        table.CellDoubleClick += (o, e) => { if (e.RowIndex >= 0) { slots.SelectedItem = table.Rows[e.RowIndex].Tag; f.Close(); } };
        FitGridPage(layout, table);
        ThemeManager.Apply(f); return f;
    }
    void Plan()
    {
        if (slot == null) return;
        using var editor = new EntryForm(T("План карты", "Map plan"));
        var note = editor.Field(T("Заметка", "Notes"), slot.Note);
        var priority = editor.Select(T("Приоритет", "Priority"), new[] { "—", T("Низкий", "Low"), T("Средний", "Medium"), T("Высокий", "High") }, slot.PriorityLabel);
        var pick = editor.Select("Pick / Ban", new[] { "—", "Pick", "Ban", "Protect" }, slot.PickBan);
        var lineup = editor.Field(T("Состав и готовность", "Lineup and readiness"), slot.Lineup);
        if (!editor.Accept(this)) return;
        slot.Note = note.Text; slot.Priority = priority.Text; slot.PickBan = pick.Text; slot.Lineup = lineup.Text; SaveProject(project); Display();
    }
    async Task ImportLocal()
    {
        var p = project;
        var member = player;
        if (p == null || member == null) throw new IOException(T("Выбери проект и игрока.", "Choose a project and player."));
        string game = StableRoot(this);
        if (game == null) return;
        Enabled = false; Working = true;
        try
        {
            LocalScores preview;
            try { preview = await Task.Run(() => LocalScores.Preview(game, p, lifetime.Token)); }
            catch (FileNotFoundException) { throw new IOException(T("В папке игры нет scores.db.", "No scores.db in the game directory.")); }
            catch (Exception ex) when (ex is EndOfStreamException or FormatException or System.Text.DecoderFallbackException)
            {
                throw new InvalidDataException(T("Не удалось прочитать scores.db. Проверь целостность базы.", "Cannot read scores.db. Check the database for damage."), ex);
            }
            if (IsDisposed || project != p) return;
            string info = T("Без MD5 в проекте: ", "Slots without MD5: ") + preview.WithoutHash +
                T(" · Дубликаты: ", " · Duplicates: ") + preview.Duplicates +
                T(" · Несколько слотов: ", " · Ambiguous: ") + preview.Ambiguous +
                T(" · Не поддерживаются: ", " · Unsupported: ") + preview.Unsupported;
            var players = preview.Results.Select(r => r.Player).Distinct().Order().ToArray();
            if (players.Length == 0)
            {
                DarkForm.ShowMessage(FindForm(), T("Новых результатов osu!standard с точным MD5 нет.", "No new osu!standard scores matched by MD5.") + "\n" + info);
                return;
            }
            int i = Choice.Pick(FindForm(), T("Игрок из scores.db", "scores.db player"), players);
            if (i < 0) return;
            var rows = preview.Results.Where(r => r.Player == players[i]).OrderByDescending(r => r.Attempt.Time).ToList();
            using var dialog = new DarkForm { Text = "scores.db · " + preview.Version, Size = new Size(990, 520), StartPosition = FormStartPosition.CenterParent };
            var page = Page(); page.AutoScroll = true; dialog.Body.Controls.Add(page);
            var heading = DeskUI.Text(players[i] + "  →  " + p.Name + " / " + member.Name, 14);
            heading.AutoSize=false; heading.AutoEllipsis=true; heading.Height=heading.Font.Height + 8; heading.Dock=DockStyle.Top;
            Add(page, heading);
            Add(page, DeskUI.Text(info, 9, Tone.Muted));
            var table = Grid(T("Слот", "Slot"), T("Дата", "Date"), T("Моды", "Mods"), T("Система", "Scoring"), "Acc", T("Промахи", "Misses"), T("Комбо", "Combo"), T("Счёт", "Score"));
            table.Columns[1].FillWeight = 175; table.Columns[3].FillWeight = 155;
            int[] widths = { 146, 153, 72, 143, 83, 105, 82, 98 };
            for (int column=0; column<widths.Length; column++) table.Columns[column].MinimumWidth=widths[column];
            table.VirtualMode = true;
            table.CellValueNeeded += (_, e) => {
                var row = rows[e.RowIndex]; var a = row.Attempt;
                e.Value = e.ColumnIndex switch { 0 => row.Slot.ToString(), 1 => a.Time.LocalDateTime.ToString("g"), 2 => a.Mods,
                    3 => a.Scoring, 4 => a.Accuracy.ToString("0.00") + "%", 5 => a.Misses, 6 => a.Combo, _ => a.Score };
            };
            table.RowCount = rows.Count; Add(page, table, true);
            var cancel = Button(T("Отмена", "Cancel"), () => dialog.DialogResult = DialogResult.Cancel);
            Add(page, Row(Button(T("Добавить попытки · ", "Import attempts · ") + rows.Count, () => dialog.DialogResult = DialogResult.OK, true), cancel));
            FitGridPage(page, table);
            dialog.CancelButton = cancel;
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
            foreach (var row in rows)
            {
                row.Attempt.PlayerId = member.Id;
                row.Attempt.RetrievedAt = DateTimeOffset.UtcNow;
                p.Attempts.Add(row.Attempt);
            }
            SaveProject(p); Display();
        }
        finally { Working = false; if (!IsDisposed) Enabled = true; }
    }

    async Task Sync()
    {
        var p = project; var pick = slot; var member = player;
        if (p == null || pick == null || member == null) throw new IOException(T("Выбери проект, карту и игрока.", "Select a project, difficulty and player."));
        Working = true;
        Enabled = false;
        try
        {
            if (!api.Connected)
            {
                using var login = new EntryForm(T("osu! API · доступ к публичным результатам", "osu! API · public score access"));
                var id = login.Field("OAuth Client ID", ""); var secret = login.Field("Client Secret", ""); secret.UseSystemPasswordChar = true;
                if (!login.Accept(this)) return; try { await api.Connect(id.Text, secret.Text); } finally { secret.Clear(); }
            }
            string user = Ask(this, member.Name + " · osu! user ID", long.TryParse(member.Name, out _) ? member.Name : "");
            if (user == null) return; if (!long.TryParse(user, out long userId) || userId <= 0) throw new IOException("Invalid osu! user ID.");
            var recent = await api.Recent(userId); var candidates = OsuScores.Match(recent, pick, member, userId);
            var known = p.Attempts.Where(a => a.PlayerId == member.Id && a.SlotId == pick.Id && a.Origin == "osu! API").Select(a => a.ExternalId).ToHashSet();
            var fresh = candidates.Where(a => known.Add(a.ExternalId)).ToList();
            if (fresh.Count == 0) { DarkForm.ShowMessage(FindForm(), T("Среди последних публичных результатов новых попыток этой карты нет.", "No new attempts for this map among recent public scores.")); return; }
            if (!Confirm(this, member.Name + " · " + pick.Title + "\n" + T("Добавить попыток: ", "Append attempts: ") + fresh.Count)) return;
            if (IsDisposed) return;
            p.Attempts.AddRange(fresh); SaveProject(p); Display();
        }
        finally { Working = false; if (!IsDisposed) Enabled = true; }
    }
    void Sheet()
    {
        if (project == null || !project.Slots.Any(s=>!s.Archived))
            throw new InvalidOperationException(T("Сначала добавь карты в проект.", "Add maps to a project first."));
        using var table = new TeamSheet(project, RecordFor);
        table.ShowDialog(FindForm());
    }
    Attempt SelectedAttempt => grid.CurrentCell is { RowIndex: >= 0 } cell && cell.RowIndex < results.Count ? results[cell.RowIndex] : null;
    void EditSelected()
    {
        if (SelectedAttempt is not { Origin: "Manual" } current) return;
        var member = project.Players.Single(p => p.Id == current.PlayerId);
        AttemptEditor(this, slot, member, current.Scoring, current.Mods, current);
    }
    void Record() => RecordFor(this, slot, player, "Stable ScoreV2", null);
    void RecordFor(Control owner, PracticeSlot slot, TeamMember player, string scoring, string suggestedMods)
        => AttemptEditor(owner, slot, player, scoring, suggestedMods, null);
    void AttemptEditor(Control owner, PracticeSlot slot, TeamMember player, string scoring, string suggestedMods, Attempt current)
    {
        if (project == null || slot == null || player == null || current == null && slot.Archived) return;
        using var editor = new EntryForm(player.Name + " · " + slot.Slot);
        var score = editor.Number(T("Счёт", "Score"), 0, long.MaxValue, current?.Score ?? 0);
        var accuracy = editor.Number(T("Точность, %", "Accuracy %"), 2, 100, current?.Accuracy ?? 100m);
        var combo = editor.Number(T("Комбо", "Combo"), 0, int.MaxValue, current?.Combo ?? 0);
        var misses = editor.Number(T("Промахи", "Miss"), 0, int.MaxValue, current?.Misses ?? 0);
        var profile = editor.Select(T("Система подсчёта", "Scoring system"), TrainingProject.Profiles, scoring);
        var mods = editor.Field(T("Моды", "Mods"), suggestedMods ?? Ratings.ModsForSlot(slot.Slot) ?? "NM");
        var time = editor.Date(T("Дата тренировки", "Practice time"));
        if (current != null && current.Time.LocalDateTime >= time.MinDate && current.Time.LocalDateTime <= time.MaxDate)
            time.Value = current.Time.LocalDateTime;
        var initialTime = time.Value;
        var note = editor.Field(T("Заметка", "Notes"), current?.Note ?? "");
        if (current != null) editor.AllowRemoval(() => Confirm(editor, T("Удалить эту попытку?", "Delete this attempt?") +
            $"\n{player.Name} · {slot.Title}\n{current.Time.LocalDateTime:g} · {current.Score:N0}"));
        if (!editor.Accept(owner))
        {
            if (current != null && editor.DialogResult == DialogResult.Abort)
            {
                project.Attempts.Remove(current);
                SaveProject(project);
                Display();
            }
            return;
        }
        string modText = mods.Text.Trim().ToUpperInvariant();
        if (modText == "") throw new IOException(T("Укажи моды или введи NM для игры без модов.", "Enter the mods or use NM for no mods."));
        var result = current ?? new Attempt { PlayerId = player.Id, SlotId = slot.Id, Ruleset = slot.Ruleset };
        result.Scoring = profile.Text;
        result.Mods = modText;
        result.Score = (long)score.Value;
        result.Accuracy = accuracy.Value;
        result.Combo = (int)combo.Value;
        result.Misses = (int)misses.Value;
        result.Note = note.Text;
        if (current == null || time.Value != initialTime) result.Time = new DateTimeOffset(time.Value);
        if (current == null) project.Attempts.Add(result);
        SaveProject(project);
        Display();
        int index = results.IndexOf(result);
        if (index >= 0) grid.CurrentCell = grid[1, index];
    }
    void Display()
    {
        evidence.Text = "";
        evidence.Tag = null;
        notes.Text = "";
        results = slot == null || project == null ? new() : project.Attempts
            .Where(a => a.SlotId == slot.Id && (mode.SelectedIndex == 1 || a.PlayerId == player?.Id))
            .OrderByDescending(a => a.Time).ToList();
        names = project?.Players.ToDictionary(p => p.Id, p => p.Name) ?? new();
        SetRows(grid, results.Count);
        if (results.Count > 0) grid.CurrentCell = grid[1, 0];
        updateActions();
        if (slot == null || project == null) return;
        string NameOf(string id) => names[id];
        notes.Text = (project.Unsaved ? T("Не сохранено · ", "Unsaved · ") : "") + slot.Difficulty + "  ·  " + slot.Ruleset + "  ·  " + string.Join(" · ", new[] { ReviewLabel(project.ReviewState), slot.PriorityLabel, slot.PickBan, slot.Lineup, slot.Note, player?.Availability, player?.Readiness, string.Join(", ", project.Players.Where(p => slot.LineupIds.Contains(p.Id)).Select(p => p.Name)) }.Where(s => !string.IsNullOrWhiteSpace(s) && s != "—"));
        var groups = results.GroupBy(a => (a.PlayerId, a.Scoring, a.Mods, a.Ruleset)).ToList();
        var summaries = groups.Select(group =>
        {
            var scores = group.Select(a => (decimal)a.Score).ToArray(); decimal med = TrainingProject.Median(scores), mad = TrainingProject.Median(scores.Select(x => Math.Abs(x - med)));
            var ordered = group.OrderBy(a => a.Time).ToList();
            var trend = ordered.Count >= 6 ? (TrainingProject.Median(ordered.TakeLast(3).Select(a => a.Accuracy)) - TrainingProject.Median(ordered.SkipLast(3).TakeLast(3).Select(a => a.Accuracy))).ToString("+0.00;-0.00;0.00") + T(" п. п.", " pp") : "—";
            var misses = group.Select(a => (decimal)a.Misses).Order().ToArray();
            decimal typicalAcc = TrainingProject.Median(group.Select(a => a.Accuracy));
            decimal spread = TrainingProject.Median(group.Select(a => Math.Abs(a.Accuracy - typicalAcc)));
            int tail = (int)Math.Ceiling(misses.Length * 0.9m) - 1;
            return $"{NameOf(group.Key.PlayerId)} · {group.Key.Scoring} · {group.Key.Mods} · {group.Key.Ruleset}   n={scores.Length}   {T("Медиана", "Median")} {med:N0}   {T("Лучший", "Best")} {scores.Max():N0}   MAD {mad:N0}   Acc {typicalAcc:0.00}%   ΔAcc {trend}   {T("Промахи", "Misses")} ({T("медиана", "median")} / P90) {TrainingProject.Median(misses)} / {misses[tail]}   {project.Consistency(scores.Length, spread)}";
        }).ToList();
        if (groups.Count == 1)
        {
            var group = groups[0];
            evidence.Text = group.Key.Scoring + " · " + group.Key.Mods + "     " +
                T("Попыток ", "Attempts ") + group.Count() + "     " +
                T("Лучший ", "Best ") + group.Max(a => a.Score).ToString("N0") + "     " +
                T("Медиана ", "Median ") + TrainingProject.Median(group.Select(a => (decimal)a.Score)).ToString("N0");
        }
        else if (groups.Count > 1)
            evidence.Text = T("Попыток ", "Attempts ") + results.Count + T("   ·   Групп для сравнения ", "   ·   Comparable groups ") + groups.Count;
        evidence.Tag = string.Join("\n", summaries);
        evidence.DoubleClick -= AllEvidence; evidence.DoubleClick += AllEvidence;
    }
    void AllEvidence(object sender, EventArgs e) { if (evidence.Tag is string text && text.Length > 0) DarkForm.ShowMessage(FindForm(), text); }
}
internal sealed class EntryForm : DarkForm
{
    readonly TableLayoutPanel fields = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(16) };
    internal EntryForm(string title)
    {
        Text = title;
        Font = new Font(Design.Face, Design.Body);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(550, 492);
        MinimumSize = new Size(420, 300);
        MinimizeBox = false;
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(fields);
        Body.Controls.Add(scroll);
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
    }
    TControl AddField<TControl>(string label, TControl c) where TControl : Control
    {
        int i = fields.RowStyles.Count; fields.RowCount = i + 1; fields.RowStyles.Add(new RowStyle(SizeType.AutoSize)); fields.Controls.Add(DeskUI.Text(label), 0, i); c.Dock = DockStyle.Fill; fields.Controls.Add(c, 1, i); if (label.Length > 0) c.AccessibleName = label; return c;
    }
    internal TextBox Field(string label, string value) => AddField(label, new TextBox { Text = value, MaxLength = 1024 });
    internal ComboBox Select(string label, string[] choices, string value) { var c = DeskUI.Combo(choices); if (choices.Contains(value)) c.SelectedItem = value; return AddField(label, c); }
    internal NumericUpDown Number(string label, int places, decimal max, decimal value = 0) => AddField(label, new NumericUpDown { Maximum = max, DecimalPlaces = places, Value = value });
    internal CheckedListBox Members(string label, System.Collections.Generic.List<TeamMember> roster, System.Collections.Generic.List<string> selected)
    {
        var list = new CheckedListBox { Height = 145, CheckOnClick = true }; foreach (var p in roster) list.Items.Add(p, selected.Contains(p.Id)); return AddField(label, list);
    }
    internal DateTimePicker Date(string label) => AddField(label, new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm", Value = DateTime.Now });
    internal void AllowRemoval(Func<bool> confirm)
    {
        AddField("", Button(T("Удалить попытку…", "Delete attempt…"), () => {
            if (confirm()) DialogResult = DialogResult.Abort;
        }));
    }
    internal bool Accept(Control owner)
    {
        var ok = Button(T("Сохранить", "Save"), () => DialogResult = DialogResult.OK, true);
        var cancel = Button(T("Отмена", "Cancel"), () => DialogResult = DialogResult.Cancel);
        var actions = Row(cancel, ok);
        actions.Dock = DockStyle.Bottom;
        actions.FlowDirection = FlowDirection.RightToLeft;
        actions.Padding = new Padding(8, 6, 8, 10);
        Body.Controls.Add(actions);
        AcceptButton = ok;
        CancelButton = cancel;
        ThemeManager.Apply(this);
        var parent = owner.FindForm();
        var area = Screen.FromControl(parent ?? owner).WorkingArea;
        Height = Math.Min(Height, area.Height);
        return ShowDialog(parent) == DialogResult.OK;
    }
}

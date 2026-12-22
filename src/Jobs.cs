using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal sealed class BatchPlan
{
    public int Schema = 1;
    public string Id = Guid.NewGuid().ToString("N"), Name = "", Stage = "", Source = "", Root = "", Destination = "", Collection = "", State = "Queued";
    public List<Chart> Maps = new();

    public PoolSnapshot Snapshot;
    public bool? RequireNew;
    internal SyncRequest Update; // A destructive choice never survives a retry or restart.
    public string Receipt = "", Message = "";
    public List<int> FailedSets = new();
    internal bool ExplicitRetry;
    internal string PathName => Path.Combine(AppPaths.Root, "Jobs", Id + ".json");
    internal void Save() => AppPaths.Save(PathName, this);
    internal BatchPlan RetryWith(IEnumerable<Chart> maps) => new()
    {
        ExplicitRetry = true, Name = Name, Stage = Stage, Source = Source, Root = Root, Destination = Destination, Collection = Collection, Maps = maps.ToList(), RequireNew = RequireNew
    };
    public override string ToString() => Name + "  ·  " + Stage + "  ·  " + UiText.State(State);
}
internal static class Jobs
{
    internal static BatchPlan Active { get; private set; }
    internal static DownloadControl Control { get; private set; }
    static readonly Dictionary<string, CancellationTokenSource> pending = new();
    static readonly Dictionary<string, string> scheduled = new();
    static string Identity(BatchPlan plan) => string.Join("\0", plan.Root.ToUpperInvariant(), plan.Destination.ToUpperInvariant(),
        plan.Collection, string.Join(",", plan.Maps.Select(m => m.Key).Distinct().Order()));
    internal static string ProgressText = "";
    internal static event Action Changed;
    static readonly SemaphoreSlim gate = new(1, 1);
    internal static bool Busy { get { lock (pending) return pending.Count > 0; } }
    internal static bool IsPending(string id) { lock (pending) return id != null && pending.ContainsKey(id); }
    internal static int Revision { get; private set; }
    internal static int LibraryRevision { get; private set; }
    internal static TransferProgress LatestProgress { get; private set; }
    internal static void ListChanged() { Revision++; Changed?.Invoke(); }
    internal static List<BatchPlan> Read(int limit = int.MaxValue)
    {
        string dir = Path.Combine(AppPaths.Root, "Jobs");
        if (!Directory.Exists(dir)) return new();
        var plans = new List<BatchPlan>();
        foreach (var p in Directory.EnumerateFiles(dir, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                var plan = AppPaths.Load<BatchPlan>(p);
                if (plan.Schema != 1 || !Guid.TryParseExact(plan.Id, "N", out _) || plan.Id != Path.GetFileNameWithoutExtension(p) || plan.Maps == null || plan.Maps.Any(m => m == null)) continue;
                plan.Name ??= "";
                plan.Stage ??= "";
                plan.Collection ??= "";
                plan.Destination ??= "";
                plan.Root ??= "";
                if ((plan.State is "Running" or "Queued") && !IsPending(plan.Id)) plan.State = "Interrupted";
                // Rollbacks and index checks change the receipt after the original job finished.
                if (Guid.TryParseExact(plan.Receipt, "N", out _))
                {
                    string file = Path.Combine(AppPaths.History, plan.Receipt + ".json");
                    if (File.GetLastWriteTimeUtc(file) >= File.GetLastWriteTimeUtc(p))
                    {
                        try
                        {
                            var report = AppPaths.Load<InstallReceipt>(file);
                            if (report.Id == plan.Receipt && report.JobId == plan.Id && (report.Undone || report.IndexCheckedAt != null))
                            {
                                plan.State = report.Undone ? "Removed" : report.State;
                                plan.Message = report.Undone ? T("Установка отменена через историю.", "Installation undone from history.") : report.Summary;
                            }
                        }
                        catch (Exception ex) { CrashLog.Write(ex); }
                    }
                }
                plans.Add(plan);
                if (plans.Count >= limit) break;
            }
            catch (Exception ex) { CrashLog.Write(ex); }
        }
        return plans;
    }
    internal static void Pause() { if (Control == null) return; if (Control.Paused) Control.Resume(); else Control.Pause(); Changed?.Invoke(); }
    internal static void Cancel(string id)
    {
        lock (pending) { if (id != null && pending.TryGetValue(id, out var source)) source.Cancel(); }
        if (id == Active?.Id) Control?.Resume();
    }
    internal static async Task<InstallReceipt> Run(BatchPlan plan, LocalInventory inventory = null, DownloadControl control = null,
        CancellationToken token = default, IProgress<TransferProgress> extra = null, Action assertClosed = null)
    {
        assertClosed ??= Stable.Closed;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        string identity = Identity(plan);
        bool queued, acquired = false;
        lock (pending)
        {
            queued = pending.Count > 0;
            if ((!plan.ExplicitRetry && scheduled.ContainsValue(identity)) || !pending.TryAdd(plan.Id, request)) throw new InvalidOperationException(T("Задание уже в очереди.", "Job is already queued."));
            scheduled.Add(plan.Id, identity);
        }
        try
        {
            var ct = request.Token;
            // Reserve the queue position before saving, so a later request cannot overtake this one.
            var turn = gate.WaitAsync(ct);
            try { plan.State = "Queued"; await Task.Run(plan.Save); ListChanged(); }
            finally { await turn; acquired = true; }
            ct.ThrowIfCancellationRequested();
            if (queued) inventory = null;
            Active = plan; Control = control ?? new DownloadControl(); LatestProgress = null;
            plan.State = "Running"; plan.Message = ""; await Task.Run(plan.Save); ProgressText = T("Подготовка…", "Preparing…"); ListChanged();
            var stage = new Stage { Name = plan.Stage, Maps = plan.Maps };
            var pool = new Pool { Name = plan.Name, Source = plan.Source, Stages = new() { stage } };
            var settings = AppSettings.Current;
            if (plan.Root.Length > 0) assertClosed();
            var local = inventory ?? (plan.Root.Length > 0 ? await Task.Run(() => LocalInventory.Scan(Stable.Songs(plan.Root), ct, _ => { }), ct) : new LocalInventory());
            var progress = new Progress<TransferProgress>(p =>
            {
                if (Active != plan) return;
                LatestProgress = p;
                ProgressText = p.Summary;
                extra?.Report(p); Changed?.Invoke();
            });
            var receipt = await Task.Run(() => new InstallEngine(settings, assertClosed: assertClosed).Run(pool, stage, plan.Maps, plan.Root, plan.Destination, plan.Collection, local, Control, ct, progress, plan.Id, plan.Snapshot, plan.Update, plan.RequireNew));
            plan.Receipt = receipt.Id; plan.State = receipt.State; plan.FailedSets = receipt.FailedSets;
            if (receipt.CollectionCommitted) plan.RequireNew = false;
            plan.Message = receipt.Summary;
            try { await Task.Run(() => AppPaths.CleanCache((long)settings.CacheLimitGB * 1024 * 1024 * 1024)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CrashLog.Write(ex); }
            return receipt;
        }
        catch (OperationCanceledException) { plan.State = "Cancelled"; plan.Message = T("Операция отменена до установки.", "Cancelled before installation."); throw; }
        catch (Exception ex) { plan.State = "Interrupted"; plan.Message = Problem(ex); throw; }
        finally
        {
            try { await Task.Run(plan.Save); }
            finally
            {
                if (acquired)
                {
                    if (Active == plan && plan.Root.Length > 0) LibraryRevision++;
                    Active = null;
                    Control = null;
                    LatestProgress = null;
                    gate.Release();
                }
                lock (pending) { pending.Remove(plan.Id); scheduled.Remove(plan.Id); }
                ListChanged();
            }
        }
    }
}
internal sealed class DownloadsPage : UserControl
{
    readonly DataGridView grid = Grid(T("Название", "Name"), T("Стадия", "Stage"), T("Карт", "Maps"), T("Статус", "Status"));
    readonly Label details = DeskUI.Text("", 10, Tone.Muted);
    readonly Button pause, cancel, retry, undo, info;
    readonly SmoothProgress progress = new() { Height = 6, Dock = DockStyle.Top, Margin = new Padding(0, 3, 0, 5) };
    readonly TextBox search = Input(T("Найти загрузку", "Find a download"), 240);
    readonly CheckBox attention = new() { Text = T("Требуют внимания", "Needs attention"), AutoSize = true, Margin = new Padding(4, 10, 14, 0) };
    List<BatchPlan> jobs = new(), shown = new();
    BatchPlan Selected => grid.CurrentCell is { RowIndex: >= 0 } cell && cell.RowIndex < shown.Count ? shown[cell.RowIndex] : null;
    int lastRevision = -1, generation;
    string requestedId;
    internal DownloadsPage()
    {
        Dock = DockStyle.Fill;
        var page = Page();
        Controls.Add(page);
        undo = Button(T("История и откат", "History and rollback"), () => {
            using var history = new HistoryDialog();
            history.ShowDialog(FindForm());
            RefreshList();
        });
        Add(page, Row(search, attention, undo));
        grid.MultiSelect = false;
        grid.VirtualMode = true;
        grid.Columns[0].FillWeight = 150;
        grid.Columns[1].FillWeight = 105;
        grid.Columns[2].FillWeight = 42;
        grid.Columns[2].MinimumWidth = 64;
        grid.Columns[3].FillWeight = 98;
        grid.Columns[3].MinimumWidth = 143;
        grid.CellValueNeeded += (_, e) => {
            if (e.RowIndex < 0 || e.RowIndex >= shown.Count) return;
            var job = shown[e.RowIndex];
            e.Value = e.ColumnIndex switch {
                0 => job.Name, 1 => job.Stage, 2 => job.Maps.Count,
                _ => job.Id == Jobs.Active?.Id && Jobs.Control?.Paused == true ? T("На паузе", "Paused") : UiText.State(job.State)
            };
        };
        grid.CellFormatting += (_, e) => {
            if (e.RowIndex < 0 || e.RowIndex >= shown.Count || e.ColumnIndex != 3) return;
            var palette = Palette.Current;
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = shown[e.RowIndex].State switch {
                "Completed" => palette.SlotInk("NM"),
                "Running" or "Queued" => palette.Accent,
                "Cancelled" or "Removed" => palette.Muted,
                _ => palette.Warning
            };
        };
        EmptyState(grid, DeskIcon.Downloads, () => jobs.Count == 0
            ? (T("Загрузок пока нет", "No downloads yet"), T("Здесь появятся задания из турниров и коллекций", "Tournament and collection jobs will appear here"))
            : (T("Нет подходящих заданий", "No matching jobs"), T("Измени поиск или фильтр", "Change the search or filter")));
        Add(page, grid, true);
        Add(page, progress);
        Add(page, details);
        pause = Button(T("Пауза", "Pause"), Jobs.Pause);
        cancel = Button(T("Отменить задание", "Cancel job"), () => Jobs.Cancel(Selected?.Id));
        retry = Button(T("Повторить", "Retry"), () => _ = GuardAsync(this, Retry));
        info = Button(T("Подробности", "Details"), () => _ = GuardAsync(this, OpenDetails), true);
        Add(page, Row(info, pause, cancel, retry));
        FitGridPage(page, grid);
        grid.CurrentCellChanged += (_, _) => UpdateState();
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) info.PerformClick(); };
        grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; info.PerformClick(); } };
        search.TextChanged += (_, _) => Filter();
        attention.CheckedChanged += (_, _) => Filter();
        VisibleChanged += (_, _) => { if (Visible) RefreshList(); };
        Jobs.Changed += Changed;
        Disposed += (_, _) => Jobs.Changed -= Changed;
        UpdateState();
    }
    async Task OpenDetails()
    {
        var job = Selected;
        if (job == null) return;
        var report = await Task.Run(() => InstallHistory.ReadAll().FirstOrDefault(r => r.JobId == job.Id || r.Id == job.Receipt));
        if (IsDisposed || !Visible || Selected?.Id != job.Id) return;
        if (report == null) DarkForm.ShowMessage(FindForm(), UiText.State(job.State) + "\n" + job.Message);
        else InstallResult.ShowFor(this, job, report);
    }
    internal void FocusSearch() { search.Focus(); search.SelectAll(); }
    internal void ApplyLanguage() { grid.Invalidate(); UpdateState(); }
    void Changed()
    {
        if (!Visible) return;
        if (lastRevision != Jobs.Revision) RefreshList();
        else { grid.InvalidateColumn(3); UpdateState(); }
    }
    internal void SelectJob(string id)
    {
        if (id == null) return;
        requestedId = id;
        search.Clear();
        attention.Checked = false;
        RefreshList();
    }
    async void RefreshList()
    {
        int request = ++generation;
        lastRevision = Jobs.Revision;
        try
        {
            var history = await Task.Run(() => Jobs.Read());
            if (IsDisposed || request != generation) return;
            jobs = history.OrderByDescending(p => p.Id == Jobs.Active?.Id).ThenByDescending(p => Jobs.IsPending(p.Id)).ToList();
            Filter(requestedId);
            requestedId = null;
        }
        catch (Exception ex)
        {
            if (!IsDisposed && request == generation) { details.Text = Problem(ex); details.Visible = true; }
        }
    }
    void Filter(string preferredId = null)
    {
        string id = preferredId ?? Selected?.Id;
        string term = search.Text.Trim();
        shown = jobs.Where(job => (!attention.Checked || job.State is "AwaitingImport" or "Partial" or "Interrupted" or "Cancelled")
            && (term.Length == 0 || job.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || job.Stage.Contains(term, StringComparison.OrdinalIgnoreCase) || job.Collection.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
        SetRows(grid, shown.Count);
        grid.ColumnHeadersVisible = shown.Count > 0;
        if (shown.Count > 0)
        {
            int row = Math.Max(0, shown.FindIndex(job => job.Id == id));
            grid.CurrentCell = grid[0, row];
        }
        UpdateState();
    }
    void UpdateState()
    {
        var job = Selected;
        bool active = job != null && job.Id == Jobs.Active?.Id;
        pause.Visible = active;
        pause.Text = Jobs.Control?.Paused == true && active ? T("Продолжить", "Resume") : T("Пауза", "Pause");
        cancel.Visible = Jobs.IsPending(job?.Id);
        undo.Enabled = !Jobs.Busy;
        retry.Visible = job?.State is ("Interrupted" or "Cancelled" or "Partial") && job.Maps.Count > 0 &&
            Path.IsPathFullyQualified(job.Destination) && (job.Root.Length == 0 ? job.Collection.Length == 0 : Path.IsPathFullyQualified(job.Root));
        retry.Enabled = !Jobs.Busy;
        info.Text = job?.State == "AwaitingImport" ? T("Отчёт и проверка импорта", "Report and import check") : T("Подробности", "Details");
        info.Visible = job != null && !Jobs.IsPending(job.Id);
        progress.Visible = active && Jobs.LatestProgress != null;
        if (active && Jobs.LatestProgress is { } current)
        {
            progress.Maximum = current.Total;
            progress.Value = current.Done;
        }
        details.Text = active ? (Jobs.Control?.Paused == true ? T("На паузе", "Paused") + " · " : "") + Jobs.ProgressText : job?.Message ?? "";
        details.Visible = details.Text.Length > 0;
    }
    async Task Retry()
    {
        var p = Selected;
        if (p == null || !Confirm(this, p.Name + "\n" + p.Collection + "\n" + p.Destination + "\n" + T("Повторить с проверкой уже установленных карт?", "Retry and check existing difficulties?"))) return;
        var maps = p.Maps;
        if (p.State == "Partial" && p.FailedSets?.Count > 0)
        {
            var sets = p.FailedSets.Distinct().ToList();
            var choices = new[] { T("Все неудачные наборы", "All failed sets") }.Concat(sets.Select(id => "#" + id + " · " + p.Maps.FirstOrDefault(m => m.Set == id)?.Song)).ToArray();
            int n = Choice.Pick(FindForm(), T("Какие наборы повторить?", "Retry which sets?"), choices); if (n < 0) return;
            maps = p.Maps.Where(m => n == 0 ? sets.Contains(m.Set) : m.Set == sets[n - 1]).ToList();
        }
        if (maps.Count == 0) return;
        var next = p.RetryWith(maps);
        var run = Jobs.Run(next);
        SelectJob(next.Id);
        await run;
        if (!IsDisposed) SelectJob(next.Id);
    }
}

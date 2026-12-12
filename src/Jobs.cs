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
    internal SyncRequest Update; // A destructive choice never survives a retry or restart.
    public string Receipt = "", Message = "";
    public List<int> FailedSets = new();
    internal bool ExplicitRetry;
    internal string PathName => Path.Combine(AppPaths.Root, "Jobs", Id + ".json");
    internal void Save() => AppPaths.Save(PathName, this);
    internal BatchPlan RetryWith(IEnumerable<Chart> maps) => new()
    {
        ExplicitRetry = true, Name = Name, Stage = Stage, Source = Source, Root = Root, Destination = Destination, Collection = Collection, Maps = maps.ToList()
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
    static void ListChanged() { Revision++; Changed?.Invoke(); }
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
                if (plan.Schema != 1 || !Guid.TryParseExact(plan.Id, "N", out _) || plan.Id != Path.GetFileNameWithoutExtension(p) || plan.Maps == null) continue;
                if ((plan.State is "Running" or "Queued") && !IsPending(plan.Id)) plan.State = "Interrupted";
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
            Active = plan; Control = control ?? new DownloadControl();
            plan.State = "Running"; plan.Message = ""; await Task.Run(plan.Save); ProgressText = T("Подготовка…", "Preparing…"); ListChanged();
            var stage = new Stage { Name = plan.Stage, Maps = plan.Maps };
            var pool = new Pool { Name = plan.Name, Source = plan.Source, Stages = new() { stage } };
            var settings = AppSettings.Current;
            if (plan.Root.Length > 0) assertClosed();
            var local = inventory ?? (plan.Root.Length > 0 ? await Task.Run(() => LocalInventory.Scan(Stable.Songs(plan.Root), ct, _ => { }), ct) : new LocalInventory());
            var progress = new Progress<TransferProgress>(p =>
            {
                if (Active != plan) return;
                ProgressText = p.Summary;
                extra?.Report(p); Changed?.Invoke();
            });
            var receipt = await Task.Run(() => new InstallEngine(settings, assertClosed: assertClosed).Run(pool, stage, plan.Maps, plan.Root, plan.Destination, plan.Collection, local, Control, ct, progress, plan.Id, plan.Snapshot, plan.Update));
            plan.Receipt = receipt.Id; plan.State = receipt.State; plan.FailedSets = receipt.FailedSets;
            plan.Message = T("Установленных папок: ", "Installed folders: ") + receipt.Folders.Count(f => Directory.Exists(f.Path)) +
                T(" · коллекция записана: ", " · collection committed: ") + (receipt.CollectionCommitted ? T("да", "yes") : T("нет", "no"));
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
                if (acquired) { Active = null; Control = null; gate.Release(); }
                lock (pending) { pending.Remove(plan.Id); scheduled.Remove(plan.Id); }
                ListChanged();
            }
        }
    }
}
internal sealed class DownloadsPage : UserControl
{
    readonly ListBox list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly Label details = DeskUI.Text("");
    readonly Button pause, cancel, retry, undo;
    BatchPlan Selected => list.SelectedItem as BatchPlan;
    int lastRevision = -1;
    internal DownloadsPage()
    {
        Dock = DockStyle.Fill;
        var page = Page(); Controls.Add(page);
        Add(page, DeskUI.Text(T("Загрузки", "Downloads"), Design.Heading));
        StyleList(list); Add(page, list, true); Add(page, details);
        pause = Button(T("Пауза / продолжить", "Pause / resume"), Jobs.Pause);
        cancel = Button(T("Отменить задание", "Cancel job"), () => Jobs.Cancel(Selected?.Id));
        retry = Button(T("Повторить выбранную", "Retry selected"), () => _ = GuardAsync(this, Retry));
        undo = Button(T("История и откат", "History and rollback"), () => { using var history = new HistoryDialog(); history.ShowDialog(FindForm()); });
        var info = Button(T("Подробности", "Details"), () =>
        {
            if (Selected == null) return;
            var r = InstallHistory.ReadAll().FirstOrDefault(x => x.JobId == Selected.Id || x.Id == Selected.Receipt);
            if (r == null) { DarkForm.ShowMessage(FindForm(), UiText.State(Selected.State) + "\n" + Selected.Message); return; }
            var selectedMaps = Selected.Maps; int withHash = selectedMaps.Count(m => !string.IsNullOrEmpty(m.Checksum));
            string description = T("MD5 источника: ", "Source MD5 supplied: ") + withHash + "/" + selectedMaps.Count + "\n" + r.Pool + " / " + r.Stage + "\n" + r.Source + "\n" + r.Collection + "\n" + UiText.State(r.State) + "\n" +
                T("Папки в Songs: ", "Folders in Songs: ") + r.Folders.Count(f => Directory.Exists(f.Path)) + "\n" + T("Коллекция записана: ", "Collection committed: ") + (r.CollectionCommitted ? T("да","yes") : T("нет","no")) +
                "\n" + T("Ошибки: ", "Errors: ") + r.Failed + "\n" + string.Join("\n", r.Errors.Take(25)) + "\n" + string.Join("\n", r.Staging.Where(Directory.Exists)) + "\n" + r.Log;
            DarkForm.ShowMessage(FindForm(), description);
        });
        Add(page, Row(pause, cancel, retry, undo, info)); list.SelectedIndexChanged += (s, e) => UpdateState();
        FitGridPage(page, list, true);
        VisibleChanged += (s, e) => { if (Visible) RefreshList(); };
        Jobs.Changed += Changed; Disposed += (s, e) => Jobs.Changed -= Changed;
        RefreshList();
    }
    internal void ApplyLanguage() { list.Refresh(); UpdateState(); }
    void Changed() { if (!Visible) return; if (lastRevision != Jobs.Revision) RefreshList(); else UpdateState(); }
    int generation;
    internal void SelectJob(string id) { if (id != null) RefreshList(id); }
    async void RefreshList(string preferredId = null)
    {
        int request = ++generation; string id = preferredId ?? Selected?.Id; lastRevision = Jobs.Revision;
        List<BatchPlan> history;
        try { history = await Task.Run(() => Jobs.Read()); } catch (Exception ex) { if (!IsDisposed) details.Text = Problem(ex); return; }
        if (IsDisposed || request != generation) return;
        list.Items.Clear(); foreach (var plan in history) list.Items.Add(plan);
        int i = list.Items.Cast<BatchPlan>().ToList().FindIndex(p => p.Id == id);
        if (list.Items.Count > 0) list.SelectedIndex = i < 0 ? 0 : i;
        UpdateState();
    }
    void UpdateState()
    {
        if (pause == null) return;
        bool active = Selected != null && Selected.Id == Jobs.Active?.Id;
        pause.Enabled = active;
        pause.Text = Jobs.Control?.Paused == true && active ? T("Продолжить", "Resume") : T("Пауза", "Pause");
        cancel.Enabled = Jobs.IsPending(Selected?.Id);
        undo.Enabled = !Jobs.Busy;
        retry.Enabled = !Jobs.Busy && Selected != null && Selected.State != "Completed";
        details.Text = active ? Jobs.Active.Name + " · " + (Jobs.Control?.Paused == true ? T("На паузе", "Paused") : Jobs.ProgressText) :
            Selected == null ? T("Загрузки коллекций и пулов появятся здесь.", "Collection and tournament downloads will appear here.") : UiText.State(Selected.State) + "  " + Selected.Message;
    }
    async Task Retry()
    {
        var p = Selected;
        if (p == null || !Confirm(this, p.Name + "\n" + p.Collection + "\n" + p.Destination + "\n" + T("Повторить с проверкой уже установленных карт?", "Retry and check existing difficulties?"))) return;
        if (p.State == "Partial" && p.FailedSets?.Count > 0)
        {
            var sets = p.FailedSets.Distinct().ToList();
            var choices = new[] { T("Все неудачные наборы", "All failed sets") }.Concat(sets.Select(id => "#" + id + " · " + p.Maps.FirstOrDefault(m => m.Set == id)?.Song)).ToArray();
            int n = Choice.Pick(FindForm(), T("Какие наборы повторить?", "Retry which sets?"), choices); if (n < 0) return;
            var maps = p.Maps.Where(m => n == 0 ? sets.Contains(m.Set) : m.Set == sets[n - 1]).ToList();
            await Jobs.Run(p.RetryWith(maps));
        }
        else await Jobs.Run(p.RetryWith(p.Maps));
        RefreshList();
    }
}

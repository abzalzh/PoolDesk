using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal sealed class PoolSnapshot
{
    public string Source = "", Scope = "";
    public List<Entry> Entries = new();
    public List<string> Owned = new();

    internal sealed class Entry
    {
        public string Stage = "", Slot = "", Hash = "", Title = "";
        public int Id, Set;
        internal Chart Map;
        internal string Position => Stage + " / " + (Slot.Length == 0 ? "#" + Id : Slot);
        internal string Details => $"{Title} · {Id} / {Set} · {(Hash.Length > 0 ? Hash : T("без MD5", "no MD5"))}";
    }

    internal static string Identity(Pool pool) =>
        Pool.TrySource(pool.Source, out string kind, out string id) ? kind + "/" + id : pool.LocalKey;
    internal static string Local(string file) => "file/" + Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Path.GetFullPath(file).ToUpperInvariant())));

    // Empty scope tracks the whole tournament. Stage installs follow only their own stage.
    internal static PoolSnapshot Capture(Pool pool, string scope = "")
    {
        var result = new PoolSnapshot { Source = Identity(pool), Scope = scope };
        foreach (var stage in pool.Stages.Where(s => scope == "" || s.Name == scope))
            foreach (var m in stage.Maps)
                result.Entries.Add(new Entry { Stage = stage.Name ?? "", Slot = m.Slot?.Trim() ?? "", Id = m.Id, Set = m.Set,
                    Hash = m.Key.Hash, Title = m.Song + " [" + m.Difficulty + "]", Map = m });
        return result;
    }

    internal enum Kind { Added, Removed, Replaced, Version }
    internal sealed record Change(Kind Type, Entry Old, Entry Next)
    {
        internal string Label => Type switch {
            Kind.Added => T("Добавлено", "Added"), Kind.Removed => T("Убрано", "Removed"),
            Kind.Replaced => T("Замена", "Replaced"), _ => T("Версия", "Version")
        };
    }

    internal List<Change> Compare(PoolSnapshot next)
    {
        if (Source != next.Source || Scope != next.Scope) throw new InvalidOperationException();
        static (string, string, int) Key(Entry m) => (m.Stage, m.Slot.ToUpperInvariant(), m.Slot.Length == 0 ? m.Id : 0);
        var old = Entries.GroupBy(Key).ToDictionary(g => g.Key, g => new Queue<Entry>(g));
        var changes = new List<Change>();
        foreach (var m in next.Entries)
        {
            if (!old.TryGetValue(Key(m), out var group) || !group.TryDequeue(out var previous))
                changes.Add(new(Kind.Added, null, m));
            else if (previous.Id != m.Id || previous.Set != m.Set)
                changes.Add(new(Kind.Replaced, previous, m));
            else if (!string.Equals(previous.Hash, m.Hash, StringComparison.OrdinalIgnoreCase))
                changes.Add(new(Kind.Version, previous, m));
        }
        foreach (var m in old.Values.SelectMany(q => q)) changes.Add(new(Kind.Removed, m, null));
        return changes;
    }
}

internal sealed class SyncRequest
{
    internal string Before, PriorId;
    internal List<string> Remove = new();

    internal static List<string> Candidates(PoolSnapshot old, PoolSnapshot next, IEnumerable<string> shared)
    {
        // No claimed ownership for ID-only matches or hashes the user had before installation.
        var keep = next.Entries.Select(m => m.Hash).Concat(shared).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var owned = old.Owned.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return old.Entries.Select(m => m.Hash).Where(h => LocalScores.IsHash(h) && owned.Contains(h) && !keep.Contains(h))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal void Apply(InstallReceipt receipt, CollectionDocument doc)
    {
        if (Before != receipt.CollectionBefore)
            throw new IOException(T("После предпросмотра изменилась collection.db. Сравни пул ещё раз.", "collection.db changed after preview. Compare again."));
        if (Remove.Count == 0) return;
        var entry = doc.Entries.SingleOrDefault(g => g.Name == receipt.Collection);
        if (entry == null) throw new IOException(T("Коллекция больше не существует.", "The collection no longer exists."));
        var remove = Remove.Except(receipt.Hashes, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < entry.Hashes.Count; index++)
        {
            if (!remove.Contains(entry.Hashes[index])) continue;
            receipt.RemovedHashes.Add(entry.Hashes[index]);
            receipt.RemovedPositions.Add(index);
        }
        entry.Hashes.RemoveAll(remove.Contains);
    }
}

internal sealed class SyncDialog : DarkForm
{
    readonly CheckBox remove;
    internal bool RemoveOld => remove.Checked;
    internal SyncDialog(string target, List<PoolSnapshot.Change> changes, int removable)
    {
        Text = "Smart Sync · PoolDesk"; Font = new Font("Segoe UI", 10);
        Size = new Size(1000, 530); MinimumSize = new Size(620, 390); StartPosition = FormStartPosition.CenterParent;
        var page = Page(); page.AutoScroll = true; Body.Controls.Add(page);
        var name = DeskUI.Text(target, 16); name.AutoSize = false; name.Dock = DockStyle.Top;
        name.AutoEllipsis = true; name.Height = name.Font.Height + 8; Add(page, name);
        Add(page, DeskUI.Text(string.Join("   ·   ", changes.GroupBy(c => c.Label).Select(g => g.Key + " " + g.Count())), 10, Tone.Muted));
        var grid = Grid(T("Изменение", "Change"), T("Стадия / слот", "Stage / slot"), T("Было", "Previous"), T("Стало", "Current"));
        grid.VirtualMode = true;
        grid.Columns[0].FillWeight = 65; grid.Columns[2].FillWeight = grid.Columns[3].FillWeight = 150;
        grid.CellValueNeeded += (_, e) => {
            var c = changes[e.RowIndex];
            e.Value = e.ColumnIndex switch { 0 => c.Label, 1 => (c.Next ?? c.Old).Position, 2 => c.Old?.Details ?? "—", _ => c.Next?.Details ?? "—" };
        };
        grid.RowCount = changes.Count; Add(page, grid, true);
        remove = new CheckBox { AutoSize = true, Visible = removable > 0,
            Text = T("Убрать прежние записи PoolDesk из коллекции · ", "Remove old PoolDesk entries from the collection · ") + removable };
        Add(page, remove);
        Add(page, DeskUI.Text(T("Файлы в Songs и тренировки сохранятся. Откат доступен в истории.", "Songs and practice history are preserved. Undo is available in History."), 9, Tone.Muted));
        var apply = Button(T("Применить изменения", "Apply changes"), () => DialogResult = DialogResult.OK, true);
        var cancel = Button(T("Отмена", "Cancel"), () => DialogResult = DialogResult.Cancel);
        bool additions = changes.Any(c => c.Next != null);
        apply.Enabled = additions; remove.CheckedChanged += (_, _) => apply.Enabled = additions || remove.Checked;
        Add(page, Row(apply, cancel)); CancelButton = cancel;
        FitGridPage(page, grid);
    }
}

internal static class SmartSync
{
    internal static IEnumerable<string> Shared(IEnumerable<InstallReceipt> history, InstallReceipt prior) =>
        history.Where(r => !r.Undone && r.CollectionCommitted && r.Collection == prior.Collection &&
            string.Equals(r.Root, prior.Root, StringComparison.OrdinalIgnoreCase) &&
            (r.Snapshot?.Source != prior.Snapshot.Source || r.Snapshot?.Scope != prior.Snapshot.Scope))
            .SelectMany(r => r.Hashes);

    internal static List<InstallReceipt> Latest(Pool source, string root)
    {
        string key = PoolSnapshot.Identity(source);
        if (string.IsNullOrEmpty(key) || !OsuLocator.Valid(root)) return new();
        return InstallHistory.ReadAll().Where(r => !r.Undone && r.State == "Completed" && r.Snapshot?.Source == key &&
            r.Snapshot.Entries != null && r.Snapshot.Owned != null && string.Equals(root, r.Root, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(r => (r.Collection, r.Snapshot.Scope)).ToList();
    }

    internal static async Task Preview(Control owner, Pool pool)
    {
        if (Jobs.Busy) throw new IOException(T("Сначала дождись окончания загрузки.", "Wait for the current download to finish."));
        string root = StableRoot(owner);
        if (root == null) return;
        var saved = await Task.Run(() => Latest(pool, root));
        if (owner.IsDisposed) return;
        if (saved.Count == 0)
        {
            DarkForm.ShowMessage(owner.FindForm(), T("Сначала установи стадию или весь пул в этой версии PoolDesk.", "Install a stage or the whole pool in this version of PoolDesk first."));
            return;
        }
        int i = saved.Count == 1 ? 0 : Choice.Pick(owner.FindForm(), "Smart Sync", saved.Select(s => s.Stage + " · " + s.Collection).ToArray());
        if (i < 0) return;
        var prior = saved[i];
        var old = prior.Snapshot;
        var next = PoolSnapshot.Capture(pool, old.Scope);
        var diff = old.Compare(next);
        if (diff.Count == 0) { DarkForm.ShowMessage(owner.FindForm(), T("Состав пула не изменился.", "No pool changes.")); return; }
        if (next.Entries.Any(m => !m.Map.Available)) throw new IOException(T("Есть неопределённые карты. Обновление остановлено.", "Unresolved maps prevent a safe update."));
        var competing = await Task.Run(() => Shared(InstallHistory.ReadAll(), prior).ToArray());
        var candidates = SyncRequest.Candidates(old, next, competing);
        var request = new SyncRequest { Before = await Task.Run(() => InstallHistory.DbSha(root)), PriorId = prior.Id };
        if (owner.IsDisposed) return;
        using var dialog = new SyncDialog(prior.Stage + " · " + prior.Collection, diff, candidates.Count);
        if (dialog.ShowDialog(owner.FindForm()) != DialogResult.OK) return;
        if (dialog.RemoveOld)
        {
            if (!Confirm(owner, T("Убрать только перечисленные MD5 из коллекции ", "Remove only the listed MD5s from collection ") + prior.Collection + "?\n\n" + string.Join("\n", candidates))) return;
            request.Remove = candidates;
        }
        Stable.Closed();
        var job = new BatchPlan { Name = pool.Name, Source = pool.Source, Stage = prior.Stage, Collection = prior.Collection,
            Root = root, Destination = AppPaths.Cache, Snapshot = next, Update = request,
            Maps = diff.Where(c => c.Next != null).Select(c => c.Next.Map).DistinctBy(m => m.Key).ToList() };
        var result = await Jobs.Run(job);
        if (!owner.IsDisposed) DarkForm.ShowMessage(owner.FindForm(), UiText.State(result.State) + "\n" + job.Message + "\n" + string.Join("\n", result.Errors.Take(10)));
    }
}

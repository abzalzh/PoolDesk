using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using static DeskUI;

internal sealed class InstallResult : DarkForm
{
    internal static void ShowFor(Control owner, BatchPlan plan, InstallReceipt receipt)
    {
        using var window = new InstallResult(plan, receipt);
        window.ShowDialog(owner.TopLevelControl);
    }

    static string Hash(InstallReceipt r, Chart m) =>
        r.ActualHashes?.GetValueOrDefault(m.Id + "/" + m.Key.Hash) ?? m.Key.Hash;
    static string Status(InstallReceipt r, Chart m, HashSet<string> recorded, HashSet<string> pending)
    {
        string hash = Hash(r, m);
        if (!m.Available) return "Unresolved";
        if (hash.Length == 0 || !recorded.Contains(hash)) return "Unverified";
        if (string.IsNullOrEmpty(r.Root)) return "Archive";
        if (r.Collection.Length > 0 && !r.CollectionCommitted) return "Unverified";
        if (!r.IndexKnown) return "Unchecked";
        return pending.Contains(hash) ? "AwaitingImport" : "Indexed";
    }
    static string Safe(string value) => Regex.IsMatch(value ?? "", @"^[\p{L}\p{N} _.\-·/]{1,80}$") && value != null && !value.Contains("..") &&
        !value.StartsWith('/') && !Regex.IsMatch(value, "(?i)token|secret|password|bearer") ? value : "—";
    internal static System.Text.Json.JsonElement Report(BatchPlan plan, InstallReceipt r)
    {
        var recorded = r.Hashes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pending = r.PendingImport.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return System.Text.Json.JsonSerializer.SerializeToElement(new {
        version = BuildInfo.Version, stage = Safe(plan.Stage), state = r.State, r.Requested,
        r.BeforeCount, r.AfterCount, r.CollectionCommitted, r.IndexKnown,
        maps = plan.Maps.Select(m => new { stage = Safe(m.Round ?? plan.Stage), slot = Safe(m.Slot), beatmapId = m.Id,
            beatmapsetId = m.Set, expected = m.Key.Hash, actual = r.ActualHashes?.GetValueOrDefault(m.Id + "/" + m.Key.Hash),
            status = Status(r, m, recorded, pending) })
        });
    }

    internal InstallResult(BatchPlan plan, InstallReceipt r)
    {
        Text = T("Результат установки", "Installation report") + " · PoolDesk";
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font(Design.Face, 10);
        Size = new Size(820, 510); MinimumSize = new Size(590, 390);
        var page = Page(); Body.Controls.Add(page);
        var name = DeskUI.Text(r.Pool + "  /  " + r.Stage, 15);
        name.AutoSize = false; name.Height = name.Font.Height + 9; name.AutoEllipsis = true; name.Dock = DockStyle.Top;
        Add(page, name);
        Add(page, DeskUI.Text(r.Outcome + "  ·  " + r.Summary));
        Add(page, DeskUI.Text(T("Запрошено", "Requested") + $" {r.Requested}   ·   " +
            T("Скачано наборов", "Sets downloaded") + $" {r.Downloads}   ·   " +
            T("Добавлено из Songs", "Added from Songs") + $" {r.LocalAdded}   ·   " + T("Без MD5", "No MD5") + $" {r.WithoutChecksum}", 9, Tone.Muted));
        var grid = Grid(T("Слот","Slot"), T("Карта","Beatmap"), "ID", T("Результат","Result"));
        grid.Columns[0].FillWeight = 55; grid.Columns[1].FillWeight = 175;
        grid.Columns[2].FillWeight = 65; grid.Columns[3].FillWeight = 120;
        var included = r.Hashes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var waiting = r.PendingImport.ToHashSet(StringComparer.OrdinalIgnoreCase);
        grid.VirtualMode = true;
        grid.CellValueNeeded += (_, e) => {
            var m = plan.Maps[e.RowIndex];
            e.Value = e.ColumnIndex switch {
                0 => m.Slot, 1 => m.Song + " [" + m.Difficulty + "]", 2 => m.Id,
                _ => Status(r, m, included, waiting) switch {
                    "Indexed" => T("В индексе osu!", "Indexed by osu!"),
                    "AwaitingImport" => T("Нужен импорт", "Import required"),
                    "Unchecked" => T("Индекс не проверен", "Index unchecked"),
                    "Archive" => ".osz",
                    "Unresolved" => T("Нет данных", "Unresolved"),
                    _ => T("Не подтверждено", "Unverified")
                }
            };
        };
        grid.RowCount = plan.Maps.Count;
        Add(page, grid, true);
        bool pending = r.PendingImport?.Count > 0;
        Add(page, DeskUI.Text(pending ? T("В osu! открой выбор песни и нажми F5. Если карт всё ещё нет, импортируй копии .osz.",
            "Press F5 in song select. If maps are still missing, import .osz copies.") :
            T("Статус на момент операции. Откат доступен в истории загрузок.", "Status at installation time. Undo is available in download history."), 9, pending ? Tone.Warning : Tone.Muted));
        Button prepare = null;
        prepare = Button(T("Подготовить .osz", "Prepare .osz"), () => _ = GuardAsync(this, Export), true);
        prepare.Visible = pending && !r.Undone;
        var details = Button(T("Ошибки", "Errors") + " · " + r.Failed, () => ShowMessage(this, string.Join("\n\n", r.Errors.Take(25))));
        details.Visible = r.Errors.Count > 0;
        var diagnostic = Button(T("Отчёт JSON", "JSON report"), () => {
            string path = PickFile(this, "JSON|*.json", true, "PoolDesk-report.json");
            if (path != null) AppPaths.Save(path, Report(plan, r));
        });
        var log = Button(T("Журнал","Log"), () => ShowMessage(this,r.Log));
        log.Visible = File.Exists(r.Log);
        var close = Button(T("Закрыть", "Close"), Close, !pending);
        Add(page, Row(prepare, details, diagnostic, log, close));
        CancelButton = close; FitGridPage(page, grid);
        async Task Export()
        {
            using var picker = new FolderBrowserDialog { Description = T("Папка для копий .osz", "Destination for .osz copies") };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            string dest = Path.Combine(picker.SelectedPath, "PoolDesk-import-" + Guid.NewGuid().ToString("N")[..8]);
            if (AppPaths.Inside(dest, r.Songs)) throw new InvalidOperationException(T("Выбери папку вне Songs.", "Choose a location outside Songs."));
            prepare.Enabled = false;
            try
            {
                int n = await Task.Run(() => StableIndex.Export(r.Root, r.Songs, r.Hashes, InstallHistory.ReadAll(), dest));
                if (!IsDisposed) ShowMessage(this, T("Подготовлено карт", "Maps prepared") + $"  {n}/{r.PendingImport.Count}\n" +
                    (n > 0 ? T("Перетащи копии в окно osu!stable.", "Drag copies into osu!stable.") + "\n" + dest :
                    T("Нет неизменённых папок PoolDesk, которым нужен импорт. Проверь индекс ещё раз.", "No unchanged PoolDesk folders still require import. Recheck the index.")));
            }
            finally { if (!IsDisposed) prepare.Enabled = true; }
        }
    }
}

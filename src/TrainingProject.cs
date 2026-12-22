using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

internal sealed class PracticeSlot
{
    public string Id = Guid.NewGuid().ToString("N"), Stage = "", Slot = "", Title = "", Difficulty = "", Ruleset = "osu", Note = "", PickBan = "", Priority = "", Lineup = "";
    public int MapId, SetId;
    public string Checksum = "";
    public bool Archived;
    public List<string> LineupIds = new();
    internal int PriorityRank => Priority switch { "High" or "Высокий" => 0, "Medium" or "Средний" => 1, "Low" or "Низкий" => 2, _ => 3 };
    internal string PriorityLabel => PriorityRank switch { 0 => UiText.Pick("Высокий", "High"), 1 => UiText.Pick("Средний", "Medium"), 2 => UiText.Pick("Низкий", "Low"), _ => "—" };
    public override string ToString() => Stage + " / " + Slot + "  ·  " + Title + (Archived ? " †" : "");
}
internal sealed class TeamMember
{
    public string Id = Guid.NewGuid().ToString("N"), Name = "", Availability = "", Role = "Player", Readiness = "";
    public override string ToString() => Name;
}
internal sealed class Attempt
{
    public string Id = Guid.NewGuid().ToString("N"), SlotId = "", PlayerId = "", Scoring = "Stable ScoreV2", Mods = "NM", Ruleset = "osu", Note = "", Origin = "Manual";
    public string ExternalId = "", SourcePlayer = ""; public DateTimeOffset? RetrievedAt;
    public DateTimeOffset Time = DateTimeOffset.Now;
    public long Score;
    public decimal Accuracy;
    public int Combo, Misses;
}
internal sealed class TrainingProject
{
    public int Schema = 1, Revision, TeamSize = 4;
    public int MinSamples = 3, EstablishedSamples = 8;
    public decimal AccuracyMadLimit = 0.75m;
    public string ReviewState = "Draft";
    public string Id = Guid.NewGuid().ToString("N"), Name = "", Source = "";
    public List<PracticeSlot> Slots = new();
    public List<TeamMember> Players = new();
    public List<Attempt> Attempts = new();
    public List<string> Changes = new();
    string savedPath;
    byte[] savedHash;
    internal static readonly string[] Profiles = { "Stable ScoreV1", "Stable ScoreV2", "osu!lazer" };
    internal static string DirectoryName => Path.Combine(AppPaths.Root, "Projects");
    internal string FileName => Path.Combine(DirectoryName, Id + ".json");
    public override string ToString() => (Unsaved ? "* " : "") + Name;
    internal static TrainingProject Create(string name)
    {
        var p = new TrainingProject { Name = name }; p.Players.Add(new TeamMember { Name = UiText.Pick("Я", "Me") }); return p;
    }
    internal void AddMap(string stage, Chart m)
    {
        if (ReviewState == "Locked") throw new IOException(UiText.Pick("Пул зафиксирован.", "Pool is locked."));
        if (!m.Available) throw new InvalidDataException(UiText.Pick("Нет данных о карте.", "Unresolved map."));
        if (Slots.Any(s => !s.Archived && s.MapId == m.Id && string.Equals(s.Checksum, m.Checksum ?? "", StringComparison.OrdinalIgnoreCase)))
            throw new IOException(UiText.Pick("Эта версия уже есть в проекте.", "This version is already in the project."));
        Slots.Add(new PracticeSlot { Stage = stage, Slot = m.Slot ?? "", Title = m.Song, Difficulty = m.Difficulty,
            Ruleset = string.IsNullOrWhiteSpace(m.Mode) ? "osu" : m.Mode, MapId = m.Id, SetId = m.Set, Checksum = m.Checksum ?? "" });
        Changes.Add($"{DateTimeOffset.Now:u}  + {stage} / {m.Slot} · {m.Song}");
        Revision++;
    }

    internal void ImportPool(Pool pool)
    {
        if (ReviewState == "Locked") throw new IOException(UiText.Pick("Пул зафиксирован. Сначала верни его в черновик.", "Pool is locked. Return it to draft before importing."));
        var changes = new List<string>();
        var existing = Slots.ToLookup(s => (s.Stage, s.Slot, s.MapId));
        var seen = new HashSet<string>();
        int added = 0;
        foreach (var stage in pool.Stages) foreach (var m in stage.Maps.Where(x => x.Available))
            {
                var s = existing[(stage.Name, m.Slot ?? "", m.Id)].FirstOrDefault(x =>
                    !seen.Contains(x.Id) && string.Equals(x.Checksum ?? "", m.Checksum ?? "", StringComparison.OrdinalIgnoreCase));
                // A changed (or previously unknown) revision gets a separate slot. Keep prior attempts intact.
                if (s == null) { s = new PracticeSlot { Stage = stage.Name, Slot = m.Slot ?? "", MapId = m.Id }; Slots.Add(s); added++; changes.Add("+ " + s.Stage + " / " + s.Slot + " · " + m.Song + " [" + m.Difficulty + "]"); }
                s.Checksum = m.Checksum ?? ""; s.SetId = m.Set;
                s.Title = m.Song; s.Difficulty = m.Difficulty; s.Ruleset = string.IsNullOrWhiteSpace(m.Mode) ? "osu" : m.Mode; s.Archived = false; seen.Add(s.Id);
            }
        if (seen.Count == 0) throw new InvalidDataException("Empty mappool.");
        int removed = Slots.Count(s => !seen.Contains(s.Id) && !s.Archived);
        foreach (var s in Slots.Where(s => !seen.Contains(s.Id) && !s.Archived)) { s.Archived = true; changes.Add("− " + s); }
        Source = pool.Source; Revision++; Changes.Add($"{DateTimeOffset.Now:u}  v{Revision}  +{added} / −{removed}  {pool.Name}" + Environment.NewLine + string.Join(Environment.NewLine, changes));
    }
    internal static decimal Median(IEnumerable<decimal> values)
    {
        var n = values.OrderBy(x => x).ToArray(); if (n.Length == 0) throw new ArgumentException();
        return (n[(n.Length - 1) / 2] + n[n.Length / 2]) / 2;
    }
    internal void Validate()
    {
        bool ids(IEnumerable<string> values) { var set = new HashSet<string>(); return values.All(x => Guid.TryParseExact(x, "N", out _) && set.Add(x)); }
        if (MinSamples < 2 || EstablishedSamples <= MinSamples || EstablishedSamples > 1000 || AccuracyMadLimit <= 0 || AccuracyMadLimit > 100 ||
            TeamSize < 1 || TeamSize > 8 || Schema != 1 || !Guid.TryParseExact(Id, "N", out _) || string.IsNullOrWhiteSpace(Name) || Name.Length > 256 ||
            Slots == null || Players == null || Attempts == null || Changes == null || Players.Count == 0 || Players.Count > 256 || Slots.Count > 50000 || Attempts.Count > 200000 ||
            !ids(Slots.Select(s => s?.Id)) || !ids(Players.Select(p => p?.Id)) || !ids(Attempts.Select(a => a?.Id))) throw new InvalidDataException("Invalid training project or unsupported schema.");
        var slots = Slots.Select(s => s.Id).ToHashSet(); var players = Players.Select(p => p.Id).ToHashSet();
        if (Slots.Any(s => s.MapId <= 0 || s.Title == null || s.Difficulty == null || s.LineupIds == null || s.LineupIds.Any(id => !players.Contains(id))) || Players.Any(p => string.IsNullOrWhiteSpace(p.Name))) throw new InvalidDataException("Invalid roster.");
        if (Attempts.Any(a => !slots.Contains(a.SlotId) || !players.Contains(a.PlayerId) || !Profiles.Contains(a.Scoring) || a.Accuracy < 0 || a.Accuracy > 100 || a.Score < 0 || a.Misses < 0 || a.Combo < 0 || string.IsNullOrWhiteSpace(a.Mods) || string.IsNullOrWhiteSpace(a.Ruleset)))
            throw new InvalidDataException("Invalid practice attempt.");
    }
    internal enum Focus { Unplayed, Few, Volatile, Other }

    internal Dictionary<string, (int count, Focus focus)> PracticeSummary(bool team, string playerId)
    {
        // Keep score systems, rulesets, players and mods separate just like the results view.
        var attempts = Attempts.Where(a => team || a.PlayerId == playerId);
        var stats = new Dictionary<string, (int, Focus)>();
        foreach (var slot in attempts.GroupBy(a => a.SlotId))
        {
            var focus = Focus.Few;
            foreach (var group in slot.GroupBy(a => (a.PlayerId, a.Scoring, a.Mods, a.Ruleset)))
            {
                if (group.Count() < MinSamples) continue;
                focus = Focus.Other;
                if (group.Count() < EstablishedSamples) continue;
                var median = Median(group.Select(a => a.Accuracy));
                if (Median(group.Select(a => Math.Abs(a.Accuracy - median))) > AccuracyMadLimit)
                {
                    focus = Focus.Volatile;
                    break;
                }
            }
            stats[slot.Key] = (slot.Count(), focus);
        }
        return stats;
    }

    internal string Consistency(int samples, decimal accuracyMad)
    {
        if (samples < MinSamples) return UiText.Pick("Мало данных", "Insufficient data");
        if (samples < EstablishedSamples) return UiText.Pick("Предварительно", "Emerging");
        return accuracyMad <= AccuracyMadLimit ? UiText.Pick("Стабильно", "Stable") : UiText.Pick("Высокий разброс", "Volatile");
    }
    internal bool Unsaved { get; private set; }
    internal void Save()
    {
        Unsaved = true;
        WriteTo(FileName, true);
        Unsaved = false;
    }
    internal void WriteTo(string path, bool replace)
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(f, this, AppPaths.Json);
                if (f.Length > 32 * 1024 * 1024) throw new InvalidDataException("Training project exceeds 32 MiB.");
                f.Flush(true);
            }
            if (!replace) { File.Move(temp, path); return; }
            string fullPath = Path.GetFullPath(path);
            using var writerLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            bool existing = File.Exists(path);
            bool known = string.Equals(savedPath, fullPath, StringComparison.OrdinalIgnoreCase);
            using var original = existing ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null;
            if (known != existing || existing && (original.Length > 32 * 1024 * 1024 || !SHA256.HashData(original).SequenceEqual(savedHash)))
                throw new IOException(UiText.Pick("Проект изменился после открытия. В меню «Файл проекта» можно экспортировать свои правки или перечитать проект с диска.", "The project changed on disk. Use Project file to export your edits or reload the saved project."));
            byte[] hash;
            using (var written = File.OpenRead(temp)) hash = SHA256.HashData(written);
            if (existing)
            {
                string backup = path + ".bak";
                File.Replace(temp, path, backup);
                if (InstallHistory.Sha(backup) != Convert.ToHexString(savedHash))
                {
                    if (InstallHistory.Sha(path) == Convert.ToHexString(hash))
                        File.Replace(backup, path, path + "." + Guid.NewGuid().ToString("N") + ".conflict");
                    throw new IOException(UiText.Pick("Проект изменился во время записи. Проверь копии на диске.", "Project changed during save. Check the copies on disk."));
                }
            }
            else File.Move(temp, path);
            savedPath = fullPath; savedHash = hash;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    internal static TrainingProject Read(string path)
    {
        var bytes = InputPolicy.ReadFile(path, 32 * 1024 * 1024);
        var project = JsonSerializer.Deserialize<TrainingProject>(bytes, AppPaths.Json) ?? throw new InvalidDataException("Empty project.");
        project.Validate(); project.savedPath = Path.GetFullPath(path); project.savedHash = SHA256.HashData(bytes); return project;
    }
}

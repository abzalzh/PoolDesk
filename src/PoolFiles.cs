using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

internal static class PoolFiles
{
    internal const string Filter = "PoolDesk pool / CSV (*.json;*.csv)|*.json;*.csv";
    internal sealed class Row
    {
        public string Stage = "", Slot = "", Title = "", Difficulty = "", Creator = "", Status = "", Mode = "osu", Checksum = "";
        public int BeatmapId, BeatmapsetId;
        public long? DownloadBytes;
        public double? Stars, BPM, Length, CS, AR, OD, HP;
    }
    internal sealed class Package { public int Schema; public string Name = ""; public bool Tournament; public List<Row> Maps = new(); }
    internal static Pool Read(string file, bool tournament = true)
    {
        byte[] bytes = InputPolicy.ReadFile(file, InputPolicy.JsonLimit);
        Package doc;
        if (Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            doc = new Package { Schema = 1, Name = Path.GetFileNameWithoutExtension(file), Tournament = tournament };
            using var rows = CsvRows(bytes).GetEnumerator();
            if (!rows.MoveNext()) throw new InvalidDataException("CSV header missing.");
            var header = rows.Current;
            var cols = header.Select((h, i) => (h, i)).ToDictionary(x => x.h.Trim(), x => x.i, StringComparer.OrdinalIgnoreCase);
            foreach (var col in new[] { "beatmapId", "beatmapsetId", "title", "difficulty" }) if (!cols.ContainsKey(col)) throw new InvalidDataException("CSV column missing: " + col);
            while (rows.MoveNext())
            {
                var values = rows.Current; if (values == null || values.Length != header.Length || doc.Maps.Count >= InputPolicy.MapLimit) throw new InvalidDataException("Invalid CSV row.");
                string Get(string key) => cols.TryGetValue(key, out int i) ? values[i] : "";
                int Id(string key) => int.TryParse(Get(key), out int n) ? n : 0;
                double? D(string key) => double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : null;
                doc.Maps.Add(new Row { DownloadBytes = long.TryParse(Get("downloadBytes"), out long size) ? size : null, Stage = Get("stage"), Slot = Get("slot"), BeatmapId = Id("beatmapId"), BeatmapsetId = Id("beatmapsetId"), Title = Get("title"), Difficulty = Get("difficulty"), Checksum = Get("checksum"), Stars = D("stars"), BPM = D("bpm"), Length = D("length"), Creator = Get("creator"), Status = Get("status"), Mode = "osu" });
            }
        }
        else
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            if (json.RootElement.TryGetProperty("rounds", out _))
            {
                if (!tournament) throw new InvalidDataException("Expected an ordinary collection.");
                var raw = Pool.ParseTournament(Encoding.UTF8.GetString(bytes));
                raw.LocalKey = PoolSnapshot.Local(file);
                return raw;
            }
            doc = json.RootElement.Deserialize<Package>(AppPaths.Json);
        }
        if (doc?.Schema != 1 || doc.Maps == null || doc.Maps.Count == 0 || doc.Maps.Count > InputPolicy.MapLimit || doc.Tournament != tournament) throw new InvalidDataException("Unsupported pool type, schema or size.");
        var pool = new Pool { Name = doc.Name ?? "", Tournament = tournament, LocalKey = PoolSnapshot.Local(file) };
        foreach (var group in doc.Maps.GroupBy(r => tournament ? r.Stage ?? "" : UiText.Pick("Все карты", "All maps")))
        {
            var stage = new Stage { Name = string.IsNullOrWhiteSpace(group.Key) ? pool.Name : group.Key };
            foreach (var r in group)
            {
                if (r.BeatmapId <= 0 || r.BeatmapsetId <= 0 || string.IsNullOrWhiteSpace(r.Difficulty) || r.Title == null || r.Checksum?.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(r.Checksum, @"\A[a-fA-F0-9]{32}\z")) throw new InvalidDataException("Invalid difficulty in pool file.");
                stage.Maps.Add(new Chart { DownloadBytes = r.DownloadBytes is > 0 and <= InputPolicy.ArchiveBytes ? r.DownloadBytes : null, Id = r.BeatmapId, Set = r.BeatmapsetId, Slot = tournament ? r.Slot ?? "" : "", Song = r.Title, Difficulty = r.Difficulty, Creator = r.Creator, Mode = r.Mode, Status = r.Status, Checksum = r.Checksum, Stars = r.Stars, BPM = r.BPM, Length = r.Length, CS = r.CS, AR = r.AR, OD = r.OD, HP = r.HP });
            }
            pool.Stages.Add(stage);
        }
        return pool;
    }
    static IEnumerable<string[]> CsvRows(byte[] bytes)
    {
        // Preserve TextFieldParser's quoted fields, embedded newlines and BOM handling.
        if (bytes.AsSpan().Contains((byte)'"') || bytes.AsSpan().Contains((byte)0))
        {
            using var parser = new TextFieldParser(new MemoryStream(bytes), new UTF8Encoding(false, true), true);
            parser.SetDelimiters(",");
            while (!parser.EndOfData) yield return parser.ReadFields();
            yield break;
        }
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true));
        while (reader.ReadLine() is string line)
            if (!string.IsNullOrWhiteSpace(line)) yield return line.Split(',', StringSplitOptions.TrimEntries);
    }

    internal static void Save(Pool pool, string file)
    {
        var doc = new Package { Schema = 1, Name = pool.Name, Tournament = pool.Tournament };
        foreach (var stage in pool.Stages) foreach (var m in stage.Maps)
            {
                if (!m.Available) throw new InvalidDataException(UiText.Pick("Пул содержит неопределённые карты. Экспорт остановлен.", "Unresolved difficulties prevent a complete export."));
                doc.Maps.Add(new Row { DownloadBytes = m.DownloadBytes, Stage = stage.Name, Slot = m.Slot, Title = m.Song, Difficulty = m.Difficulty, BeatmapId = m.Id, BeatmapsetId = m.Set, Creator = m.Creator, Mode = m.Mode, Checksum = m.Checksum, Stars = m.Stars, BPM = m.BPM, Length = m.Length, CS = m.CS, AR = m.AR, OD = m.OD, HP = m.HP, Status = m.Status });
            }
        var data = JsonSerializer.SerializeToUtf8Bytes(doc, AppPaths.Json); if (data.Length > InputPolicy.JsonLimit) throw new InvalidDataException("Pool export exceeds 24 MiB.");
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, data); File.Move(temp, file); } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

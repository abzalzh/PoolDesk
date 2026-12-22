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
    internal static Pool Read(string file, bool? tournament = true)
    {
        byte[] bytes = InputPolicy.ReadFile(file, InputPolicy.JsonLimit);
        Package doc;
        if (Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            doc = new Package { Schema = 1, Name = Path.GetFileNameWithoutExtension(file) };
            using var rows = CsvRows(bytes).GetEnumerator();
            if (!rows.MoveNext()) throw new InvalidDataException("CSV header missing.");
            var header = rows.Current;
            var cols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++)
                if (!cols.TryAdd(header[i].Trim(), i))
                    throw new InvalidDataException(UiText.Pick("CSV содержит повторяющиеся столбцы.", "Duplicate CSV column names."));
            doc.Tournament = tournament ?? (cols.ContainsKey("stage") || cols.ContainsKey("slot"));
            foreach (var col in new[] { "beatmapId", "beatmapsetId", "title", "difficulty" }) if (!cols.ContainsKey(col)) throw new InvalidDataException(DeskUI.T("В CSV нужен столбец ", "CSV needs the column ") + col + ".");
            while (rows.MoveNext())
            {
                var values = rows.Current; if (values == null || values.Length != header.Length || doc.Maps.Count >= InputPolicy.MapLimit) throw new InvalidDataException("Invalid CSV row.");
                string Get(string key) => cols.TryGetValue(key, out int i) ? values[i] : "";
                int Id(string key) => int.TryParse(Get(key), out int n) ? n : 0;
                double? D(string key) => double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : null;
                doc.Maps.Add(new Row { DownloadBytes = long.TryParse(Get("downloadBytes"), out long size) ? size : null, Stage = Get("stage").Trim(), Slot = Get("slot").Trim(), BeatmapId = Id("beatmapId"), BeatmapsetId = Id("beatmapsetId"), Title = Get("title"), Difficulty = Get("difficulty"), Checksum = Get("checksum").Trim(), Stars = D("stars"), BPM = D("bpm"), Length = D("length"), CS = D("cs"), AR = D("ar"), OD = D("od"), HP = D("hp"), Creator = Get("creator"), Status = Get("status"), Mode = string.IsNullOrWhiteSpace(Get("mode")) ? "osu" : Get("mode").Trim() });
            }
        }
        else
        {
            ReadOnlyMemory<byte> content = bytes;
            if (bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble)) content = content[Encoding.UTF8.Preamble.Length..];
            using var json = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 32 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a pool object.");
            if (json.RootElement.TryGetProperty("rounds", out _))
            {
                if (tournament == false) throw new InvalidDataException(UiText.Pick("Этот файл содержит турнир. Открой его в разделе «Турниры».", "This is a tournament file. Open it in Tournaments."));
                var raw = Pool.ParseTournament(Encoding.UTF8.GetString(content.Span));
                raw.LocalKey = PoolSnapshot.Local(file);
                return raw;
            }
            doc = json.RootElement.Deserialize<Package>(AppPaths.Json);
        }
        if (doc?.Schema != 1 || doc.Maps == null || doc.Maps.Count == 0 || doc.Maps.Count > InputPolicy.MapLimit || doc.Maps.Any(row => row == null))
            throw new InvalidDataException("Unsupported pool schema or size.");
        if (tournament.HasValue && doc.Tournament != tournament.Value)
            throw new InvalidDataException(doc.Tournament
                ? UiText.Pick("Этот файл содержит турнир. Открой его в разделе «Турниры».", "This is a tournament file. Open it in Tournaments.")
                : UiText.Pick("Этот файл содержит коллекцию. Открой её в разделе «Скачать карты».", "This is a collection file. Open it in Download maps."));
        var pool = new Pool { Name = string.IsNullOrWhiteSpace(doc.Name) ? Path.GetFileNameWithoutExtension(file) : doc.Name, Tournament = doc.Tournament, LocalKey = PoolSnapshot.Local(file) };
        foreach (var group in doc.Maps.GroupBy(r => doc.Tournament ? r.Stage ?? "" : UiText.Pick("Все карты", "All maps")))
        {
            var stage = new Stage { Name = string.IsNullOrWhiteSpace(group.Key) ? pool.Name : group.Key };
            foreach (var r in group)
            {
                if (r.BeatmapId <= 0 || r.BeatmapsetId <= 0 || string.IsNullOrWhiteSpace(r.Difficulty) || r.Title == null || r.Checksum?.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(r.Checksum, @"\A[a-fA-F0-9]{32}\z")) throw new InvalidDataException("Invalid difficulty in pool file.");
                stage.Maps.Add(new Chart { DownloadBytes = r.DownloadBytes is > 0 and <= InputPolicy.ArchiveBytes ? r.DownloadBytes : null, Id = r.BeatmapId, Set = r.BeatmapsetId, Slot = doc.Tournament ? r.Slot ?? "" : "", Song = r.Title, Difficulty = r.Difficulty, Creator = r.Creator, Mode = r.Mode, Status = r.Status, Checksum = r.Checksum, Stars = r.Stars, BPM = r.BPM, Length = r.Length, CS = r.CS, AR = r.AR, OD = r.OD, HP = r.HP });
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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Text.Json;
using System.Windows.Forms;

class Chart {
    public int Id, Set;
    internal (int Set, int Id, string Hash) Key => (Set, Id, (Checksum ?? "").ToLowerInvariant());
    public string Slot, Song, Difficulty, Round;
    internal Chart InRound(string name) { var copy = (Chart)MemberwiseClone(); copy.Round = name; return copy; }
    public long? DownloadBytes;
    public double? Stars, CS, AR, OD, HP, BPM, Length;
    public string Creator, Mode, Status, Checksum;
    public double? BaseStars, ModStars;
    public string RatingError;
    public bool RatingLoading;
    public string ModCode { get { return Ratings.ModsForSlot(Slot); } }
    public bool FreeMods { get { return System.Text.RegularExpressions.Regex.IsMatch(Slot ?? "", @"^(FM|TB)\d*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase); } }
    public static string FormatStars(double? value) { return value.HasValue ? value.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ★" : "—"; }
    public string RatingDetails { get {
        return L.T("Без модов: ") + FormatStars(BaseStars) + "     |     " + (ModCode ?? L.T("Неизвестные моды")) + ": " + FormatStars(ModStars) +
            (FreeMods ? L.T(" (FM/TB: набор модов не задан)") : "") + "\n" +
            (RatingLoading ? L.T("Рассчитываю по файлу карты…") : !String.IsNullOrEmpty(RatingError) ? L.Translate(RatingError) : L.T("rosu-pp 4.0.1 · stable · остальные параметры — без модов"));
    } }
    internal bool Matches(string[] terms)
    {
        if (terms.Length == 0) return true;
        Span<char> number = stackalloc char[12];
        foreach (var term in terms)
        {
            const StringComparison match = StringComparison.OrdinalIgnoreCase;
            if (term.StartsWith("id:", match) && int.TryParse(term.AsSpan(3), out int exact))
            {
                if (Id <= 0 || Id != exact) return false;
                continue;
            }
            if (Slot?.Contains(term, match) == true || Song?.Contains(term, match) == true ||
                Creator?.Contains(term, match) == true || Difficulty?.Contains(term, match) == true) continue;
            if (term.Length > 0 && char.IsAsciiDigit(term[0]) && Id > 0 && Id.TryFormat(number, out int size) && number[..size].Contains(term.AsSpan(), match)) continue;
            return false;
        }
        return true;
    }
    // Parse full osu! links once per search, before filtering large collections.
    internal static string[] SearchTerms(string query)
    {
        var terms = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < terms.Length; i++)
            if (terms[i].StartsWith("https://osu.ppy.sh/", StringComparison.OrdinalIgnoreCase) && BeatmapLinkId(terms[i]) is > 0 and var id)
                terms[i] = "id:" + id;
        return terms;
    }
    static int BeatmapLinkId(string term)
    {
        if (!Uri.TryCreate(term, UriKind.Absolute, out var uri)) return 0;
        string value = uri.AbsolutePath.StartsWith("/beatmaps/", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath.StartsWith("/b/", StringComparison.OrdinalIgnoreCase)
            ? uri.AbsolutePath.TrimEnd('/').Split('/').Last()
            : uri.AbsolutePath.StartsWith("/beatmapsets/", StringComparison.OrdinalIgnoreCase) ? uri.Fragment.Split('/').Last() : "";
        return int.TryParse(value, out int id) ? id : 0;
    }
    public bool Available { get { return Id > 0 && Set > 0 && !String.IsNullOrWhiteSpace(Difficulty); } }
    public string Url { get { return Id > 0 ? "https://osu.ppy.sh/beatmaps/" + Id : L.T("Источник не передал ID карты — ссылка неизвестна."); } }
    internal static string Duration(double? value)
    {
        if (value is not (>= 0 and <= int.MaxValue)) return "—";
        int seconds = (int)value.Value;
        return $"{seconds / 60}:{seconds % 60:00}";
    }
    public static string Display(double? value) { return value.HasValue ? value.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "—"; }
    public string StarText { get { return ModStars.HasValue ? FormatStars(ModStars) + " " + ModCode + (FreeMods ? "*" : "") : RatingLoading ? L.T("Расчёт…") : "—"; } }
}
class Stage {
    public string Name;
    public List<Chart> Maps = new List<Chart>();
    public override string ToString() { return Name == "Все карты" || Name == "All maps" ? L.T("Все карты") : Name; }
}
class Pool {
    public string Name;
    public string Source="";
    internal string LocalKey = "";
    public bool Tournament;
    public List<Stage> Stages = new List<Stage>();
    internal string[] SlotNames() => Stages.SelectMany(s => s.Maps)
        .Select(m => m.Slot?.Trim()).Where(s => !string.IsNullOrWhiteSpace(s))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal Stage SelectSlot(string slot) => new Stage {
        Name = UiText.Pick("Все стадии", "All stages") + " · " + slot,
        Maps = Stages.SelectMany(s => s.Maps)
            .Where(m => string.Equals(m.Slot?.Trim(), slot?.Trim(), StringComparison.OrdinalIgnoreCase)).ToList()
    };
    static readonly HttpClient http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    public string Description = "", Author = "";
    internal const string ExampleTournament = "https://osucollector.com/tournaments/73";
    internal const string ExampleCollection = "https://osucollector.com/collections/2213";

    static string Field(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
    static int Number(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;
    static double? Decimal(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) && double.IsFinite(n) ? n : null;
    static JsonElement.ArrayEnumerator Items(JsonElement obj, string key, int limit) {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() > limit)
            throw new InvalidDataException("Unexpected or oversized source field: " + key);
        return arr.EnumerateArray();
    }
    internal static Pool ParseTournament(string json) {
        if (Encoding.UTF8.GetByteCount(json) > InputPolicy.JsonLimit) throw new InvalidDataException("Source too large.");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        return TournamentData(document.RootElement);
    }
    static Pool TournamentData(JsonElement data) {
        var pool = new Pool { Name = Field(data,"name"), Tournament = true };
        int total = 0;
        foreach (var round in Items(data,"rounds",512)) {
            var stage = new Stage { Name = Field(round,"round") };
            foreach (var mod in Items(round,"mods",256)) {
                int index = 0;
                foreach (var map in Items(mod,"maps",InputPolicy.MapLimit - total)) {
                    stage.Maps.Add(Parse(map, Field(mod,"mod").ToUpperInvariant() + (++index), null));
                    total++;
                }
            }
            pool.Stages.Add(stage);
        }
        if (!pool.Stages.Any(stage => stage.Maps.Count > 0)) throw new InvalidDataException(L.T("В пуле пока нет карт."));
        return pool;
    }
    static Chart Parse(JsonElement map, string slot, Dictionary<int,JsonElement> sets) {
        if (map.ValueKind != JsonValueKind.Object) {
            int.TryParse(map.ToString(), out var unresolved);
            return new Chart { Id = unresolved, Slot = slot, Song = L.T("Карта не найдена в osu!Collector") };
        }
        int sid = Number(map,"beatmapset_id");
        if (!map.TryGetProperty("beatmapset",out var set) || set.ValueKind != JsonValueKind.Object) sets?.TryGetValue(sid,out set);
        if (sid == 0) sid = Number(set,"id");
        return new Chart { Id = Number(map,"id"), Set = sid, Slot = slot,
            Song = set.ValueKind != JsonValueKind.Object ? "Beatmap " + Number(map,"id") : Field(set,"artist") + " — " + Field(set,"title"),
            Difficulty = Field(map,"version"), Stars = Decimal(map,"difficulty_rating"), CS = Decimal(map,"cs"),
            AR = Decimal(map,"ar"), OD = Decimal(map,"accuracy"), HP = Decimal(map,"drain"), BPM = Decimal(map,"bpm"),
            Length = Decimal(map,"hit_length"), Checksum = Field(map,"checksum"), Creator = Field(set,"creator"),
            Mode = Field(map,"mode"), Status = Field(map,"status") };
    }
    internal static Pool CollectionData(JsonElement data, JsonElement all) {
        var pool = new Pool { Name = Field(data,"name"), Description = Field(data,"description") };
        if (data.TryGetProperty("uploader",out var uploader)) pool.Author = Field(uploader,"username");
        var sets = Items(all,"beatmapsets",InputPolicy.MapLimit).ToDictionary(x => Number(x,"id"));
        var stage = new Stage { Name = L.T("Все карты") };
        foreach (var m in Items(all,"beatmaps",InputPolicy.MapLimit)) stage.Maps.Add(Parse(m,"",sets));
        int expected = Number(data,"beatmapCount");
        if (expected > InputPolicy.MapLimit || expected > stage.Maps.Count + Number(data,"unsubmittedBeatmapCount"))
            throw new InvalidDataException(UiText.Pick("Источник вернул неполный список. Обнови коллекцию и повтори.", "Source returned an incomplete collection. Reload and retry."));
        pool.Stages.Add(stage);
        return pool;
    }
    internal static bool TrySource(string link, out string kind, out string id) {
        kind = id = "";
        if (!Uri.TryCreate(link?.Trim(),UriKind.Absolute,out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            (uri.Host != "osucollector.com" && uri.Host != "www.osucollector.com"))
            return false;
        var match = Regex.Match(uri.AbsolutePath,@"^/(tournaments|collections)/([0-9]{1,12})(?:/|$)");
        if (!match.Success) return false;
        kind = match.Groups[1].Value; id = match.Groups[2].Value;
        return true;
    }
    public static async Task<Pool> Load(string link, System.Threading.CancellationToken token = default) {
        if (!TrySource(link, out string kind, out string id)) throw new IOException(L.T("Вставь HTTPS-ссылку на osu!Collector."));
        string url = "https://osucollector.com/api/" + kind + "/" + id;
        bool tournament = kind == "tournaments";
        using var metadata = await CollectorCache.Get(http, url + (tournament ? "" : "?withBeatmapsets=false"), token).ConfigureAwait(false);
        Pool pool;
        if (tournament) pool = TournamentData(metadata.RootElement);
        else {
            if (Number(metadata.RootElement,"beatmapCount") > InputPolicy.MapLimit) throw new InvalidDataException("Collection exceeds 50,000 difficulties.");
            using var all = await CollectorCache.Get(http, url + "/beatmapsv3?perPage=50000", token).ConfigureAwait(false);
            pool = CollectionData(metadata.RootElement,all.RootElement);
        }
        pool.Source = new Uri(link.Trim()).GetLeftPart(UriPartial.Path);
        if (!pool.Stages.Any(s => s.Maps.Count != 0)) throw new InvalidDataException(L.T("В пуле пока нет карт."));
        return pool;
    }
    public static Dictionary<int,string> Inspect(string path,IEnumerable<int> required, System.Threading.CancellationToken token = default, bool verifyAssets = false) {
        var found = new Dictionary<int,string>();
        if (new FileInfo(path).Length > InputPolicy.ArchiveBytes) throw new InvalidDataException("Archive too large.");
        using(var zip = InputPolicy.OpenArchive(path))
        using(var md5 = MD5.Create()) {
            InputPolicy.Archive(zip);
            foreach(var file in zip.Entries) {
                token.ThrowIfCancellationRequested();
                if (!file.Name.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)) {
                    if (verifyAssets && file.Name.Length > 0) InputPolicy.CopyEntry(file, Stream.Null, token);
                    continue;
                }

                using(var bytes = new MemoryStream()) {
                    InputPolicy.CopyEntry(file, bytes, token);
                    byte[] raw = bytes.ToArray();
                    int id = LocalInventory.Id(raw);
                    if(id > 0)
                        if (!found.TryAdd(id, Convert.ToHexString(md5.ComputeHash(raw)).ToLowerInvariant())) throw new InvalidDataException("Duplicate difficulty ID.");
                }
            }
        }
        if(required.Any(id=>!found.ContainsKey(id))) throw new IOException(L.T("В архиве отсутствует нужная сложность."));
        return found;
    }

}

class Stable {
    public static void Closed() {
        var clients = Process.GetProcessesByName("osu!");
        foreach (var process in clients) process.Dispose();
        if(clients.Length != 0) throw new IOException(L.T("Закрой osu!stable и повтори установку."));
    }
    public static string Songs(string root) {
        if(!File.Exists(Path.Combine(root,"osu!.exe"))) throw new IOException(L.T("Выбери папку с osu!.exe."));
        string songs = "Songs";
        string cfg = Path.Combine(root,"osu!." + Environment.UserName + ".cfg");
        if(File.Exists(cfg)) foreach(string line in File.ReadLines(cfg)) {
            var m = Regex.Match(line,@"^\s*BeatmapDirectory\s*=\s*(.+?)\s*$",RegexOptions.IgnoreCase);
            if(m.Success) songs = m.Groups[1].Value;
        }
        return Path.GetFullPath(Path.Combine(root,songs));
    }
    static string Str(BinaryReader r) {
        int tag = r.ReadByte();
        if(tag == 0) return "";
        if(tag != 11) throw new InvalidDataException(L.T("Неизвестный формат collection.db."));
        return r.ReadString();
    }
    static void Str(BinaryWriter w,string s) { w.Write((byte)(s.Length == 0 ? 0 : 11)); if(s.Length != 0) w.Write(s); }
    static int Count(BinaryReader r) {
        int n = r.ReadInt32();
        if(n < 0 || n > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException(L.T("Повреждён collection.db."));
        return n;
    }
    public static void Merge(string root,string name,IEnumerable<string> hashes) {
        CollectionStore.Mutate(root,AppSettings.Current.BackupCount,doc=>CollectionStore.Add(doc,name,hashes));
    }
}

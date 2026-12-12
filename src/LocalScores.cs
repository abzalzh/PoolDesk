using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using static DeskUI;

// https://github.com/ppy/osu/wiki/Legacy-database-file-structure#scoresdb
// Only the scores.db layout with a 64-bit online ID and no replay payload is accepted.
internal sealed class LocalScores
{
    internal sealed record Result(string Player, PracticeSlot Slot, Attempt Attempt);
    internal readonly List<Result> Results = new();
    internal int Unsupported, Duplicates, Ambiguous, WithoutHash;
    internal int Version;
    const uint ScoreV2 = 1u << 29, TargetPractice = 1u << 23;
    static readonly (uint bit, string code)[] Mods = {
        (1, "NF"), (2, "EZ"), (4, "TD"), (8, "HD"), (16, "HR"), (32, "SD"),
        (64, "DT"), (256, "HT"), (512, "NC"), (1024, "FL"), (4096, "SO"), (16384, "PF")
    };
    static readonly uint supported = Mods.Aggregate(ScoreV2, (bits, mod) => bits | mod.bit);
    static readonly UTF8Encoding utf8 = new(false, true);

    internal static LocalScores Preview(string game, TrainingProject project, CancellationToken token)
    {
        const int limit = 256 * 1024 * 1024;
        using var source = new FileStream(Path.Combine(game, "scores.db"), FileMode.Open, FileAccess.Read, FileShare.Read);
        if (source.Length > limit) throw new InvalidDataException(T("scores.db больше 256 МиБ.", "scores.db exceeds 256 MiB."));
        Directory.CreateDirectory(AppPaths.Root);
        string copy = Path.Combine(AppPaths.Root, "scores-" + Guid.NewGuid().ToString("N") + ".tmp");
        using var temp = new FileStream(copy, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536,
            FileOptions.DeleteOnClose | FileOptions.SequentialScan);
        byte[] block = new byte[65536];
        int n;
        while ((n = source.Read(block)) != 0)
        {
            token.ThrowIfCancellationRequested();
            temp.Write(block, 0, n);
        }
        source.Dispose();
        temp.Position = 0;
        using var reader = new BinaryReader(temp, utf8);
        return Parse(reader, project, token);
    }

    internal static bool IsHash(string s) => s?.Length == 32 && s.All(char.IsAsciiHexDigit);
    static InvalidDataException Corrupt() => new(T("Структура scores.db не распознана. Импорт остановлен.", "Unrecognised scores.db layout. Import stopped."));
    static bool DateVersion(int version) => version is >= 20140721 and <= 20261212 &&
        DateOnly.TryParseExact(version.ToString(CultureInfo.InvariantCulture), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    static string ReadText(BinaryReader r)
    {
        byte marker = r.ReadByte();
        if (marker == 0) return "";
        if (marker != 11) throw Corrupt();
        int length = r.Read7BitEncodedInt();
        if (length < 0 || length > 4096 || length > r.BaseStream.Length - r.BaseStream.Position) throw Corrupt();
        return utf8.GetString(r.ReadBytes(length));
    }

    static LocalScores Parse(BinaryReader r, TrainingProject project, CancellationToken token)
    {
        var preview = new LocalScores { Version = r.ReadInt32() };
        if (preview.Version < 20191106 || !DateVersion(preview.Version))
            throw new InvalidDataException(T("Неподдерживаемая версия scores.db — ", "Unsupported scores.db version — ") + preview.Version);
        var active = project.Slots.Where(s => !s.Archived && s.Ruleset == "osu").ToList();
        preview.WithoutHash = active.Count(s => !IsHash(s.Checksum));
        var slots = active.Where(s => IsHash(s.Checksum)).ToLookup(s => s.Checksum, StringComparer.OrdinalIgnoreCase);
        var seen = project.Attempts.Where(a => a.Origin == "scores.db").Select(a => a.ExternalId).ToHashSet();
        int maps = r.ReadInt32(), remaining = 2_000_000;
        if (maps < 0 || maps > 500000) throw Corrupt();
        for (int i = 0; i < maps; i++)
        {
            token.ThrowIfCancellationRequested();
            string hash = ReadText(r);
            int count = r.ReadInt32();
            if (!IsHash(hash) || count < 0 || count > remaining) throw Corrupt();
            remaining -= count;
            var matches = slots[hash];
            var slot = matches.FirstOrDefault();
            bool ambiguous = matches.Skip(1).Any();
            for (int j = 0; j < count; j++)
            {
                token.ThrowIfCancellationRequested();
                byte mode = r.ReadByte();
                int build = r.ReadInt32();
                string scoreHash = ReadText(r), player = ReadText(r);
                ReadText(r); // replay hash
                int n300 = r.ReadUInt16(), n100 = r.ReadUInt16(), n50 = r.ReadUInt16();
                r.ReadUInt16(); r.ReadUInt16(); // geki, katu
                int misses = r.ReadUInt16();
                long score = r.ReadUInt32();
                int combo = r.ReadUInt16();
                if (r.ReadByte() > 1) throw Corrupt();
                uint bits = r.ReadUInt32();
                if (ReadText(r).Length != 0) throw Corrupt();
                long ticks = r.ReadInt64();
                if (r.ReadInt32() != -1) throw Corrupt();
                r.ReadInt64(); // online ID is not a local score identity
                if ((bits & TargetPractice) != 0) r.ReadDouble();
                if (slot == null) continue;
                if (ambiguous) { preview.Ambiguous++; continue; }
                int hits = n300 + n100 + n50 + misses;
                if (mode != 0 || !DateVersion(build) || !string.Equals(hash, scoreHash, StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(player) || player.Length > 128 || player.Any(char.IsControl)
                    || hits == 0 || ticks <= 0 || ticks > DateTime.MaxValue.Ticks || (bits & ~supported) != 0
                    || (bits & 18) == 18 || (bits & 256) != 0 && (bits & (64 | 512)) != 0)
                {
                    preview.Unsupported++;
                    continue;
                }
                if ((bits & 512) != 0) bits &= ~64u;
                if ((bits & 16384) != 0) bits &= ~32u;
                string mods = string.Concat(Mods.Where(m => (bits & m.bit) != 0).Select(m => m.code));
                string key = FormattableString.Invariant($"{hash.ToLowerInvariant()}|{player}|{ticks}|{bits}|{n300}|{n100}|{n50}|{misses}|{score}|{combo}");
                string id = Convert.ToHexString(SHA256.HashData(utf8.GetBytes(key)));
                if (!seen.Add(id)) { preview.Duplicates++; continue; }
                if (preview.Results.Count >= 50000) throw new InvalidDataException(T("Слишком много результатов для предпросмотра.", "Too many results to preview."));
                var attempt = new Attempt {
                    Origin = "scores.db", ExternalId = id, SlotId = slot.Id, Ruleset = "osu", SourcePlayer = player,
                    Scoring = (bits & ScoreV2) != 0 ? "Stable ScoreV2" : "Stable ScoreV1",
                    Time = new DateTimeOffset(ticks, TimeSpan.Zero), Mods = mods.Length == 0 ? "NM" : mods,
                    Accuracy = (300m * n300 + 100m * n100 + 50m * n50) / (3m * hits),
                    Score = score, Misses = misses, Combo = combo
                };
                preview.Results.Add(new Result(player, slot, attempt));
            }
        }
        if (r.BaseStream.Position != r.BaseStream.Length) throw Corrupt();
        return preview;
    }
}

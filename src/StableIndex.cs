using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.IO.Compression;
using System.Security.Cryptography;
using static DeskUI;

// osu!stable's saved index is distinct from both Songs and collection.db.
// Unknown versions, a concurrent writer and truncated files are never an empty index.
internal static class StableIndex
{
    internal static HashSet<string> Read(string root, CancellationToken token = default)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(root, "osu!.db"), FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.SequentialScan);
            return Parse(stream, token);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException or OverflowException)
        { return null; }
    }

    internal static HashSet<string> Parse(Stream stream, CancellationToken token)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, true);
        byte[] buffer = new byte[4096];
        void Skip(int n)
        {
            if (n < 0 || n > 32 * 1024 * 1024) throw new InvalidDataException();
            while (n > 0)
            {
                int bytes = Math.Min(n, buffer.Length);
                stream.ReadExactly(buffer.AsSpan(0, bytes));
                n -= bytes;
            }
        }
        int Length() => r.ReadByte() switch { 0 => 0, 11 => r.Read7BitEncodedInt(), _ => throw new InvalidDataException() };
        int Count(int limit)
        {
            int n = r.ReadInt32();
            return n >= 0 && n <= limit ? n : throw new InvalidDataException();
        }
        int version = r.ReadInt32();
        if (version is < 20191106 or > 20261213 || !DateOnly.TryParseExact(
            version.ToString(System.Globalization.CultureInfo.InvariantCulture),"yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out _)) throw new InvalidDataException();
        Skip(13); Skip(Length());
        int count = Count(2000000);
        var index = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            for (int j = 0; j < 7; j++) Skip(Length());
            int len = Length();
            if (len == 32)
            {
                Skip(32);
                string hash = Encoding.ASCII.GetString(buffer, 0, 32);
                if (!hash.All(Uri.IsHexDigit)) throw new InvalidDataException();
                index.Add(hash);
            }
            else if (len != 0) throw new InvalidDataException();
            Skip(Length()); Skip(39);
            for (int mode = 0; mode < 4; mode++)
            {
                int pairs = Count(65536);
                for (int p = 0; p < pairs; p++)
                {
                    if (r.ReadByte() != 8) throw new InvalidDataException();
                    Skip(4);
                    Skip(r.ReadByte() switch { 12 => 4, 13 => 8, _ => throw new InvalidDataException() });
                }
            }
            Skip(12); Skip(Count(1000000) * 17);
            Skip(23); Skip(Length()); Skip(Length()); Skip(2); Skip(Length());
            Skip(10); Skip(Length()); Skip(18);
        }
        Skip(4);
        if (stream.ReadByte() != -1) throw new InvalidDataException();
        return index;
    }

    // Only make import copies of unchanged, recorded files. Never touch a user's own map folder.
    internal static int Export(string root, string songs, IEnumerable<string> requested, IEnumerable<InstallReceipt> history, string destination)
    {
        var index = Read(root) ?? throw new InvalidDataException(T("Не удалось прочитать индекс игры.", "Game index unavailable."));
        var pending = requested.Except(index, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folders = history.Where(r => !r.Undone && string.Equals(r.Root, root, StringComparison.OrdinalIgnoreCase))
            .SelectMany(r => r.Folders).DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase);
        int count = 0;
        foreach (var folder in folders)
        {
            if (pending.Count == 0) break;
            if (!folder.Hashes.Any(pending.Contains) || !Directory.Exists(folder.Path)) continue;
            InstallHistory.VerifyOwned(folder, songs);
            string set = Path.GetFileName(folder.Path).Split('-')[1];
            Directory.CreateDirectory(destination);
            string file = Path.Combine(destination, set + "-" + Guid.NewGuid().ToString("N")[..8] + ".osz");
            var included = new List<string>();
            try
            {
                using (var archive = ZipFile.Open(file + ".part", ZipArchiveMode.Create))
                    foreach (var item in folder.Files)
                    {
                        using var input = File.OpenRead(Path.Combine(folder.Path, item.Relative));
                        if (Convert.ToHexString(SHA256.HashData(input)) != item.Sha256) throw new IOException();
                        input.Position = 0;
                        if (item.Relative.EndsWith(".osu", StringComparison.OrdinalIgnoreCase))
                        {
                            string hash = Convert.ToHexString(MD5.HashData(input));
                            if (!pending.Contains(hash)) continue;
                            included.Add(hash);
                            input.Position = 0;
                        }
                        using var output = archive.CreateEntry(item.Relative.Replace('\\','/'), CompressionLevel.Fastest).Open();
                        input.CopyTo(output);
                    }
                if (included.Count == 0) continue;
                using (var zip = InputPolicy.OpenArchive(file + ".part")) InputPolicy.Archive(zip);
                File.Move(file + ".part", file);
                pending.ExceptWith(included);
                count += included.Count;
            }
            finally { if (File.Exists(file + ".part")) File.Delete(file + ".part"); }
        }
        return count;
    }
}

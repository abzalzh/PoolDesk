using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal static class InputPolicy
{
    internal const int JsonLimit = 24 * 1024 * 1024;
    internal const int MapLimit = 50000;
    internal const int DifficultyBytes = 8 * 1024 * 1024;
    internal const long ArchiveBytes = 2L * 1024 * 1024 * 1024;

    internal static async Task<JsonDocument> Json(HttpClient client, string url, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        string media = response.Content.Headers.ContentType?.MediaType;
        if (media != "application/json" && !(media?.EndsWith("+json", StringComparison.OrdinalIgnoreCase) ?? false))
            throw new InvalidDataException("Expected a JSON response.");
        if (response.Content.Headers.ContentLength > JsonLimit) throw new InvalidDataException("Source exceeds 24 MiB.");
        using var input = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[65536];
        int count;
        while ((count = await input.ReadAsync(chunk, deadline.Token).ConfigureAwait(false)) != 0)
        {
            if (buffer.Length + count > JsonLimit) throw new InvalidDataException("Source exceeds 24 MiB.");
            buffer.Write(chunk, 0, count);
        }
        buffer.Position = 0;
        return JsonDocument.Parse(buffer, new JsonDocumentOptions { MaxDepth = 32 });
    }

    internal static ZipArchive OpenArchive(string path)
    {
        var stream = File.OpenRead(path);
        try
        {
            if (stream.Length < 22 || stream.Length > ArchiveBytes) throw new InvalidDataException("Invalid archive size.");
            int length = (int)Math.Min(65557, stream.Length);
            byte[] tail = new byte[length]; stream.Position = stream.Length - length; stream.ReadExactly(tail);
            int i = length - 22;
            while (i >= 0 && BitConverter.ToUInt32(tail, i) != 0x06054b50) i--;
            if (i < 0 || i + 22 + BitConverter.ToUInt16(tail, i + 20) != length || BitConverter.ToUInt32(tail, i + 4) != 0)
                throw new InvalidDataException("Invalid or split archive.");
            int count = BitConverter.ToUInt16(tail, i + 10);
            uint bytes = BitConverter.ToUInt32(tail, i + 12), offset = BitConverter.ToUInt32(tail, i + 16);
            if (count != BitConverter.ToUInt16(tail, i + 8) || count > 20000 || bytes > 16 * 1024 * 1024 || (long)offset + bytes != stream.Length - length + i)
                throw new InvalidDataException("Archive directory exceeds supported limits.");
            stream.Position = offset; Span<byte> header = stackalloc byte[46];
            for (int n = 0; n < count; n++)
            {
                stream.ReadExactly(header);
                if (BitConverter.ToUInt32(header) != 0x02014b50) throw new InvalidDataException("Invalid archive directory.");
                stream.Position += BitConverter.ToUInt16(header[28..]) + BitConverter.ToUInt16(header[30..]) + BitConverter.ToUInt16(header[32..]);
                if (stream.Position > (long)offset + bytes) throw new InvalidDataException("Invalid directory length.");
            }
            if (stream.Position != (long)offset + bytes) throw new InvalidDataException("Invalid archive entry count.");
            stream.Position = 0; return new ZipArchive(stream, ZipArchiveMode.Read, false);
        }
        catch { stream.Dispose(); throw; }
    }
    internal static void Archive(ZipArchive archive)
    {
        if (archive.Entries.Count > 20000) throw new InvalidDataException("Archive has too many files.");
        long total = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            string path = entry.FullName.Replace('\\', '/').TrimEnd('/');
            var parts = path.Split('/');
            if (parts.Any(p => p.Length == 0 || p.EndsWith(' ') || p.EndsWith('.') || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                System.Text.RegularExpressions.Regex.IsMatch(p, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) ||
                ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 || !seen.Add(path))
                throw new InvalidDataException("Unsafe or duplicate archive entry.");
            if (entry.Length > ArchiveBytes - total || path.EndsWith(".osu", StringComparison.OrdinalIgnoreCase) && entry.Length > DifficultyBytes)
                throw new InvalidDataException("Archive exceeds extraction limits.");
            total += entry.Length;
        }
    }

    // ZIP uses the reflected IEEE CRC-32 polynomial for the uncompressed bytes.
    static readonly uint[] crcTable = Enumerable.Range(0,256).Select(n => {
        uint value = (uint)n;
        for (int i = 0; i < 8; i++) value = (value >> 1) ^ ((value & 1) == 0 ? 0u : 0xedb88320u);
        return value;
    }).ToArray();

    internal static void CopyEntry(ZipArchiveEntry entry, Stream target, CancellationToken token = default)
    {
        using var input = entry.Open();
        byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            long remaining = entry.Length;
            uint crc = uint.MaxValue;
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                token.ThrowIfCancellationRequested();
                if (count > remaining) throw new InvalidDataException("Archive entry length mismatch.");
                for (int i = 0; i < count; i++)
                    crc = (crc >> 8) ^ crcTable[(crc ^ buffer[i]) & 255];
                target.Write(buffer, 0, count);
                remaining -= count;
            }
            if (remaining != 0) throw new InvalidDataException("Incomplete archive entry.");
            if (~crc != entry.Crc32)
                throw new InvalidDataException(UiText.Pick("Повреждён архив карты. Не совпадает CRC-32.", "Damaged archive. CRC-32 mismatch."));
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    internal static byte[] ReadFile(string path, int limit)
    {
        using var file = File.OpenRead(path);
        if (file.Length > limit) throw new InvalidDataException("File exceeds the supported size.");
        byte[] data = new byte[(int)file.Length];
        file.ReadExactly(data);
        return data;
    }
}

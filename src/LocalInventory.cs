using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

internal enum MapState
{
    Unchecked, InstalledExact, InstalledById, ArchiveOnly, DifferentVersion, Missing, Unresolved,
    // Names used by the original stage-report API.
    Verified = InstalledExact, IdOnly = InstalledById, Archive = ArchiveOnly, Different = DifferentVersion
}

internal readonly record struct MapMatch(MapState State, LocalMap File = null)
{
    internal bool Installed => State is MapState.InstalledExact or MapState.InstalledById;
    internal string Caption => State switch
    {
        MapState.InstalledExact => UiText.Pick("MD5 совпадает", "MD5 match"),
        MapState.InstalledById => UiText.Pick("Только ID", "ID only"),
        MapState.ArchiveOnly => UiText.Pick("Только .osz", "Archive only"),
        MapState.DifferentVersion => UiText.Pick("Другая версия", "Other version"),
        MapState.Missing => UiText.Pick("Нет в Songs", "Missing"),
        MapState.Unresolved => UiText.Pick("Нет данных", "Unresolved"),
        _ => UiText.Pick("Не проверено", "Unchecked")
    };
}

class LocalMap {
    internal bool IsArchive => Path.EndsWith(".osz", StringComparison.OrdinalIgnoreCase);
    public int Id; public string Hash=""; public string Path=""; public long Length; public long Ticks; }
class LocalInventory {
    internal List<LocalMap> Maps=new List<LocalMap>();
    ILookup<int,LocalMap> byId;
    internal static MapMatch Resolve(Chart map, ILookup<int, LocalMap> files)
    {
        if (map?.Available != true) return new(MapState.Unresolved);
        if (files == null) return new(MapState.Unchecked);
        LocalMap archive = null;
        bool any = false, hasHash = !string.IsNullOrEmpty(map.Checksum);
        foreach (var copy in files[map.Id])
        {
            any = true;
            if (hasHash && !string.Equals(map.Checksum, copy.Hash, StringComparison.OrdinalIgnoreCase)) continue;
            if (!copy.IsArchive) return new(hasHash ? MapState.InstalledExact : MapState.InstalledById, copy);
            archive ??= copy;
        }
        if (archive != null) return new(MapState.ArchiveOnly, archive);
        return new(any ? MapState.DifferentVersion : MapState.Missing);
    }

    internal MapMatch Match(Chart map) => Resolve(map, byId ??= Maps.ToLookup(m => m.Id));
    // Raw lookup includes archives. Only Match(...).Installed permits skipping an import.
    internal LocalMap Exact(Chart map) => Match(map).File;
    internal bool Different(Chart map) => Match(map).State == MapState.DifferentVersion;

    internal static bool StillInstalled(LocalMap copy, Chart requested)
    {
        if (copy == null || copy.IsArchive) return false;
        try
        {
            byte[] data = InputPolicy.ReadFile(copy.Path, InputPolicy.DifficultyBytes);
            return Id(data) == requested.Id && string.Equals(copy.Hash, Md5(data), StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrEmpty(requested.Checksum) || copy.Hash.Equals(requested.Checksum, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    internal static string Md5(byte[] data) { return Convert.ToHexString(MD5.HashData(data)).ToLowerInvariant(); }
    internal static int Id(byte[] data)
    {
        string text = Encoding.UTF8.GetString(data);
        if (!text.AsSpan().TrimStart('\uFEFF').TrimStart().StartsWith("osu file format v", StringComparison.OrdinalIgnoreCase)
            || !text.Contains("[HitObjects]", StringComparison.OrdinalIgnoreCase)) return 0;
        var match = Regex.Match(text, @"(?m)^BeatmapID\s*:\s*(\d+)\s*$");
        return int.TryParse(match.Groups[1].Value, out int id) ? id : 0;
    }
    internal static LocalInventory Scan(string songs,CancellationToken token,Action<string> log) {
        var inventory=new LocalInventory(); if(!Directory.Exists(songs)) return inventory;
        string cache=Path.Combine(AppPaths.Root,"index-v2-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(songs).ToUpperInvariant()))).Substring(0,12)+".json");
        List<LocalMap> saved; try { saved=AppPaths.Load<List<LocalMap>>(cache); } catch { saved=new List<LocalMap>(); }
        var byPath=saved.Where(x => x?.Path != null && x.Hash?.Length == 32 && x.Id > 0).GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        var options=new EnumerationOptions { RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint };
        foreach(var file in new DirectoryInfo(songs).EnumerateFiles("*",options)) {
            string path = file.FullName;
            token.ThrowIfCancellationRequested();
            string ext=Path.GetExtension(path);
            if(!ext.Equals(".osu",StringComparison.OrdinalIgnoreCase) && !ext.Equals(".osz",StringComparison.OrdinalIgnoreCase)) continue;
            if(path.Contains(".pooldesk-staging",StringComparison.OrdinalIgnoreCase) || path.Contains(".staging"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) continue;
            try {
                if(ext.Equals(".osz",StringComparison.OrdinalIgnoreCase)) {
                    foreach(var pair in Pool.Inspect(path,Array.Empty<int>(),token)) inventory.Maps.Add(new LocalMap{Id=pair.Key,Hash=pair.Value,Path=path,Length=file.Length,Ticks=file.LastWriteTimeUtc.Ticks});
                } else {
                    if(file.Length>8*1024*1024) continue;
                    LocalMap old;
                    if(byPath.TryGetValue(path,out old) && old.Length==file.Length && old.Ticks==file.LastWriteTimeUtc.Ticks) inventory.Maps.Add(old);
                    else { byte[] data=InputPolicy.ReadFile(path, InputPolicy.DifficultyBytes); int id=Id(data); if(id>0) inventory.Maps.Add(new LocalMap{Id=id,Hash=Md5(data),Path=path,Length=file.Length,Ticks=file.LastWriteTimeUtc.Ticks}); }
                }
            } catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException) { log("INDEX "+path+" "+ex.Message); }
        }
        token.ThrowIfCancellationRequested();
        // The cache is optional. Keep a usable scan when it cannot be written.
        if (!inventory.Maps.Where(m => !m.IsArchive).SequenceEqual(saved)) {
            try { AppPaths.Save(cache,inventory.Maps.Where(x=>!x.IsArchive).ToList()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log("CACHE "+ex.Message); }
        }
        inventory.byId = inventory.Maps.ToLookup(m => m.Id);
        return inventory;
    }
}

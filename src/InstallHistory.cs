using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;

class OwnedFile { public string Relative=""; public string Sha256=""; }
class OwnedFolder { public string Path=""; public List<OwnedFile> Files=new List<OwnedFile>(); public List<string> Hashes=new List<string>(); }
class InstallReceipt {
    public string Id=Guid.NewGuid().ToString("N"); public DateTime Date=DateTime.UtcNow;
    public string Pool="",Stage="",Source="",Root="",Songs="",Collection="",State="Running",Log="";
    public string JobId="";
    public PoolSnapshot Snapshot;
    public List<string> RemovedHashes = new();
    public List<int> RemovedPositions = new();
    public List<int> FailedSets=new();
    public bool CollectionCreated,CollectionCommitted,Undone;
    public string CollectionBefore="",CollectionAfter="";
    public List<string> AddedHashes=new List<string>(),Hashes=new List<string>();
    public List<string> Errors=new List<string>();
    public List<string> Staging=new();
    public List<OwnedFolder> Folders=new List<OwnedFolder>();
    public int Completed,Skipped,Failed;
    public int Requested, BeforeCount, AfterCount, WithoutChecksum, LocalAdded, Downloads;
    public bool IndexKnown;
    public DateTime? IndexCheckedAt;
    internal InstallReceipt Recheck()
    {
        if (!Guid.TryParseExact(Id, "N", out _) || string.IsNullOrEmpty(Root))
            throw new InvalidOperationException();
        var index = StableIndex.Read(Root);
        if (index == null) throw new IOException(UiText.Pick(
            "Не удалось прочитать osu!.db. Закрой osu!stable после импорта и повтори проверку.",
            "Could not read osu!.db. Close osu!stable after importing and check again."));
        var saved = AppPaths.Load<InstallReceipt>(FilePath);
        if (saved.Id != Id || saved.JobId != JobId || saved.Root != Root || saved.Undone ||
            saved.State is not ("Completed" or "AwaitingImport" or "Partial") || !saved.Hashes.SequenceEqual(Hashes))
            throw new InvalidOperationException(UiText.Pick("История изменилась. Открой отчёт заново.", "History changed. Reopen the report."));
        saved.IndexKnown = true;
        saved.PendingImport = saved.Hashes.Except(index, StringComparer.OrdinalIgnoreCase).ToList();
        saved.IndexCheckedAt = DateTime.UtcNow;
        if (saved.State != "Partial") saved.State = saved.PendingImport.Count > 0 ? "AwaitingImport" : "Completed";
        saved.Save();
        return saved;
    }
    public List<string> PendingImport = new();
    public Dictionary<string,string> ActualHashes = new();
    internal string Outcome => State == "Completed" && !string.IsNullOrEmpty(Root) && !IndexKnown
        ? UiText.Pick("Файлы проверены", "Files checked") : UiText.State(State);
    internal bool Applied => State is "Completed" or "AwaitingImport";
    internal string Summary => CollectionCommitted
        ? $"{Collection} · {BeforeCount} → {AfterCount} · +{AddedHashes.Count} · " +
          (IndexKnown ? $"osu! {Hashes.Count - PendingImport.Count}/{Hashes.Count}" : UiText.Pick("индекс osu! не проверен", "osu! index unchecked"))
        : UiText.Pick("Наборы обработаны", "Sets processed") + $" {Completed + Skipped} · " + UiText.Pick("Ошибки", "Errors") + $" {Failed}";
    internal string FilePath { get { return System.IO.Path.Combine(AppPaths.History,Id+".json"); } }
    internal void Save() { AppPaths.Save(FilePath,this); }
    public override string ToString() { return Date.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+" · "+Pool+" / "+Stage+" · "+UiText.State(State); }
}
static class InstallHistory {
    internal static List<InstallReceipt> ReadAll() {
        var result=new List<InstallReceipt>(); if(!Directory.Exists(AppPaths.History)) return result;
        foreach(string file in Directory.EnumerateFiles(AppPaths.History,"*.json")) {
            try {
                var entry = AppPaths.Load<InstallReceipt>(file);
                if (Guid.TryParseExact(entry.Id, "N", out _) && entry.Id == Path.GetFileNameWithoutExtension(file)
                    && entry.Hashes != null && entry.Folders != null && entry.AddedHashes != null && entry.RemovedHashes != null
                    && entry.PendingImport != null && entry.Errors != null && entry.Collection != null && entry.Root != null)
                {
                    if (entry.State == "Running" && !Jobs.IsPending(entry.JobId)) entry.State = "Interrupted";
                    result.Add(entry);
                }
            } catch (Exception ex) { CrashLog.Write(ex); }
        }
        return result.OrderByDescending(x=>x.Date).ToList();
    }
    internal static string Sha(string path) { using(var s=File.OpenRead(path)) return Convert.ToHexString(SHA256.HashData(s)); }
    internal static string DbSha(string root) { string file=System.IO.Path.Combine(root,"collection.db"); return File.Exists(file)?Sha(file):""; }
    internal static OwnedFolder Extract(string archive,string songs,int set,List<Chart> requested,InstallReceipt receipt,CancellationToken token,Action assertClosed=null,Dictionary<int,string> verified=null,bool includeVideo=true) {
        assertClosed=assertClosed??Stable.Closed;
        string name="PoolDesk-"+set+"-"+Guid.NewGuid().ToString("N");
        string final=System.IO.Path.Combine(songs,name);
        string sibling=Directory.GetParent(Path.GetFullPath(songs))?.FullName??songs;
        string stage=Path.Combine(sibling,".pooldesk-staging",name+".staging");
        lock(receipt){receipt.Staging.Add(stage);receipt.Save();}
        Directory.CreateDirectory(songs);
        var folder=new OwnedFolder{Path=final}; var wanted=new HashSet<int>(requested.Select(m=>m.Id));
        long total=0; var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try {
            assertClosed();
            string stagingRoot=Directory.CreateDirectory(Path.GetDirectoryName(stage)).FullName;
            if((File.GetAttributes(stagingRoot)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked staging directory.");
            Directory.CreateDirectory(stage);
            using(var zip=InputPolicy.OpenArchive(archive)) {
                InputPolicy.Archive(zip);
                foreach(var entry in zip.Entries) {
                    token.ThrowIfCancellationRequested();
                    string relative=entry.FullName.Replace('/',System.IO.Path.DirectorySeparatorChar);
                    if(string.IsNullOrEmpty(entry.Name) || (!includeVideo && DownloadQueue.VideoExtensions.Contains(Path.GetExtension(entry.Name)))) continue;
                    string dest=System.IO.Path.GetFullPath(System.IO.Path.Combine(stage,relative));
                    if(!AppPaths.Inside(dest,stage) || relative.Split(System.IO.Path.DirectorySeparatorChar).Any(x=>x==".."||x=="."||x.Contains(':')||x.TrimEnd(' ','.')!=x) || ((entry.ExternalAttributes>>16)&0xf000)==0xa000)
                        throw new InvalidDataException("Unsafe archive path: "+entry.FullName);
                    if(!seen.Add(dest)) throw new InvalidDataException("Duplicate archive path.");
                    total+=entry.Length; if(total>2L*1024*1024*1024) throw new InvalidDataException("Expanded archive exceeds 2 GiB.");
                    bool beatmap=relative.EndsWith(".osu",StringComparison.OrdinalIgnoreCase);
                    byte[] mapData=null;
                    if(beatmap) {
                        if(entry.Length>8*1024*1024) throw new InvalidDataException("Beatmap exceeds 8 MiB.");
                        using(var memory=new MemoryStream()) { InputPolicy.CopyEntry(entry,memory,token); mapData=memory.ToArray(); }
                        int mapId=LocalInventory.Id(mapData);
                        if(!wanted.Contains(mapId)) continue;
                        string actual=LocalInventory.Md5(mapData);
                        if((verified!=null&&(!verified.TryGetValue(mapId,out var knownHash)||actual!=knownHash)) || requested.Any(m=>m.Id==mapId && !string.IsNullOrEmpty(m.Checksum) && !actual.Equals(m.Checksum,StringComparison.OrdinalIgnoreCase)) || folder.Hashes.Contains(actual))
                            throw new InvalidDataException("Staged difficulty does not match the selection.");
                        folder.Hashes.Add(actual);
                    }
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest));
                    if(mapData!=null) File.WriteAllBytes(dest,mapData);
                    else using(var output=File.Create(dest)) InputPolicy.CopyEntry(entry,output,token);
                    folder.Files.Add(new OwnedFile{Relative=relative,Sha256=Sha(dest)});
                }
            }
            if(folder.Hashes.Count<requested.Select(x=>x.Id).Distinct().Count()) throw new InvalidDataException("Required difficulties are missing.");
            lock(receipt) { receipt.Folders.Add(folder); receipt.Save(); }
            assertClosed(); token.ThrowIfCancellationRequested(); Directory.Move(stage,final);
            return folder;
        } finally {
            if(Directory.Exists(stage) && AppPaths.Inside(stage,Path.Combine(sibling,".pooldesk-staging")) && Path.GetFileName(stage)==name+".staging") Directory.Delete(stage,true);
            lock(receipt){receipt.Staging.Remove(stage);receipt.Save();}
        }
    }
    internal static List<string> Undo(InstallReceipt receipt,bool deleteMaps,int backups,Action assertClosed=null) {
        assertClosed=assertClosed??Stable.Closed; assertClosed(); var warnings=new List<string>();
        if (receipt.Undone) return warnings;
        var others=ReadAll().Where(x=>x.Id!=receipt.Id&&!x.Undone&&String.Equals(x.Root,receipt.Root,StringComparison.OrdinalIgnoreCase)).ToList();
        var shared=new HashSet<string>(others.Where(x=>x.Collection==receipt.Collection).SelectMany(x=>x.Hashes),StringComparer.OrdinalIgnoreCase);
        bool pending= !receipt.CollectionCommitted && receipt.CollectionAfter!="";
        if(pending && DbSha(receipt.Root)!=receipt.CollectionAfter && DbSha(receipt.Root)!=receipt.CollectionBefore) throw new IOException("Interrupted transaction and collection.db changed. Restore the relevant backup manually; automatic removal was stopped.");
        if(!receipt.Undone && (receipt.CollectionCommitted || pending&&DbSha(receipt.Root)==receipt.CollectionAfter)) {
            CollectionStore.Mutate(receipt.Root,backups,doc=>{
                var actual=Convert.ToHexString(SHA256.HashData(CollectionStore.Write(doc)));
                if(actual!=receipt.CollectionAfter && (receipt.AddedHashes.Any()||receipt.RemovedHashes.Any()||receipt.CollectionCreated))
                    throw new IOException(UiText.Pick("После установки коллекции менялись. Откат остановлен. Проверь текущую коллекцию в менеджере.","Collections changed since installation. Rollback stopped. Inspect current membership in Collection Manager."));
                CollectionStore.RemoveAdded(doc,receipt.Collection,receipt.AddedHashes.Where(x=>!shared.Contains(x)),receipt.CollectionCreated);
                if (receipt.RemovedHashes.Count > 0)
                {
                    var entry = doc.Entries.Single(g => g.Name == receipt.Collection);
                    if (receipt.RemovedPositions?.Count != receipt.RemovedHashes.Count)
                        throw new InvalidDataException("Missing original positions in installation history.");
                    for (int i = 0; i < receipt.RemovedHashes.Count; i++)
                        entry.Hashes.Insert(receipt.RemovedPositions[i], receipt.RemovedHashes[i]);
                }
            },null,assertClosed);
        }
        // Pass ownership to surviving installs before marking this receipt removed.
        foreach(var hash in receipt.AddedHashes.Where(shared.Contains)) {
            var next=others.First(x=>x.Collection==receipt.Collection && x.Hashes.Contains(hash,StringComparer.OrdinalIgnoreCase));
            if(!next.AddedHashes.Contains(hash,StringComparer.OrdinalIgnoreCase)) next.AddedHashes.Add(hash);
            next.CollectionCreated |= receipt.CollectionCreated; next.Save();
        }
        foreach(var folder in receipt.Folders) {
            var next=others.FirstOrDefault(x=>folder.Hashes.Any(h=>x.Hashes.Contains(h,StringComparer.OrdinalIgnoreCase)));
            if(next!=null && !next.Folders.Any(x=>x.Path==folder.Path)) { next.Folders.Add(folder); next.Save(); }
        }
        receipt.Undone=true; receipt.State="Removed"; receipt.Save();
        if(deleteMaps) {
            if(!OsuLocator.Valid(receipt.Root)||!string.Equals(Path.GetFullPath(receipt.Songs),Stable.Songs(receipt.Root),StringComparison.OrdinalIgnoreCase))
                throw new IOException("Songs directory changed. Owned folders were preserved.");
            var needed=new HashSet<string>(others.SelectMany(x=>x.Hashes).Concat(CollectionStore.Load(receipt.Root).Entries.SelectMany(x=>x.Hashes)),StringComparer.OrdinalIgnoreCase);
            foreach(var folder in receipt.Folders) {
                try {
                    if(!Directory.Exists(folder.Path)) continue;
                    if(folder.Hashes.Any(needed.Contains)) { warnings.Add(UiText.Pick("Сохранены общие карты: ", "Shared maps kept: ")+folder.Path); continue; }
                    VerifyOwned(folder,receipt.Songs); assertClosed(); Directory.Delete(folder.Path,true);
                } catch(Exception ex) { warnings.Add(DeskUI.Problem(ex)); }
            }
        }
        return warnings;
    }
    internal static void VerifyOwned(OwnedFolder folder,string songs) {
        if(!string.Equals(Path.GetDirectoryName(Path.GetFullPath(folder.Path)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(songs)), StringComparison.OrdinalIgnoreCase)
            || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder.Path), @"^PoolDesk-[0-9]+-[a-fA-F0-9]{32}$")
            || !AppPaths.Inside(folder.Path,songs) || !System.IO.Path.GetFileName(folder.Path).StartsWith("PoolDesk-",StringComparison.Ordinal) || (File.GetAttributes(folder.Path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Folder is not owned by PoolDesk: "+folder.Path);
        var files=new List<string>(); var pending=new Stack<string>(); pending.Push(folder.Path);
        while(pending.Count>0) foreach(string entry in Directory.EnumerateFileSystemEntries(pending.Pop())) {
            var attrs=File.GetAttributes(entry);
            if((attrs&FileAttributes.ReparsePoint)!=0) throw new IOException("Linked directory preserved: "+folder.Path);
            if((attrs&FileAttributes.Directory)!=0) pending.Push(entry); else files.Add(entry);
        }
        if(folder.Files.Count == 0 || folder.Files.Select(f => f.Relative).Distinct(StringComparer.OrdinalIgnoreCase).Count() != folder.Files.Count || files.Count!=folder.Files.Count || folder.Files.Any(x=>!AppPaths.Inside(System.IO.Path.Combine(folder.Path,x.Relative),folder.Path)||!File.Exists(System.IO.Path.Combine(folder.Path,x.Relative))||Sha(System.IO.Path.Combine(folder.Path,x.Relative))!=x.Sha256))
            throw new IOException("Modified folder preserved: "+folder.Path);
    }
}

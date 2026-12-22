using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;

class CollectionEntry { public string Name=""; public List<string> Hashes=new List<string>(); }
class CollectionDocument { public int Version=20191106; public List<CollectionEntry> Entries=new List<CollectionEntry>(); }
class CollectionChange { public bool Created; public List<string> Added=new List<string>(); }
static class CollectionStore {
    internal static CollectionDocument Read(byte[] bytes) {
        if(bytes.Length>128*1024*1024) throw new InvalidDataException("collection.db exceeds 128 MiB.");
        using(var stream=new MemoryStream(bytes)) using(var r=new BinaryReader(stream,Encoding.UTF8)) {
            var doc=new CollectionDocument { Version=r.ReadInt32() }; int count=Count(r);
            for(int i=0;i<count;i++) {
                var group=new CollectionEntry { Name=Text(r) }; int length=Count(r);
                for(int j=0;j<length;j++) group.Hashes.Add(Text(r)); doc.Entries.Add(group);
            }
            if(stream.Position!=stream.Length) throw new InvalidDataException("Unexpected trailing collection.db data.");
            return doc;
        }
    }
    static int Count(BinaryReader r) {
        int n=r.ReadInt32(); if(n<0 || n>1000000 || n>r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException("Invalid collection count."); return n;
    }
    static string Text(BinaryReader r) {
        byte marker=r.ReadByte(); if(marker==0) return ""; if(marker!=11) throw new InvalidDataException("Invalid string marker.");
        uint size=0; int shift=0;
        while(true) { byte b=r.ReadByte(); if(shift>=28 && (b&0xf0)!=0) throw new InvalidDataException("Invalid string length."); size|=(uint)(b&127)<<shift; if((b&128)==0) break; shift+=7; if(shift>28) throw new InvalidDataException("Invalid string length."); }
        if(size>1024*1024 || size>r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException("Truncated collection string.");
        return new UTF8Encoding(false,true).GetString(r.ReadBytes((int)size));
    }
    internal static byte[] Write(CollectionDocument doc) {
        using(var stream=new MemoryStream()) {
            using(var w=new BinaryWriter(stream,Encoding.UTF8,true)) {
                w.Write(doc.Version); w.Write(doc.Entries.Count);
                foreach(var group in doc.Entries) { Put(w,group.Name); w.Write(group.Hashes.Count); foreach(var hash in group.Hashes) Put(w,hash); }
            }
            return stream.ToArray();
        }
    }
    static void Put(BinaryWriter w,string value) { w.Write((byte)(value.Length==0 ? 0 : 11)); if(value.Length>0) w.Write(value); }
    internal static CollectionDocument Load(string root) { string path=Path.Combine(root,"collection.db"); return File.Exists(path) ? Read(InputPolicy.ReadFile(path,128*1024*1024)) : new CollectionDocument(); }
    internal static CollectionEntry Target(CollectionDocument doc, string name)
    {
        string key = name.Trim().Normalize();
        var candidates = doc.Entries.Where(x => x.Name.Trim().Normalize().Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
        var exact = candidates.Where(x => x.Name == name).ToList();
        if (exact.Count == 1) return exact[0];
        if (candidates.Count != 0)
            throw new InvalidOperationException(UiText.Pick("Похожее или повторяющееся название. Выбери точное имя или переименуй дубликат в менеджере.", "Similar or duplicate name. Select the exact name or rename the duplicate in the manager."));
        return null;
    }
    internal static CollectionChange Add(CollectionDocument doc,string name,IEnumerable<string> hashes) {
        var change=new CollectionChange(); var group=Target(doc,name);
        if(group==null) { group=new CollectionEntry{Name=name}; doc.Entries.Add(group); change.Created=true; }
        var known=new HashSet<string>(group.Hashes,StringComparer.OrdinalIgnoreCase);
        foreach(string hash in hashes) if(known.Add(hash)) { group.Hashes.Add(hash); change.Added.Add(hash); }
        return change;
    }
    internal static void RemoveAdded(CollectionDocument doc,string name,IEnumerable<string> added,bool created) {
        var group=doc.Entries.FirstOrDefault(x=>x.Name==name); if(group==null) return;
        var remove=new HashSet<string>(added,StringComparer.OrdinalIgnoreCase); group.Hashes.RemoveAll(remove.Contains);
        if(created && group.Hashes.Count==0) doc.Entries.Remove(group);
    }
    internal static void Mutate(string root,int backupCount,Action<CollectionDocument> action,Action<CollectionDocument> beforeCommit=null,Action assertClosed=null) {
        assertClosed=assertClosed??Stable.Closed; assertClosed();
        string path=Path.Combine(root,"collection.db"); Directory.CreateDirectory(root);
        using(var guard=new FileStream(Path.Combine(root,"collection.db.pooldesk.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) {
            byte[] original=File.Exists(path) ? InputPolicy.ReadFile(path,128*1024*1024) : null;
            var doc=original==null ? new CollectionDocument() : Read(original); action(doc);
            byte[] bytes=Write(doc); Read(bytes);
            if(original!=null && original.SequenceEqual(bytes)) return;
            beforeCommit?.Invoke(doc);
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { stream.Write(bytes,0,bytes.Length); stream.Flush(true); }
                assertClosed();
                using var currentHandle=File.Exists(path)?new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete):null;
                byte[] current=null;
                if(currentHandle!=null){
                    if(currentHandle.Length>128*1024*1024) throw new InvalidDataException("collection.db exceeds 128 MiB.");
                    current=new byte[(int)currentHandle.Length];currentHandle.ReadExactly(current);
                }
                if((original==null)!=(current==null) || original!=null&&!original.SequenceEqual(current)) throw new IOException(UiText.Pick("Во время установки изменилась collection.db. Файл не заменён.", "collection.db changed during installation. No replacement was performed."));
                if(original==null) File.Move(temp,path);
                else {
                    string backup=path+".pooldesk."+DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff")+".bak";
                    File.Replace(temp,path,backup);
                    if(!InputPolicy.ReadFile(backup,128*1024*1024).SequenceEqual(original)) {
                        if(InputPolicy.ReadFile(path,128*1024*1024).SequenceEqual(bytes))
                            File.Replace(backup,path,path+".pooldesk-conflict."+Guid.NewGuid().ToString("N")+".bak");
                        throw new IOException(UiText.Pick("Другая программа заменила базу. Проверь collection.db и конфликтную копию.", "Concurrent file replacement detected. Inspect collection.db and its conflict backup."));
                    }
                }
                try { Rotate(root,backupCount); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CrashLog.Write(ex); }
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
    internal static void ReplaceSnapshot(string root,CollectionDocument before,CollectionDocument after,Action guard=null) {
        var expected=Write(before);
        Mutate(root,AppSettings.Current.BackupCount,current=>{
            if(!Write(current).SequenceEqual(expected)) throw new IOException(UiText.Pick("Коллекции изменились. Обнови список перед повтором.","Collections changed. Refresh before retrying."));
            current.Version=after.Version;
            current.Entries=after.Entries;
        },null,guard);
    }
    internal static void Export(string path,byte[] bytes) {
        Read(bytes);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { f.Write(bytes); f.Flush(true); }
            File.Move(temp,path,false);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    internal static void Rotate(string root,int keep) {
        foreach(var file in new DirectoryInfo(root).GetFiles("collection.db.pooldesk.*.bak")
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(f.Name, @"^collection\.db\.pooldesk\.\d{21}\.bak$"))
            .OrderByDescending(f=>f.Name).Skip(Math.Max(3,keep))) {
            try { file.Delete(); } catch(IOException) { } catch(UnauthorizedAccessException) { }
        }
    }
}

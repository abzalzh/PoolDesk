using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

class TransferProgress { public int Done,Total; public long Bytes,Expected,Transferred;
    public double Seconds;
    internal string Summary
    {
        get
        {
            double rate = Seconds > 0 ? Transferred / Seconds : 0;
            string speed = rate > 0 ? $" · {rate / 1048576:0.00} MiB/s" : "";
            double remaining = rate > 0 ? (Expected - Bytes) / rate : 0;
            string eta = remaining is > 0 and < 86400 ? $" · ETA {TimeSpan.FromSeconds(Math.Ceiling(remaining)):g}" : "";
            return $"{Done}/{Total} · {Bytes / 1048576d:0.0} MiB{speed}{eta} · {Message}";
        }
    }
    public string Message=""; }
class InstallEngine {
    readonly Action assertClosed; readonly AppSettings settings; readonly DownloadQueue downloads;
    internal InstallEngine(AppSettings settings,DownloadQueue downloads=null,Action assertClosed=null) { this.assertClosed=assertClosed??Stable.Closed; this.settings=settings; this.downloads=downloads??new DownloadQueue(); }
    internal async Task<InstallReceipt> Run(Pool pool,Stage stage,List<Chart> maps,string root,string destination,string collection,LocalInventory inventory,DownloadControl control,CancellationToken token,IProgress<TransferProgress> progress,string jobId=null,PoolSnapshot snapshot=null,SyncRequest update=null,bool? requireNew=null) {
        bool install=!string.IsNullOrEmpty(root); string songs=install?Stable.Songs(root):"";
        var receipt=new InstallReceipt{Pool=pool.Name,Stage=stage.Name,Source=pool.Source,Root=root,Songs=songs,Collection=collection,JobId=jobId??""};
        receipt.Requested = maps.DistinctBy(m => m.Key).Count();
        receipt.WithoutChecksum = maps.Count(m => string.IsNullOrEmpty(m.Checksum));
        var existing = new System.Collections.Concurrent.ConcurrentBag<string>();
        Directory.CreateDirectory(AppPaths.Logs); Directory.CreateDirectory(destination);
        receipt.Log=Path.Combine(AppPaths.Logs,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+receipt.Id+".log");
        using(var file=new StreamWriter(receipt.Log,false,Encoding.UTF8)) {
            file.AutoFlush=true; object logGate=new object();
            Action<string> log=message=> { lock(logGate) file.WriteLine(DateTimeOffset.Now.ToString("O")+" "+Privacy.Redact(message)); };
            log("START source="+pool.Source+" stage="+stage.Name+" destination="+destination);
            receipt.Save();
            var groups=maps.Where(x=>x.Available).DistinctBy(m => m.Key).GroupBy(x=>x.Set).ToList(); int done=0;
            foreach(var missing in maps.Where(x=>!x.Available)) { receipt.Failed++; receipt.Errors.Add(missing.Slot+" · "+missing.Url); log("UNRESOLVED "+missing.Slot+" "+missing.Url); }
            var perSet=new System.Collections.Concurrent.ConcurrentDictionary<int,Tuple<long,long,string>>(); object progressGate=new object();
            var started = control.ActiveMilliseconds;
            long received=0, expected=0, transferred=0, lastReport=0; int lastDone=-1, knownTotals=0;
            Action<int,long,long,string> report=(id,bytes,total,message)=> {
                lock(progressGate) {
                    perSet.TryGetValue(id,out var previous);
                    if (previous?.Item2 > 0) knownTotals--;
                    if (total > 0) knownTotals++;
                    received+=bytes-(previous?.Item1??0);expected+=total-(previous?.Item2??0);
                    if (previous != null && bytes > previous.Item1) transferred += bytes - previous.Item1;
                    perSet[id]=Tuple.Create(bytes,total,message);
                    long now=Environment.TickCount64;
                    if(now-lastReport<120 && lastDone==done)return;
                    lastReport=now;lastDone=done;
                    progress?.Report(new TransferProgress{Done=done,Total=groups.Count,Bytes=received,Expected=knownTotals == groups.Count ? expected : 0,
                        Transferred=transferred, Seconds=(control.ActiveMilliseconds-started)/1000d,Message=message});
                }
            };
            using(var workers=new SemaphoreSlim(settings.ParallelDownloads)) {
                try {
                    await Task.WhenAll(groups.Select(async group=> {
                        await workers.WaitAsync(token);
                        var hashes = new List<string>();
                        try {
                            await control.Wait(token);
                            var requested=group.ToList();
                            var archives = new Dictionary<string,List<Chart>>(StringComparer.OrdinalIgnoreCase); var missing=new List<Chart>();
                            foreach(var map in requested) {
                                var match = install ? inventory.Match(map) : default;
                                var local = match.File;
                                if (match.State == MapState.ArchiveOnly)
                                {
                                    if (!archives.TryGetValue(local.Path, out var batch)) archives[local.Path] = batch = new();
                                    batch.Add(map);
                                }
                                else if(!match.Installed || !LocalInventory.StillInstalled(local, map)) missing.Add(map);
                                else { lock(receipt) receipt.ActualHashes[map.Id + "/" + map.Key.Hash] = local.Hash; existing.Add(local.Hash); hashes.Add(local.Hash); log("EXISTING "+map.Slot+" "+map.Url+" "+local.Path); }
                            }
                            foreach (var (path, batch) in archives)
                            {
                                await control.Wait(token);
                                Dictionary<int,string> verified;
                                try { verified = DownloadQueue.Validate(path, batch, token); }
                                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                                {
                                    log("LOCAL ARCHIVE rejected: " + ex.Message);
                                    missing.AddRange(batch);
                                    continue;
                                }
                                await Task.Run(() => InstallHistory.Extract(path, songs, group.Key, batch, receipt, token, assertClosed, verified, settings.IncludeVideo), token);
                                lock(receipt) foreach (var m in batch) receipt.ActualHashes[m.Id + "/" + m.Key.Hash] = verified[m.Id];
                                hashes.AddRange(batch.Select(m => verified[m.Id]));
                                log("LOCAL ARCHIVE set=" + group.Key);
                            }
                            if(missing.Count==0) {
                                lock(receipt) { if (archives.Count == 0) receipt.Skipped++; else receipt.Completed++;
                                    receipt.Hashes.AddRange(hashes); receipt.Save(); }
                                report(group.Key,0,0,archives.Count > 0 ? UiText.Pick("Из архива: ", "Local archive: ") + group.Key : UiText.Pick("Уже установлено: ","Already installed: ")+group.Key); return;
                            }
                            if (missing.GroupBy(m => m.Id).Any(g => g.Select(m => m.Key.Hash).Where(h => h.Length > 0).Distinct().Count() > 1))
                                throw new InvalidDataException(UiText.Pick("Для одного ID запрошены разные MD5. Установи версии отдельно.", "Conflicting MD5s for one ID. Install the versions separately."));
                            string signature=(settings.IncludeVideo?"video:":"novideo:")+string.Join(";",missing.OrderBy(m=>m.Id).Select(m=>m.Id+":"+m.Checksum));
                            string suffix=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature))).Substring(0,12);
                            string target=Path.Combine(destination,group.Key+"-"+suffix+".osz");
                            string source=install?target:Path.Combine(AppPaths.Cache,Path.GetFileName(target));
                            Dictionary<int,string> found;
                            if(!install&&File.Exists(target)){
                                found=DownloadQueue.Validate(target,missing,token);
                            } else{
                                found=await downloads.Fetch(source,group.Key,missing,settings,control,token,(bytes,total,mirror)=>report(group.Key,bytes,total,mirror+" · "+group.First().Song),log, () => Interlocked.Increment(ref receipt.Downloads));
                                if(!install&&!string.Equals(Path.GetFullPath(source),Path.GetFullPath(target),StringComparison.OrdinalIgnoreCase))
                                    await DownloadQueue.ExportArchive(source,target,token);
                            }
                            await control.Wait(token);
                            if(install) await Task.Run(()=>InstallHistory.Extract(target,songs,group.Key,missing,receipt,token,assertClosed,found),token);
                            hashes.AddRange(missing.Select(m=>found[m.Id]));
                            lock(receipt) {
                                foreach(var m in missing) receipt.ActualHashes[m.Id + "/" + m.Key.Hash] = found[m.Id];
                                receipt.Hashes.AddRange(hashes); receipt.Completed++; receipt.Save();
                            }
                            log("OK expected-checksums="+missing.Count(m=>!string.IsNullOrEmpty(m.Checksum))+"/"+missing.Count+" set="+group.Key+" maps="+string.Join(",",missing.Select(m=>m.Id)));
                        } catch(OperationCanceledException) when(token.IsCancellationRequested) { throw; }
                        catch(Exception ex) { lock(receipt) { receipt.Hashes.AddRange(hashes); receipt.Failed++; receipt.FailedSets.Add(group.Key); receipt.Errors.Add(string.Join("; ",group.Select(m=>m.Slot+" · "+m.Url))+"\n"+DeskUI.Problem(ex)); receipt.Save(); } log("ERROR set="+group.Key+" "+ex); foreach(var map in group) log(map.Slot+" "+map.Url); }
                        finally { Interlocked.Increment(ref done); report(group.Key,perSet.TryGetValue(group.Key,out var value)?value.Item1:0,value?.Item2??0,UiText.Pick("Обработано ","Processed ")+done+"/"+groups.Count); workers.Release(); }
                    }));
                    token.ThrowIfCancellationRequested();
                    if (update != null)
                    {
                        if (receipt.Failed > 0)
                        {
                            receipt.State = "Partial";
                            log("SYNC collection unchanged after partial install");
                            return receipt;
                        }
                    }
                    if (install && snapshot != null && receipt.Failed == 0)
                    {
                        var history = InstallHistory.ReadAll();
                        var latest = history.FirstOrDefault(r => !r.Undone && r.Applied && r.Collection==collection &&
                            string.Equals(root,r.Root,StringComparison.OrdinalIgnoreCase) && r.Snapshot?.Source == snapshot.Source && r.Snapshot.Scope == snapshot.Scope);
                        if (update != null && (latest?.Id != update.PriorId || update.Remove.Intersect(SmartSync.Shared(history, latest), StringComparer.OrdinalIgnoreCase).Any()))
                            throw new IOException(UiText.Pick("Версия пула изменилась. Повтори сравнение.", "Pool changed. Compare again."));
                        if (latest?.Snapshot.Owned != null)
                            snapshot.Owned = latest.Snapshot.Owned.Intersect(snapshot.Entries.Select(e => e.Hash), StringComparer.OrdinalIgnoreCase).ToList();
                        receipt.Snapshot = snapshot;
                    }
                    if(install&&!string.IsNullOrWhiteSpace(collection)&&(receipt.Hashes.Count>0 || update?.Remove.Count>0)) {
                        await Task.Run(()=>CollectionStore.Mutate(root,settings.BackupCount,doc=> {
                            receipt.CollectionBefore=InstallHistory.DbSha(root);
                            token.ThrowIfCancellationRequested();
                            var selected = CollectionStore.Target(doc, collection);
                            if (requireNew.HasValue && requireNew.Value != (selected == null))
                                throw new IOException(UiText.Pick("Список коллекций изменился. Повтори выбор.", "Collection list changed. Select the target again."));
                            receipt.BeforeCount = selected?.Hashes.Count ?? 0;
                            update?.Apply(receipt, doc);
                            var change=CollectionStore.Add(doc,collection,receipt.Hashes);
                            if (receipt.Snapshot != null)
                                receipt.Snapshot.Owned = receipt.Snapshot.Owned.Concat(change.Added).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                            receipt.CollectionCreated=change.Created; receipt.AddedHashes=change.Added;
                            receipt.CollectionAfter=Convert.ToHexString(SHA256.HashData(CollectionStore.Write(doc)));
                        },doc=> { receipt.CollectionAfter=Convert.ToHexString(SHA256.HashData(CollectionStore.Write(doc))); receipt.Save(); },()=> { assertClosed(); token.ThrowIfCancellationRequested(); }),token);
                        var saved = InputPolicy.ReadFile(Path.Combine(root, "collection.db"), 128 * 1024 * 1024);
                        var actual = CollectionStore.Target(CollectionStore.Read(saved), collection);
                        if (actual == null || receipt.CollectionAfter != Convert.ToHexString(SHA256.HashData(saved)) ||
                            receipt.Hashes.Except(actual.Hashes, StringComparer.OrdinalIgnoreCase).Any())
                            throw new IOException(UiText.Pick("Не удалось подтвердить состав коллекции после записи.", "Collection verification after writing failed."));
                        receipt.AfterCount = actual.Hashes.Count;
                        receipt.LocalAdded = receipt.AddedHashes.Intersect(existing, StringComparer.OrdinalIgnoreCase).Count();
                        receipt.CollectionCommitted = true;
                    }
                    if (install && receipt.Hashes.Count > 0)
                    {
                        // A cancellation after atomic commit must not masquerade as an uncommitted job.
                        var index = StableIndex.Read(root, receipt.CollectionCommitted ? CancellationToken.None : token);
                        receipt.IndexKnown = index != null;
                        if (index != null) receipt.PendingImport = receipt.Hashes.Except(index, StringComparer.OrdinalIgnoreCase).ToList();
                    }
                    receipt.State=receipt.Failed>0?"Partial":receipt.PendingImport.Count>0?"AwaitingImport":"Completed";
                    log("END installed="+receipt.Completed+" existing="+receipt.Skipped+" failed="+receipt.Failed);
                } catch(OperationCanceledException) { receipt.State="Cancelled"; log("CANCELLED; installed files remain recorded in History"); }
                catch(Exception ex) { receipt.State="Interrupted"; log("FATAL "+ex); throw; }
                finally { receipt.Hashes=receipt.Hashes.Distinct(StringComparer.OrdinalIgnoreCase).ToList(); receipt.Save(); }
            }
            return receipt;
        }
    }
}

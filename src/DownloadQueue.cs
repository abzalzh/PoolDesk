using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

class DownloadControl {
    readonly object gate=new object();
    TaskCompletionSource<bool> resume;
    long pausedAt, pausedTime;
    internal long ActiveMilliseconds { get { lock(gate) return (resume == null ? Environment.TickCount64 : pausedAt) - pausedTime; } }
    double reservedUntil;
    internal async Task Throttle(int bytes, decimal limit, CancellationToken token)
    {
        if (limit <= 0) return;
        double until;
        lock (gate)
        {
            reservedUntil = Math.Max(reservedUntil, ActiveMilliseconds) + 1000d * bytes / (1048576 * (double)limit);
            until = reservedUntil;
        }
        while (true)
        {
            await Wait(token);
            double left = until - ActiveMilliseconds;
            if (left <= 0) return;
            await Task.Delay((int)Math.Min(250, Math.Ceiling(left)), token);
        }
    }
    internal bool Paused { get { lock(gate) return resume!=null; } }
    internal void Pause() {
        lock(gate) {
            if(resume != null) return;
            pausedAt = Environment.TickCount64;
            resume = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
    internal void Resume() {
        lock(gate) {
            if (resume == null) return;
            pausedTime += Environment.TickCount64 - pausedAt;
            var pending = resume; resume = null; pending.TrySetResult(true);
        }
    }
    internal async Task Wait(CancellationToken token) { Task wait; lock(gate) wait=resume?.Task; if(wait!=null) await wait.WaitAsync(token); token.ThrowIfCancellationRequested(); }
}
class PartialDownload { public string Url=""; public string ETag=""; }
class DownloadQueue {
    internal static readonly Dictionary<string,string> Mirrors=new Dictionary<string,string> {
        {"Nerinyan","https://api.nerinyan.moe/d/"},{"Catboy","https://catboy.best/d/"},{"Sayobot","https://dl.sayobot.cn/beatmaps/download/full/"}
    };
    static readonly HttpClient shared = new HttpClient { Timeout=Timeout.InfiniteTimeSpan };
    readonly HttpClient client;
    internal DownloadQueue(HttpClient client=null) {
        this.client=client??shared;
        if(!this.client.DefaultRequestHeaders.UserAgent.Any()) this.client.DefaultRequestHeaders.UserAgent.ParseAdd("PoolDesk/"+BuildInfo.Version);
    }
    internal static Dictionary<int,string> Validate(string file,IEnumerable<Chart> requested,CancellationToken token=default) {
        var maps=requested.ToList(); var found=Pool.Inspect(file,maps.Select(m=>m.Id),token,verifyAssets:true);
        foreach(var map in maps) if(!string.IsNullOrEmpty(map.Checksum) && !String.Equals(map.Checksum,found[map.Id],StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Tournament MD5 is unavailable on this mirror: "+map.Slot+" "+map.Url);
        return found;
    }
    internal async Task<Dictionary<int,string>> Fetch(string destination,int set,List<Chart> maps,AppSettings settings,DownloadControl control,CancellationToken token,Action<long,long,string> progress,Action<string> log,Action downloaded=null) {
        if(File.Exists(destination)) {
            try { return Validate(destination,maps,token); }
            catch(Exception ex) when(ex is IOException or InvalidDataException) {
                if(!AppPaths.Inside(destination,AppPaths.Cache)) throw new IOException(UiText.Pick("Файл с таким именем уже существует. Выбери другую папку: ","An unrelated file already exists. Choose a different folder: ")+destination,ex);
            }
        }
        string last="";
        var mirrors = settings.AutoMirror ? MirrorHealth.Order(settings.Mirrors, await MirrorHealth.Measure(token)) : settings.Mirrors;
        foreach(string mirror in mirrors) {
            string endpoint; if(!Mirrors.TryGetValue(mirror,out endpoint)) continue;
            for(int attempt=0;attempt<settings.Attempts;attempt++) {
                await control.Wait(token);
                try {
                    string url=endpoint+set;
                    if(!settings.IncludeVideo && mirror=="Sayobot") url=url.Replace("/full/","/novideo/");
                    if(!settings.IncludeVideo && mirror=="Nerinyan") url+="?nv=1";
                    using var attemptDeadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                    if (settings.SpeedMiB <= 0) attemptDeadline.CancelAfter(TimeSpan.FromMinutes(15));
                    await Download(url,destination,control,attemptDeadline.Token,(n,total)=>progress(n,total,mirror), settings.SpeedMiB);
                    var found=Validate(destination+".part",maps,token);
                    if(!settings.IncludeVideo) StripVideo(destination+".part",token);
                    token.ThrowIfCancellationRequested();
                    File.Move(destination+".part",destination,AppPaths.Inside(destination,AppPaths.Cache));
                    if(File.Exists(destination+".part.json")) File.Delete(destination+".part.json");
                    downloaded?.Invoke();
                    log("VERIFIED set="+set+" mirror="+mirror+" checksums="+maps.Count(m=>!string.IsNullOrEmpty(m.Checksum))+"/"+maps.Count);
                    return found;
                } catch(OperationCanceledException) when(token.IsCancellationRequested) { throw; }
                catch(Exception ex) {
                    last=ex.Message; log("MIRROR "+mirror+" attempt="+(attempt+1)+" "+ex.Message);
                    if(ex is InvalidDataException) { DeletePartial(destination); break; }
                    if(ex is HttpRequestException http && (http.StatusCode==HttpStatusCode.NotFound || http.StatusCode==HttpStatusCode.Forbidden || http.StatusCode==HttpStatusCode.Gone || http.StatusCode==HttpStatusCode.TooManyRequests)) { DeletePartial(destination); break; }
                    if(attempt+1<settings.Attempts) await Task.Delay(TimeSpan.FromSeconds(Math.Min(20,Math.Pow(2,attempt))+Random.Shared.NextDouble()),token);
                }
            }
        }
        throw new IOException("All mirrors failed for beatmapset "+set+": "+last);
    }
    internal static async Task ExportArchive(string source,string destination,CancellationToken token){
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var input=File.OpenRead(source))
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true)){
                await input.CopyToAsync(output,token);output.Flush(true);
            }
            token.ThrowIfCancellationRequested();File.Move(temp,destination);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static readonly HashSet<string> VideoExtensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase){".avi",".mp4",".m4v",".flv",".wmv",".mkv",".mov",".webm",".mpg",".mpeg",".ogv",".3gp"};
    internal static void StripVideo(string path,CancellationToken token=default) {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".filtered";
        try {
            using(var source=InputPolicy.OpenArchive(path)) {
                InputPolicy.Archive(source);
                if(!source.Entries.Any(e=>VideoExtensions.Contains(Path.GetExtension(e.Name)))) return;
                using var file=File.Create(temp);
                using var output=new System.IO.Compression.ZipArchive(file,System.IO.Compression.ZipArchiveMode.Create);
                long expanded=0;
                foreach(var entry in source.Entries) {
                    if(VideoExtensions.Contains(Path.GetExtension(entry.Name))) continue;
                    expanded=checked(expanded+entry.Length);
                    if(expanded>2L*1024*1024*1024) throw new InvalidDataException("Expanded archive exceeds 2 GiB.");

                    using var dest=output.CreateEntry(entry.FullName,System.IO.Compression.CompressionLevel.Fastest).Open();
                    InputPolicy.CopyEntry(entry,dest,token);
                }
            }
            File.Move(temp,path,true);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    static void DeletePartial(string destination) { foreach(string suffix in new[]{".part",".part.json"}) if(File.Exists(destination+suffix)) File.Delete(destination+suffix); }
    internal async Task Download(string url,string destination,DownloadControl control,CancellationToken token,Action<long,long> progress,decimal speedMiB=0) {
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        string partial=destination+".part", metadata=partial+".json";
        PartialDownload state;
        try { state=AppPaths.Load<PartialDownload>(metadata); } catch { state=new PartialDownload(); }
        long offset=File.Exists(partial) ? new FileInfo(partial).Length : 0;
        if(state.Url!=url || string.IsNullOrEmpty(state.ETag) || state.ETag.StartsWith("W/")) offset=0;
        using(var request=new HttpRequestMessage(HttpMethod.Get,url)) {
            if(offset>0) { request.Headers.Range=new RangeHeaderValue(offset,null); request.Headers.TryAddWithoutValidation("If-Range",state.ETag); }
            using(var headers=CancellationTokenSource.CreateLinkedTokenSource(token)) {
                headers.CancelAfter(TimeSpan.FromSeconds(45));
                using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,headers.Token).WaitAsync(headers.Token)) {
                    if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable) { DeletePartial(destination); throw new IOException("Partial file expired; restarting."); }
                    if((int)response.StatusCode==429) {
                        var delay=response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(5);
                        if (delay.TotalSeconds <= 60) await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds,1,60)),token);
                        throw new HttpRequestException("HTTP 429", null, response.StatusCode);
                    }
                    response.EnsureSuccessStatusCode();
                    var range = response.Content.Headers.ContentRange;
                    bool append = offset > 0 && response.StatusCode == HttpStatusCode.PartialContent &&
                        range?.Unit == "bytes" && range.From == offset && range.Length > offset &&
                        range.To == range.Length - 1 && response.Headers.ETag?.ToString() == state.ETag &&
                        (response.Content.Headers.ContentLength == null || response.Content.Headers.ContentLength == range.Length - offset);
                    if(response.Content.Headers.ContentType?.MediaType is "text/html" or "application/json") throw new InvalidDataException("Mirror returned an error document instead of an archive.");
                    if(response.StatusCode==HttpStatusCode.PartialContent && !append) { DeletePartial(destination); throw new IOException("Invalid byte range response."); }
                    if(!append) offset=0;
                    long total=append ? range.Length.Value : response.Content.Headers.ContentLength ?? 0;
                    if(total>2L*1024*1024*1024) throw new InvalidDataException("Archive exceeds 2 GiB.");
                    using(var input=await response.Content.ReadAsStreamAsync(token))
                    using(var output=new FileStream(partial,append?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.Read,131072,true)) {
                        // Publish a new validator only once the old partial has been truncated.
                        AppPaths.Save(metadata,new PartialDownload{Url=url,ETag=response.Headers.ETag?.ToString()??""});
                        progress(offset, total);
                        byte[] buffer=new byte[131072]; long received=offset;
                        while(true) {
                            await control.Wait(token);
                            int n;
                            using(var read=CancellationTokenSource.CreateLinkedTokenSource(token)) { read.CancelAfter(TimeSpan.FromSeconds(45)); n=await input.ReadAsync(buffer.AsMemory(),read.Token).AsTask().WaitAsync(read.Token); }
                            if(n==0) break;
                            await control.Throttle(n, speedMiB, token);
                            await control.Wait(token);
                            received+=n; if(received>2L*1024*1024*1024) throw new InvalidDataException("Archive exceeds 2 GiB.");
                            await output.WriteAsync(buffer.AsMemory(0,n),token); progress(received,total);
                        }
                        await output.FlushAsync(token);
                        if(total>0 && received!=total) throw new IOException("Incomplete HTTP response.");
                    }
                }
            }
        }
    }
}

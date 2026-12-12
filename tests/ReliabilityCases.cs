using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

partial class TestRunner
{
    static string Game(string name)
    {
        string path = Dir(name);
        File.WriteAllBytes(Path.Combine(path, "osu!.exe"), Array.Empty<byte>());
        Directory.CreateDirectory(Path.Combine(path, "Songs"));
        return path;
    }

    static void ReliabilityCases()
    {
        Test("reject CRC damage in a stored difficulty even without a source MD5", () =>
        {
            var map = Chart(101);
            map.Checksum = null;
            string file = Path.Combine(root, "bad-crc.osz");
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            using (var output = zip.CreateEntry("map.osu", CompressionLevel.NoCompression).Open())
                output.Write(Map(101));
            DownloadQueue.Validate(file, new[] { map });
            byte[] data = File.ReadAllBytes(file);
            int i = data.AsSpan().IndexOf("Title: Test"u8);
            Check(i > 0, "missing stored payload");
            data[i+7] ^= 1;
            File.WriteAllBytes(file, data);
            Fails(() => DownloadQueue.Validate(file, new[] { map }));
        });
        Test("archive-only import, no network, exact repeat and original retained", () =>
        {
            string game = Game("local-only"), songs = Stable.Songs(game);
            string path = Path.Combine(songs, "existing.osz");
            File.WriteAllBytes(path, Zip(713));
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Update)) zip.CreateEntry("video.mp4");
            string sha = InstallHistory.Sha(path);
            var h = new Handler { Send = _ => throw new Exception("unexpected download") };
            var stage = new Stage { Name = "Q", Maps = new() { Chart(713), Chart(713) } };
            LocalInventory Scan() => LocalInventory.Scan(songs, default, _ => { });
            InstallReceipt Install() => Pump(Task.Run(() => new InstallEngine(new(), Queue(h), FixtureGuard(game)).Run(
                new Pool { Name = "Local" }, stage, stage.Maps, game, Dir("local-cache"), "Q", Scan(), new(), default, null)));
            Check(Scan().Match(Chart(713)).State == MapState.ArchiveOnly, "archive treated as installed");
            var first = Install();
            Check(first.Completed == 1 && first.CollectionCommitted && first.Folders.Count == 1, "archive was skipped");
            Check(!File.Exists(Path.Combine(first.Folders[0].Path, "video.mp4")), "video preference ignored");
            Check(Scan().Match(Chart(713)).State == MapState.InstalledExact && Install().Skipped == 1, "duplicate install");
            Check(h.Requests == 0 && sha == InstallHistory.Sha(path) && CollectionStore.Load(game).Entries.Single().Hashes.Count == 1, "archive modified");
        });
        Test("same ID, different versions, stale file and missing source checksum", () =>
        {
            string songs = Dir("copies");
            string path = Path.Combine(songs, "a.osu"); File.WriteAllBytes(path, Map(8));
            var inv = LocalInventory.Scan(songs, default, _ => { });
            var other = Chart(8); other.Checksum = new string('0',32);
            var idOnly = Chart(8); idOnly.Checksum = "";
            Check(inv.Match(other).State == MapState.DifferentVersion && inv.Match(idOnly).State == MapState.InstalledById, "version conflated");
            Check(LocalInventory.Resolve(idOnly, null).State == MapState.Unchecked && !inv.Match(new Chart()).Installed, "unchecked");
            File.AppendAllText(path, "\n");
            Check(!LocalInventory.StillInstalled(inv.Match(Chart(8)).File, Chart(8)), "stale file accepted");
        });
        Test("corrupt archive ignored, no extraction after client starts", () =>
        {
            string game = Game("running"), songs = Stable.Songs(game);
            File.WriteAllText(Path.Combine(songs,"broken.osz"), "broken");
            int errors=0;
            Check(LocalInventory.Scan(songs, default, _ => errors++).Maps.Count == 0 && errors > 0, "bad index");
            string good = Path.Combine(root,"guard.osz"); File.WriteAllBytes(good, Zip(2));
            int checks=0;
            Fails(() => InstallHistory.Extract(good,songs,2,new(){ Chart(2) },new(),default,() => { if (++checks == 2) throw new IOException("running"); }));
            Check(Directory.GetDirectories(songs).Length == 0 && checks == 2, "unguarded final move");
        });
        Test("locked database, denied write, disk full and late game guard preserve bytes", () =>
        {
            string game=Game("io-errors");
            void Write(Action guard = null, Action<CollectionDocument> before = null) => CollectionStore.Mutate(game, 3,
                d => CollectionStore.Add(d, "old", new[]{ Guid.NewGuid().ToString() }), before, guard ?? FixtureGuard(game));
            Write(); string original=InstallHistory.DbSha(game);
            using (var held = File.Open(Path.Combine(game, "collection.db.pooldesk.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Fails(() => Write());
            Fails(() => Write(before: d => throw new UnauthorizedAccessException()));
            Fails(() => Write(before: d => throw new IOException("disk full", unchecked((int)0x80070070))));
            int count=0; Fails(() => Write(() => { if (++count == 2) throw new IOException("running"); }));
            Check(InstallHistory.DbSha(game)==original && Directory.GetFiles(game,"*.tmp").Length == 0, "transaction damage");
            string manual = Path.Combine(game, "collection.db.pooldesk.000-manual.bak"); File.WriteAllText(manual,"keep");
            for (int i=0;i<4;i++) Write();
            Check(File.Exists(manual), "rotated manual backup");
        });
        foreach (int status in new[] {403,404,429,500,502,503})
            Test($"HTTP {status} fallback", () =>
            {
                var h = new Handler { Send = r => {
                    if (!r.RequestUri.Host.Contains("nerinyan")) return Task.FromResult(Reply(Zip(9)));
                    var response = Reply(Array.Empty<byte>(), (HttpStatusCode) status);
                    response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                    return Task.FromResult(response);
                }};
                string path = Path.Combine(root, $"http{status}.osz");
                var result = Pump(Task.Run(() => Queue(h).Fetch(path,9,new(){ Chart(9) },new(){Attempts=1},new(),default,(_,_,_)=>{},_=>{})));
                Check(h.Requests == 2 && result[9] == Chart(9).Checksum, "fallback failed");
            });
        Test("all mirrors offline, interrupted body and invalid range never publish", () =>
        {
            var h = new Handler { Send = r => throw new HttpRequestException("offline") };
            string path = Path.Combine(root,"interrupted.osz");
            Fails(() => Pump(Task.Run(() => Queue(h).Fetch(path,9,new(){ Chart(9) },new(){Attempts=1},new(),default,(_,_,_)=>{},_=>{}))));
            Check(h.Requests==3 && !File.Exists(path), "unexpected publication");
            h.Send = r => { var msg=Reply(new byte[10]);msg.Content.Headers.ContentLength=12;return Task.FromResult(msg); };
            void Download() => Pump(AsValue(Task.Run(() => Queue(h).Download("https://test/map",path,new(),default,(_,_)=>{}))));
            Fails(Download);
            h.Send = r => { var msg=Reply(new byte[2], HttpStatusCode.PartialContent); msg.Content.Headers.ContentRange=new ContentRangeHeaderValue(10,11,20);return Task.FromResult(msg); };
            Fails(Download);Check(!File.Exists(path+".part"),"incomplete range retained");
        });
        Test("active cancellation, equivalent queue submissions and transfer ETA", () =>
        {
            string game=Game("active-cancel");
            var p=new BatchPlan {Name="a", Root=game, Destination=Dir("active-cache"),Maps=new(){Chart(2)}};
            var control=new DownloadControl();control.Pause();
            var task=Jobs.Run(p,control:control,assertClosed:FixtureGuard(game));
            Until(()=>Jobs.Active?.Id==p.Id);
            var same=new BatchPlan {Name="b",Root=game,Destination=p.Destination,Maps=new(){Chart(2)}};
            Fails(()=>Pump(Jobs.Run(same,assertClosed:FixtureGuard(game))));
            Check(!File.Exists(same.PathName), "duplicate persisted");
            Jobs.Cancel(p.Id);
            try { Pump(task); } catch(OperationCanceledException) { }
            Check(!Jobs.Busy && p.State=="Cancelled" && !File.Exists(Path.Combine(game,"collection.db")), "active cancellation");
            var progress=new TransferProgress{Bytes=20,Transferred=10,Expected=40,Seconds=2};
            Check(progress.Summary.Contains("ETA 0:00:04"), "resume speed"); progress.Expected=0;
            Check(!progress.Summary.Contains("ETA"), "unknown ETA");
        });
    }
}

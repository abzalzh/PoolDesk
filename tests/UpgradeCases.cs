using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class TestRunner
{
    static void FixtureIndex(string path, IEnumerable<Chart> maps, int version = 20261118)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write(version); w.Write(new byte[13]); w.Write((byte)0); w.Write(maps.Count());
        foreach (var m in maps)
        {
            w.Write(new byte[7]); w.Write((byte)11); w.Write(m.Checksum); w.Write((byte)0); w.Write(new byte[39]);
            for (int i=0; i<4; i++)
            {
                w.Write(1); w.Write((byte)8); w.Write(0);
                if (version >= 20250107) { w.Write((byte)12); w.Write(4.5f); }
                else { w.Write((byte)13); w.Write(4.5d); }
            }
            w.Write(new byte[16 + 23 + 2 + 2 + 1 + 10 + 1 + 18]);
        }
        w.Write(1);
    }
    static void UpgradeCases()
    {
        string oldRoot = AppPaths.Root;
        var old = AppSettings.Current; bool lang = L.English;
        AppPaths.Root = Dir("upgrade-state"); L.English = false;
        string game = Dir("upgrade-game"), songs = Dir("upgrade-game/Songs"), db = Path.Combine(game,"osu!.db");
        File.WriteAllText(Path.Combine(game,"osu!.exe"),"");
        var maps = Enumerable.Range(100,8).Select(Chart).ToList();
        foreach (var m in maps) { m.Slot = "NM1"; m.Song = "音楽 & Дождь · Test " + (m.Id-99); }
        var stage = new Stage { Name="Qualifiers", Maps=maps };
        var pool = new Pool { Name="6WC25", Stages = new(){stage}, Tournament=true };
        var plan = new BatchPlan { Maps=maps, Stage=stage.Name, Root=game, Collection="NM1", Source="private?token=secret" };
        var guard = FixtureGuard(game);
        var queue = new Handler { Send = r=>Task.FromResult(Reply(Zip(int.Parse(r.RequestUri.Segments.Last())))) };
        InstallReceipt Install() => Pump(Task.Run(()=>new InstallEngine(new AppSettings { Attempts=1 },Queue(queue),guard).Run(
            pool,stage,maps,game,AppPaths.Cache,"NM1",LocalInventory.Scan(songs,default,_=>{}),new(),default,null)));
        InstallReceipt second = null;
        var project = TrainingProject.Create("Example");
        try
        {
            Test("2.4.x settings migrate, including manual mirror priority, language, motion and directory",()=>{
                File.WriteAllText(Path.Combine(AppPaths.Root,"settings.json"),JsonSerializer.Serialize(new { OsuFolder=game, Theme="Purple", Language="ru",
                    Motion=false, ParallelDownloads=4, Mirrors=new[]{"Sayobot","Catboy","Nerinyan"} }));
                AppSettings.Load();
                Check(AppSettings.Current is { Theme:"Purple", Motion:false, SpeedMiB:0 } && AppSettings.Current.OsuFolder==game &&
                    AppSettings.Current.Mirrors[0]=="Sayobot" && AppSettings.Current.SlotPattern.Contains("{slot}"),"settings migration");
            });
            Test("stable index v2019 and v2026, locked, truncated and unknown are never empty success",()=>{
                FixtureIndex(db,maps,20191106);
                Check(StableIndex.Read(game).Count==8,"legacy double");
                using (File.Open(db,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) Check(StableIndex.Read(game)==null,"locked");
                File.WriteAllBytes(db,File.ReadAllBytes(db)[..^1]); Check(StableIndex.Read(game)==null,"truncated");
                FixtureIndex(db,maps,20990101); Check(StableIndex.Read(game)==null,"future");
                FixtureIndex(db,maps.Take(4)); Check(StableIndex.Read(game).Count==4,"float");
            });
            Test("NM1 eight difficulties four in collection, three in Songs to link, one to download",()=>{
                foreach (var m in maps.Take(7)) File.WriteAllBytes(Path.Combine(songs,m.Id+".osu"),Map(m.Id));
                CollectionStore.Mutate(game,5,d=>CollectionStore.Add(d,"NM1",maps.Take(4).Select(m=>m.Checksum)),null,guard);
                var receipt = Install();
                Check(receipt.State=="AwaitingImport" && receipt.BeforeCount==4 && receipt.AfterCount==8 && receipt.PendingImport.Count==4 &&
                    receipt.LocalAdded==3 && queue.Requests==1 && receipt.AddedHashes.Count==4 && receipt.CollectionCommitted,"NM1 membership");
                Check(Directory.EnumerateFiles(game,"*.bak").Any(),"no backup");
            });
            Test("NM1 repeat checks all eight on disk but only four indexed, no repeated downloads or duplicates",()=>{
                second = Install();
                Check(second.State=="AwaitingImport" && second.BeforeCount==8 && second.AfterCount==8 &&
                    second.AddedHashes.Count==0 && second.PendingImport.Count==4 && queue.Requests==1,"false success");
                string json = JsonSerializer.Serialize(InstallResult.Report(plan,second),AppPaths.Json);
                Check(json.Contains("AwaitingImport") && !json.Contains("secret") && !json.Contains("upgrade-game"),"diagnostics leak");
            });
            Test("only unchanged recorded folders become import copies, recheck after client import",()=>{
                var output = Dir("copies");
                Check(StableIndex.Export(game,songs,second.Hashes,InstallHistory.ReadAll(),output)==1,"unowned folders");
                using (var zip = ZipFile.OpenRead(Directory.GetFiles(output,"*.osz").Single()))
                using (var entry = zip.GetEntry("map.osu").Open())
                    Check(Convert.ToHexString(MD5.HashData(entry)).Equals(maps.Last().Checksum,StringComparison.OrdinalIgnoreCase),"archive");
                FixtureIndex(db,maps);
                var ok = Install();
                Check(ok.State=="Completed" && ok.IndexKnown && ok.PendingImport.Count==0 && queue.Requests==1,"recheck");
            });
            var doc = CollectionStore.Load(game);
            var multi = new Pool { Name="6WC25",Stages=maps.Select((m,i)=>new Stage { Name=new[]{"Qualifiers","RO64","RO32","RO16","QF","SF","F","GF"}[i],
                Maps=new(){m,new Chart {Slot="HD1",Id=400+i,Set=400+i,Song="Title",Difficulty="Expert"}} }).ToList() };
            Test("slot selection across stage subset, split, duplicate detection and append",()=>{
                var groups = PoolBatch.Plan(multi,multi.Stages.Skip(3),new[]{"nm1","HD1"},true,"",0,doc);
                Check(groups.Count==2 && groups.All(g=>g.Maps.Count==5 && g.Create),"wrong split");
                Check(!PoolBatch.Plan(multi,multi.Stages,new[]{"nm1"},false,"NM1",2,doc).Single().Create,"repair");
                Fails(()=>CollectionStore.Target(doc,"nm1 "));
                var duplicate = CollectionStore.Load(game); duplicate.Entries.Add(duplicate.Entries[0]);
                Fails(()=>CollectionStore.Target(duplicate,"NM1"));
                Fails(()=>PoolBatch.Plan(multi,multi.Stages,new[]{"nm1"},false,"NM1",0,doc));
            });
            Test("team matrix never mixes mods, ruleset, scoring, player or archived records",()=>{
                project.ImportPool(multi);
                project.Players[0].Name="Player 1";
                project.Players.AddRange(new [] {"Aiko","Max","Player 4"}.Select(n=>new TeamMember{Name=n}));
                var slot = project.Slots[0]; var member = project.Players[0];
                foreach (var s in project.Slots.Where(s=>s.Slot=="NM1" || s.Stage!="Qualifiers")) foreach (var p in project.Players)
                    for (int n=0;n<6;n++) project.Attempts.Add(new Attempt { SlotId=s.Id, PlayerId=p.Id, Mods=s.Slot=="HD1"?"HD":"NM", Score=510000+n*43112+project.Players.IndexOf(p)*34211 + (s==slot ? 0 : (s.MapId*13+project.Players.IndexOf(p)*24)%183*1421-130000),
                        Misses=5-n,Accuracy=91+n,Time=DateTimeOffset.Now.AddDays(n-8) });
                foreach(var a in new[]{new Attempt{Mods="HR"},new Attempt{Scoring="Stable ScoreV1"},new Attempt{Ruleset="mania"}})
                { a.Score=999999; a.SlotId=slot.Id; a.PlayerId=member.Id; project.Attempts.Add(a); }
                var expected = new decimal[]{725560,617780,93.5m,2.5m,6};
                for(int metric=0;metric<5;metric++)
                    Check(TeamSheet.Calculate(project,"Stable ScoreV2","*",metric)[(slot.Id,member.Id)].Value==expected[metric],"metric "+metric);
                Check(TeamSheet.Csv("  =1+1").StartsWith("\"'") && TeamSheet.Csv("A\"B")=="\"A\"\"B\"","formula/quote");
                project.Save();
            });
            Test("backup includes projects history game collection and settings, excludes cache, refuses overwrite",()=>{
                string file = Path.Combine(root,"backup.zip");
                ProfileBackup.Write(file,game);
                using var archive = ZipFile.OpenRead(file);
                Check(archive.GetEntry("manifest.json")!=null && archive.GetEntry("osu/collection.db")!=null &&
                    archive.GetEntry("PoolDesk/settings.json")!=null && archive.Entries.Any(e=>e.FullName.StartsWith("PoolDesk/Projects/")) &&
                    archive.Entries.Any(e=>e.FullName.StartsWith("PoolDesk/History/")) && !archive.Entries.Any(e=>e.FullName.Contains("/Maps/")),"backup");
                Fails(()=>ProfileBackup.Write(file,game));
            });
            Test("partial download still links valid local difficulty from same set and retry never loses requirement",()=>{
                var missing = Chart(201); missing.Set = maps[0].Set;
                var both = new List<Chart> { maps[0],missing };
                var offline = new Handler { Send=_=>Task.FromResult(Reply(Array.Empty<byte>(),System.Net.HttpStatusCode.NotFound)) };
                var rec = Pump(Task.Run(()=>new InstallEngine(new AppSettings { Attempts=1 },Queue(offline),guard).Run(
                    pool,stage,both,game,Dir("partial-same-set"),"Mixed",LocalInventory.Scan(songs,default,_=>{}),new(),default,null)));
                Check(rec.State=="Partial" && rec.AddedHashes.Single()==maps[0].Checksum && rec.CollectionCommitted,"lost valid membership");
                Check(new BatchPlan { RequireNew=false }.RetryWith(both).RequireNew==false,"retry lost existing constraint");
            });
            Test("clean files with no collection still expose pending import, stale selection does not create the target",()=>{
                FixtureIndex(db,maps.Take(4));
                var inv = LocalInventory.Scan(songs,default,_=>{});
                var engine = new InstallEngine(new AppSettings(),Queue(queue),guard);
                var rec = Pump(Task.Run(()=>engine.Run(pool,stage,maps,game,AppPaths.Cache,"",inv,new(),default,null)));
                Check(rec.PendingImport.Count==4 && rec.State=="AwaitingImport" && !rec.CollectionCommitted,"unverified direct import");
                Fails(()=>Pump(Task.Run(()=>engine.Run(pool,stage,maps,game,AppPaths.Cache,"Removed",inv,new(),default,null,requireNew:false))));
                Check(CollectionStore.Target(CollectionStore.Load(game),"Removed")==null,"created a stale target");
            });
            UpdateTests();
            Test("render stage batch, repair, team, update and download settings in all palettes",()=>{
                void Render(Form window, string label, Action<Form> setup = null)
                {
                    using (window)
                    {
                        window.ShowInTaskbar=false; window.StartPosition=FormStartPosition.Manual;
                        window.Location = new Point(-15000,-15000); window.Show(); Application.DoEvents();
                        setup?.Invoke(window); Application.DoEvents();
                        foreach (var size in new[]{new Size(760,530),new Size(1024,600),new Size(1280,720),new Size(1366,768),new Size(1920,1080),new Size(2560,1440)})
                        {
                            window.Size=size; Application.DoEvents();
                            foreach (var g in Descendants(window).OfType<DataGridView>().Where(g=>g.Visible))
                                Check(g.Width>100 && g.Height>60,label+" collapsed table "+g.Size);
                            if (size.Width==760 || size.Width==1024) Snap(window,"v25-"+label+"-"+AppSettings.Current.Theme+"-"+size.Width);
                        }
                    }
                }
                foreach(var theme in Palette.Themes)
                {
                    AppSettings.Current.Theme=theme; L.English=theme is "Light" or "System";
                    Render(new PoolBatch(multi,doc,LocalInventory.Scan(songs,default,_=>{}),true),"batch");
                    Render(new InstallResult(plan,second),"result");
                    Render(new TeamSheet(project,(_,_,_,_,_)=>{}),"sheet");
                    Render(new Preferences(),"preferences",f=>Descendants(f).OfType<ListBox>().First().SelectedIndex=2);
                    Render(new Preferences(),"mirrors",f=>Descendants(f).OfType<ListBox>().First().SelectedIndex=4);
                    Render(new Updates.UpdatePrompt(new ReleaseInfo("2.5.1","• Test release notes\n• 修正 & исправления","",12345678,"")),"update");
                }
            });
        }
        finally { AppPaths.Root=oldRoot; AppSettings.Current=old; L.English=lang; }
    }

    // Explicitly opt in. No live traffic during offline UI and regression tests.
    static int VerifyUpdater()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        using var api = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        api.DefaultRequestHeaders.UserAgent.ParseAdd("PoolDesk/" + BuildInfo.Version);
        if (Environment.GetEnvironmentVariable("GH_TOKEN") is string token && token.Length > 0)
            api.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var doc = Run(InputPolicy.Json(api, "https://api.github.com/repos/abzalzh/PoolDesk/releases/tags/v2.3.0", timeout.Token));
        var release = Updates.Parse(doc.RootElement, "1.1.2");
        Check(release?.Version == "2.3.0", "missing release fixture");
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PoolDesk/" + BuildInfo.Version);
        var file = Run(Updates.Download(client,release,null,timeout.Token));
        Check(InstallHistory.Sha(file) == "4EE1B3954FAD8EF00257F69CF614E1120A76AD92961FD3E5EE039887005E0E61","installer digest");
        Console.WriteLine("PASS GitHub metadata and pinned Setup SHA-256 via PoolDesk updater");
        return 0;
    }

    static void UpdateTests()
    {
        Test("release exact repository URL stable tag size digest and redirect checks",()=>{
            const string url="https://github.com/abzalzh/PoolDesk/releases/download/v2.5.0/PoolDesk-2.5.0-Setup.exe";
            byte[] data = "fixture"u8.ToArray();
            string sha=Convert.ToHexString(SHA256.HashData(data));
            JsonElement Info(string location,bool preview=false) => JsonSerializer.SerializeToElement(new {draft=false,prerelease=preview,
                tag_name="v2.5.0",body="notes",assets=new[]{new {name="PoolDesk-2.5.0-Setup.exe",browser_download_url=location,size=data.Length,digest="sha256:"+sha}}});
            Check(Updates.Parse(Info(url,true),"2.4.1")==null && Updates.Parse(Info(url),"2.5.0")==null,"prerelease/downgrade");
            Fails(()=>Updates.Parse(Info(url+"?x"),"2.4.1"));
            var release=Updates.Parse(Info(url),"2.4.1");
            var handler=new Handler{Send=_=>Task.FromResult(Reply(data))};
            using var http=new HttpClient(handler);
            Check(File.ReadAllBytes(Pump(Updates.Download(http,release,null,default))).SequenceEqual(data),"download");
            Fails(()=>Pump(Updates.Download(http,release with { Sha256=new string('0',64) },null,default)));
            handler.Send=_=>{var response=Reply(data,System.Net.HttpStatusCode.Found);response.Headers.Location=new Uri("https://example.invalid/");return Task.FromResult(response);};
            Fails(()=>Pump(Updates.Download(http,release,null,default)));
            Check(!Directory.EnumerateFiles(AppPaths.Root,"*.part",SearchOption.AllDirectories).Any(),"partial setup retained");
        });
        Test("shared cap across simultaneous transfers and cancellation",()=>{
            var control=new DownloadControl(); var watch=System.Diagnostics.Stopwatch.StartNew();
            Run(Task.Run(async()=>await Task.WhenAll(control.Throttle(65536,0.5m,default),control.Throttle(65536,0.5m,default))));
            Check(watch.ElapsedMilliseconds>=230,"cap not shared");
            using var cts=new CancellationTokenSource(30);
            Fails(()=>Run(Task.Run(()=>control.Throttle(1048576,0.1m,cts.Token))));
        });
        Test("bounded mirror checks, fallback order and Collector cache",()=>{
            var handler=new Handler{Send=r=>Task.FromResult(Reply("PK\x03\x04"u8.ToArray()))};
            using var http=new HttpClient(handler);
            Check(Pump(MirrorHealth.Check(http,"https://test/",default))!=null,"ZIP probe");
            handler.Send=_=>Task.FromResult(Reply("html"u8.ToArray()));
            Check(Pump(MirrorHealth.Check(http,"https://test/",default))==null,"accepted HTML");
            Check(MirrorHealth.Order(new(){"a","b","c"},new(){{"a",null},{"b",62},{"c",23}}).SequenceEqual(new[]{"c","b","a"}),"order");
            handler.Send=_=>{var r=Reply("{}"u8.ToArray());r.Content.Headers.ContentType=new("application/json");return Task.FromResult(r);};
            using var first=Pump(CollectorCache.Get(http,"https://test/cache",default));
            using var next=Pump(CollectorCache.Get(http,"https://test/cache",default));
            Check(handler.Requests==3,"redundant HTTP");
        });
    }
}

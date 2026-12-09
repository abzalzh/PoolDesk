using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;

partial class TestRunner
{
    static void FeatureCases()
    {
        Test("CSV and JSON preserve set IDs, slots and Unicode titles", () =>
        {
            string csv = Path.Combine(root, "pool.csv");
            File.WriteAllText(csv, "stage,slot,beatmapId,beatmapsetId,title,difficulty,stars\r\nSF,HD1,41,21,\"A, B ★\",Expert,5.25");
            var pool = PoolFiles.Read(csv); var m = pool.Stages[0].Maps.Single(); Check(m.Slot == "HD1" && m.Set == 21 && m.Song == "A, B ★", "CSV mismatch");
            string json = Path.Combine(root, "pool.json"); PoolFiles.Save(pool, json); var result = PoolFiles.Read(json); Check(result.Stages[0].Maps.Single().Stars == 5.25, "JSON mismatch"); Fails(() => PoolFiles.Read(json, false));
            Check(PoolFiles.Read(csv, false).SlotNames().Length == 0, "ordinary CSV exposed tournament slot");
        });
        Test("existing export and download survive conflicting contents", () =>
        {
            string f = Path.Combine(Dir("user-downloads"), "keep.osz"); var bytes = Encoding.UTF8.GetBytes("not owned by PoolDesk"); File.WriteAllBytes(f, bytes);
            var h = new Handler { Send = r => Task.FromResult(Reply(Array.Empty<byte>(), HttpStatusCode.NotFound)) };
            Fails(() => Pump(Task.Run(() => Queue(h).Fetch(f, 1, new() { Chart(1) }, new(), new(), default, (a, b, c) => { }, _ => { }))));
            Check(File.ReadAllBytes(f).SequenceEqual(bytes) && h.Requests == 0, "existing file was changed");
            var project = TrainingProject.Create("No overwrite"); Fails(() => project.WriteTo(f, false)); Check(File.ReadAllBytes(f).SequenceEqual(bytes), "training export overwrote file");
        });
        Test("refuse rollback after independent collection edit; ignore abandoned staging", () =>
        {
            string game = Dir("edited-after-install"); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>());
            var stage = new Stage { Name = "SF", Maps = new() { Chart(1) } }; var handler = new Handler { Send = r => Task.FromResult(Reply(Zip(1))) };
            var rec = Pump(Task.Run(() => new InstallEngine(new AppSettings { Attempts = 1 }, Queue(handler), () => { }).Run(new Pool { Name = "Tournament" }, stage, stage.Maps, game, Dir("after-cache"), "target", new(), new(), default, null)));
            CollectionStore.Mutate(game, 3, d => CollectionStore.Add(d, "target", new[] { "added-by-player" }), null, () => { });
            Fails(() => InstallHistory.Undo(rec, true, 3, () => { })); Check(CollectionStore.Load(game).Entries[0].Hashes.Count == 2 && Directory.Exists(rec.Folders[0].Path), "rollback touched modified collection");
            string songs = Path.Combine(game, "Songs"); string stale = Path.Combine(songs, "PoolDesk-42.staging"); Directory.CreateDirectory(stale); File.WriteAllBytes(Path.Combine(stale, "test.osu"), Map(42));
            Check(LocalInventory.Scan(songs, default, _ => { }).Exact(Chart(42)) == null, "unfinished extraction indexed");
        });
        Test("OAuth public grant, cache, rate limit, stable and lazer score observations", () =>
        {
            int requests = 0;
            const string scores = """[{"id":100,"user_id":42,"ruleset_id":0,"passed":true,"beatmap":{"id":1},"legacy_total_score":805000,"total_score":990000,"accuracy":0.987,"max_combo":210,"statistics":{"miss":1},"ended_at":"2026-11-29T10:00:00Z","mods":[{"acronym":"HD"}]},{"id":101,"user_id":42,"ruleset_id":0,"passed":true,"beatmap":{"id":1},"legacy_total_score":0,"total_score":875000,"accuracy":0.979,"max_combo":200,"statistics":{},"ended_at":"2026-11-29T11:00:00Z","mods":[]}]""";
            var handler = new Handler
            {
                Send = async r =>
                {
                    requests++; string json = scores;
                    if (r.Method == HttpMethod.Post) { Check((await r.Content.ReadAsStringAsync()).Contains("scope=public"), "scope"); json = "{\"access_token\":\"fixture-only\",\"token_type\":\"Bearer\",\"expires_in\":3600}"; }
                    else if (r.RequestUri.AbsolutePath.Contains("/43/")) { var limited = new HttpResponseMessage((HttpStatusCode)429); limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(1)); return limited; }
                    else Check(r.Headers.Authorization?.Scheme == "Bearer", "missing authorization");
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
                }
            };
            using var api = new OsuScores(handler); Pump(Task.Run(async () => { await api.Connect("7", "fixture-only"); return true; }));
            var data = Pump(Task.Run(() => api.Recent(42))); Pump(Task.Run(() => api.Recent(42))); Check(requests == 2, "cache miss");
            var member = new TeamMember { Name = "Player" }; var slot = new PracticeSlot { MapId = 1 }; var observations = OsuScores.Match(data, slot, member, 42);
            Check(observations.Count == 2 && observations[0].Scoring == "Stable ScoreV1" && observations[0].Score == 805000 && observations[1].Scoring == "osu!lazer" && observations[0].Accuracy == 98.7m && observations.All(a => a.ExternalId != "" && a.RetrievedAt.HasValue), "score profile");
            Fails(() => Pump(Task.Run(() => api.Recent(43)))); Fails(() => Pump(Task.Run(() => api.Recent(44)))); Check(requests == 3, "ignored API cooldown");
        });
        Test("interactive ordinary selection and local manager render from isolated Songs", () =>
        {
            string game = Dir("ui-game"); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>()); string songs = Path.Combine(game, "Songs"); Directory.CreateDirectory(songs);
            File.WriteAllBytes(Path.Combine(songs, "Artist - Track [Expert].osu"), Map(1)); AppSettings.Current.OsuFolder = game;
            string csv = Path.Combine(root, "ui-collection.csv"); File.WriteAllText(csv, "beatmapId,beatmapsetId,title,difficulty,stars,bpm,creator,status\r\n1,1,Artist — Track,Expert,5.2,180,Mapper,ranked\r\n2,1,Artist — Track,Hard,3.5,180,Mapper,ranked");
            CollectionStore.Mutate(game, 3, d => CollectionStore.Add(d, "Practice", new[] { LocalInventory.Md5(Map(1)) }), null, () => { });
            L.English = false; AppSettings.Current.Theme = "Light"; using var shell = new Shell { StartPosition = FormStartPosition.Manual, Location = new Point(-14000, -14000), ShowInTaskbar = false };
            shell.Show(); shell.Navigate(1); var collection = Descendants(shell).OfType<CollectionPage>().Single();
            Pump(AsValue(collection.LoadMaps(csv))); var grid = Descendants(collection).OfType<DataGridView>().Single();
            Check(grid.RowCount == 2, "source rows");
            var filter = Descendants(collection).OfType<TextBox>().Single(t => t.AccessibleName?.StartsWith("Трек") == true); filter.Text = "Expert";
            Descendants(collection).OfType<Button>().Single(b => b.Text == "Выбрать видимые").PerformClick(); filter.Clear(); Application.DoEvents();
            Check(grid.Rows.Cast<DataGridViewRow>().Count(r => Equals(r.Cells[0].Value, "☑")) == 1, "filter lost selection");
            Snap(shell, "collection-populated");
            shell.Navigate(3); var manager = Descendants(shell).OfType<ManagerPage>().Single(); var list = Descendants(manager).OfType<ListBox>().Single();
            var timeout = DateTime.UtcNow.AddSeconds(10); while (list.Items.Count == 0 && DateTime.UtcNow < timeout) { Application.DoEvents(); Thread.Sleep(12); }
            Check(list.Items.Count == 1, "manager discovery"); Snap(shell, "manager-populated");
            Console.WriteLine("UI physical DeviceDpi=" + shell.DeviceDpi);
            foreach (int dpi in new[] { 96, 120, 144, 192 })
            {
                using var form = new Shell { StartPosition = FormStartPosition.Manual, Location = new Point(-14000, -14000), ShowInTaskbar = false };
                form.Show(); form.Navigate(1); float factor = (float)dpi / form.DeviceDpi;
                form.Scale(new SizeF(factor, factor)); form.Size = new Size(1280, 720); Application.DoEvents();
                var table = Descendants(form).OfType<DataGridView>().First(g => g.Visible); Check(table.Height > 60 && table.Width > 300, "scaled viewport " + dpi); form.Close();
            }
            shell.Close(); AppSettings.Current.OsuFolder = "";
        });
        Test("50,000 ordinary difficulties, filter and virtual grid selection", () =>
        {
            string csv = Path.Combine(root, "large.csv");
            using (var writer = File.CreateText(csv))
            {
                writer.WriteLine("beatmapId,beatmapsetId,title,difficulty,stars");
                for (int i = 1; i <= 50000; i++) writer.WriteLine($"{i},{i},Track {i},Expert,5.5");
            }
            string game = Dir("large-game"); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>()); AppSettings.Current.OsuFolder = game;
            using var form = new Form { Size = new Size(1000, 680), StartPosition = FormStartPosition.Manual, Location = new Point(-14000, -14000), ShowInTaskbar = false };
            var page = new CollectionPage(); form.Controls.Add(page); form.Show();
            var watch = System.Diagnostics.Stopwatch.StartNew(); Pump(AsValue(page.LoadMaps(csv)));
            var table = Descendants(page).OfType<DataGridView>().Single(); Check(table.VirtualMode && table.RowCount == 50000, "large collection");
            var search = Descendants(page).OfType<TextBox>().First(t => t.AccessibleName?.StartsWith("Трек") == true); search.Text = "Track 49999"; Check(table.RowCount == 1, "large collection filter");
            Console.WriteLine("PERF 50000 CSV -> visible filtered row: " + watch.ElapsedMilliseconds + " ms"); form.Close(); AppSettings.Current.OsuFolder = "";
        });
        Test("shared persistent download job completes, reloads and records exact membership", () =>
        {
            string game = Dir("job-game"); string songs = Path.Combine(game, "Songs"); Directory.CreateDirectory(songs); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>());
            File.WriteAllBytes(Path.Combine(songs, "job.osu"), Map(1)); var plan = new BatchPlan { Name = "Job", Stage = "Solo", Root = game, Destination = Dir("job-cache"), Collection = "Selected", Maps = new() { Chart(1) } };
            var rec = Pump(Jobs.Run(plan, assertClosed: FixtureGuard(game))); var saved = Jobs.Read().Single(p => p.Id == plan.Id);
            Check(saved.State == "Completed" && rec.Skipped == 1 && saved.Receipt == rec.Id && rec.JobId == saved.Id && CollectionStore.Load(game).Entries.Single().Hashes.Single() == Chart(1).Checksum, "job persistence");
        });
    }
    static async Task<bool> AsValue(Task task) { await task; return true; }
}

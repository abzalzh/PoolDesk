using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;

partial class TestRunner
{
    sealed class Callback : IProgress<TransferProgress>
    {
        readonly Action<TransferProgress> callback;
        internal Callback(Action<TransferProgress> callback) { this.callback = callback; }
        public void Report(TransferProgress value) => callback(value);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    static void Snap(Form f, string name)
    {
        using var b = new Bitmap(f.Width, f.Height);
        // DrawToBitmap reverses sibling order for overlapping WinForms controls.
        if (name.Contains("menu"))
        {
            using var g = Graphics.FromImage(b);
            var dc = g.GetHdc();
            try { Check(PrintWindow(f.Handle, dc, 2), "menu capture"); }
            finally { g.ReleaseHdc(dc); }
        }
        else f.DrawToBitmap(b, new Rectangle(Point.Empty, f.Size));
        b.Save(Path.Combine(root, name + ".png"));
    }
    static IEnumerable<Control> Descendants(Control c) => c.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));
    static double Contrast(Color x, Color y)
    {
        double L(Color c) { double F(byte v) { double n = v / 255d; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); } return .2126 * F(c.R) + .7152 * F(c.G) + .0722 * F(c.B); }
        double a = L(x), b = L(y); return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
    static T Pump<T>(Task<T> task) { while (!task.IsCompleted) { Application.DoEvents(); Thread.Sleep(8); } return task.GetAwaiter().GetResult(); }
    static void WorkspaceCases(bool live)
    {
        Test("bounded HTTP content type, declared size, invalid schema and truncated membership", () =>
        {
            var h = new Handler { Send = r => Task.FromResult(Reply(Encoding.UTF8.GetBytes("{}"))) };
            var client = new HttpClient(h); Fails(() => Run(InputPolicy.Json(client, "https://fixture/", default)));
            h.Send = r => { var resp = Reply(Array.Empty<byte>()); resp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json"); resp.Content.Headers.ContentLength = InputPolicy.JsonLimit + 1; return Task.FromResult(resp); };
            Fails(() => Run(InputPolicy.Json(client, "https://fixture/", default)));
            Fails(() => Pool.ParseTournament("{\"rounds\":{}}")); Fails(() => Pool.ParseTournament("{x"));
            using var meta = JsonDocument.Parse("{\"name\":\"test\",\"beatmapCount\":2}"); using var maps = JsonDocument.Parse("{\"beatmaps\":[],\"beatmapsets\":[]}");
            Fails(() => Pool.CollectionData(meta.RootElement, maps.RootElement));
        });
        Test("ordinary source preserves difficulty membership without slots", () =>
        {
            using var meta = JsonDocument.Parse("{\"name\":\"aim\",\"beatmapCount\":2}");
            using var docs = JsonDocument.Parse("{\"beatmapsets\":[{\"id\":1,\"artist\":\"a\",\"title\":\"b\"}],\"beatmaps\":[{\"id\":1,\"beatmapset_id\":1,\"version\":\"A\",\"difficulty_rating\":1.2},{\"id\":2,\"beatmapset_id\":1,\"version\":\"B\"}]}");
            var p = Pool.CollectionData(meta.RootElement, docs.RootElement); Check(!p.Tournament && p.SlotNames().Length == 0 && p.Stages[0].Maps.Count == 2, "ordinary model");
            string archive = Path.Combine(root, "two.osz"); File.WriteAllBytes(archive, Zip(1)); using (var z = ZipFile.Open(archive, ZipArchiveMode.Update)) { using var s = z.CreateEntry("two.osu").Open(); s.Write(Map(2)); }
            string game = Dir("two-game"); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>());
            var h = new Handler { Send = r => Task.FromResult(Reply(File.ReadAllBytes(archive))) };
            var receipt = Pump(Task.Run(() => new InstallEngine(new AppSettings { Attempts = 1 }, Queue(h), () => { }).Run(p, p.Stages[0], p.Stages[0].Maps.Take(1).ToList(), game, Dir("two-cache"), "aim", new LocalInventory(), new DownloadControl(), default, null)));
            Check(receipt.CollectionCommitted && CollectionStore.Load(game).Entries.Single().Hashes.SequenceEqual(new[] { LocalInventory.Md5(Map(1)) }), "membership included unselected difficulty");
            Check(Directory.GetFiles(Path.Combine(game, "Songs"), "*.osu", SearchOption.AllDirectories).Length == 1, "extra difficulty extracted");
        });
        Test("archive directory bounds, duplicate entries and selected checksum at commit", () =>
        {
            string dupe = Path.Combine(root, "duplicate.osz"); File.WriteAllBytes(dupe, Zip(1)); using (var z = ZipFile.Open(dupe, ZipArchiveMode.Update)) z.CreateEntry("MAP.osu");
            Fails(() => Pool.Inspect(dupe, Array.Empty<int>()));
            string bad = Path.Combine(root, "limit.osz"); byte[] data = Zip(1); data[^12] = 255; data[^11] = 255; File.WriteAllBytes(bad, data); Fails(() => Pool.Inspect(bad, Array.Empty<int>()));
            var wrong = Chart(1); wrong.Checksum = new string('0', 32); string archive = Path.Combine(root, "checksum.osz"); File.WriteAllBytes(archive, Zip(1));
            Fails(() => InstallHistory.Extract(archive, Dir("bad-commit"), 1, new List<Chart> { wrong }, new(), default, () => { }));
        });
        Test("cancelled install records file state and reversible collection boundary", () =>
        {
            var cts = new CancellationTokenSource(); string game = Dir("cancel-game"); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>());
            var stage = new Stage { Name = "F", Maps = new() { Chart(1), Chart(2) } }; var h = new Handler { Send = r => Task.FromResult(Reply(Zip(int.Parse(r.RequestUri.Segments.Last())))) };
            var progress = new Callback(p => { if (p.Done == 1) cts.Cancel(); });
            var rec = Pump(Task.Run(() => new InstallEngine(new AppSettings { ParallelDownloads = 1, Attempts = 1 }, Queue(h), () => { }).Run(new Pool { Name = "cancel" }, stage, stage.Maps, game, Dir("cancel-cache"), "cancel", new(), new(), cts.Token, progress)));
            Check(rec.State == "Cancelled" && !rec.CollectionCommitted && rec.Folders.Count == 1, "cancel manifest");
            InstallHistory.Undo(rec, true, 3, () => { }); Check(!Directory.Exists(rec.Folders[0].Path), "rollback");
        });
        Test("manager compares preview, backup and export round trip, refuses overwrites", () =>
        {
            string dir = Dir("manager"); CollectionStore.Mutate(dir, 3, d => CollectionStore.Add(d, "first", new[] { "one" }), null, () => { });
            var before = CollectionStore.Load(dir); var altered = CollectionStore.Read(CollectionStore.Write(before)); altered.Entries[0].Name = "renamed";
            CollectionStore.ReplaceSnapshot(dir, before, altered, () => { }); Fails(() => CollectionStore.ReplaceSnapshot(dir, before, altered, () => { }));
            var backup = Directory.GetFiles(dir, "*.bak").Single(); Check(CollectionStore.Read(File.ReadAllBytes(backup)).Entries[0].Name == "first", "backup missing");
            string export = Path.Combine(root, "export.db"); CollectionStore.Export(export, CollectionStore.Write(altered)); Fails(() => CollectionStore.Export(export, CollectionStore.Write(before)));
            Check(CollectionStore.Read(File.ReadAllBytes(export)).Entries[0].Name == "renamed", "existing export overwritten");
            CollectionStore.ReplaceSnapshot(dir, altered, before, () => { }); Check(CollectionStore.Load(dir).Entries[0].Name == "first", "restore");
        });
        Test("training package, archived slots, scores and median", () =>
        {
            var p = TrainingProject.Create("BOOT"); var stage = new Stage { Name = "SF", Maps = new() { Chart(1), Chart(2) } }; var pool = new Pool { Name = "BOOT", Stages = new() { stage } };
            p.ImportPool(pool); string first = p.Slots[0].Id;
            p.Attempts.Add(new Attempt { SlotId = first, PlayerId = p.Players[0].Id, Accuracy = 98.5m, Score = 908123, Scoring = "osu!lazer", Mods = "HD", Combo = 150, Misses = 1 }); p.Save();
            stage.Maps.RemoveAt(0); p.ImportPool(pool); p.Save(); var read = TrainingProject.Read(p.FileName);
            Check(read.Revision == 2 && read.Slots.Single(s => s.Id == first).Archived && read.Attempts.Single().Scoring == "osu!lazer", "lost history");
            Check(TrainingProject.Median(new decimal[] { 1, 2, 17, 95 }) == 9.5m, "median");
            Check(read.Consistency(2, 0) != read.Consistency(3, 0) && read.Consistency(3, 0) != read.Consistency(8, 0) &&
                  read.Consistency(8, 0.75m) != read.Consistency(8, 0.76m), "consistency boundaries");
            read.Attempts[0].Score = -1; Fails(read.Validate);
        });
        Test("palette contrast and external links", () =>
        {
            foreach (var p in new[] { Palette.Light, Palette.Dark, Palette.Purple })
            {
                foreach (var bg in new[] { p.Canvas, p.Surface, p.Raised, p.Selected }) Check(Contrast(bg, p.Text) >= 4.5 && Contrast(bg, p.Muted) >= 4.5, "body contrast");
                Check(Contrast(p.Accent, p.OnAccent) >= 4.5, "accent contrast");
            }
            Check(Privacy.AllowedLink("https://osu.ppy.sh/beatmaps/123") && !Privacy.AllowedLink("file:///C:/file") && !Privacy.AllowedLink("https://example.com"), "links");
            Check(!Privacy.Redact("Bearer private-value").Contains("private-value"), "log redaction");
            Check(SupportTools.IsNewer(new Version(2, 0, 0), "2.0.0-preview.1") && !SupportTools.IsNewer(new Version(2, 0, 0), "2.0.0"), "release ordering");
        });
        Test("shell navigation, ordinary controls, all themes and keyboard-friendly menu", () =>
        {
            AppSettings.Current.Motion = false; AppSettings.Current.OsuFolder = ""; L.English = false;
            using var shell = new Shell { StartPosition = FormStartPosition.Manual, Location = new Point(-14000, -14000), ShowInTaskbar = false }; shell.Show(); Application.DoEvents();
            foreach (var theme in new[] { "Dark", "Light", "Purple", "System" })
            {
                AppSettings.Current.Theme = theme; ThemeManager.Apply(shell); shell.Navigate(0); Application.DoEvents(); Snap(shell, "home-" + theme);
                shell.ToggleMenu(); Application.DoEvents();
                var drawer = (FlowLayoutPanel)typeof(Shell).GetField("drawer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(shell);
                var first = drawer.Controls.OfType<Button>().First();
                Check(drawer.Left == 0 && Math.Abs(drawer.ClientSize.Width - first.Right - first.Left) <= 3, "balanced menu gutters");
                Check(shell.CaptionActions.Controls.OfType<CaptionButton>().All(b => b.BackColor == shell.CaptionActions.Parent.BackColor), "caption matches title bar");
                if (theme == "Light" || theme == "Dark") Snap(shell, "menu-" + theme);
                shell.ToggleMenu();
                if (theme == "Dark")
                {
                    AppSettings.Current.Motion = true;
                    shell.Navigate(1);
                    shell.ToggleMenu();
                    int width = drawer.Width, previous = drawer.Left;
                    long until = Environment.TickCount64 + 1500;
                    while (drawer.Left < 0 && Environment.TickCount64 < until)
                    {
                        Application.DoEvents();
                        Check(drawer.Width == width && drawer.Left >= previous, "drawer moved backwards or resized");
                        previous = drawer.Left;
                        Thread.Sleep(5);
                    }
                    Check(drawer.Visible && drawer.Left == 0 && drawer.Parent.Controls.GetChildIndex(drawer) == 0, "menu did not finish opening");
                    Snap(shell, "collection-menu");
                    shell.ToggleMenu();
                    AppSettings.Current.Motion = false;
                }
                foreach (int i in new[] { 1, 2, 3, 4, 5 })
                {
                    shell.Navigate(i); Application.DoEvents();
                    var visible = Descendants(shell).Where(c => c.Visible).ToArray();
                    Check(visible.OfType<Label>().Any() && visible.OfType<Button>().Any(), "empty workspace " + i);
                    if (i == 1) Check(!visible.OfType<DataGridView>().SelectMany(g => g.Columns.Cast<DataGridViewColumn>()).Any(c => c.HeaderText == "Слот"), "tournament chrome on ordinary collection");
                    if (theme == "Light") Snap(shell, "screen-" + i);
                }
            }
            foreach (var sz in new[] { new Size(760, 540), new Size(1024, 675), new Size(1280, 720), new Size(1920, 1080) }) { shell.Size = sz; shell.Navigate(1); Application.DoEvents(); Check(Descendants(shell).OfType<DataGridView>().First(g => g.Visible).Height > 60, "grid collapsed " + sz); }
            shell.Close();
        });
        if (live) Test("live Collector metadata and selected mirror install into isolated fixture", () =>
        {
            var pool = Pump(Pool.Load(Pool.ExampleCollection)); var tour = Pump(Pool.Load("https://osucollector.com/tournaments/73")); Check(pool.Stages[0].Maps.Count > 0 && tour.Stages.Count > 0, "live sources");
            var map = pool.Stages[0].Maps.Where(m => m.Available && m.Checksum?.Length == 32 && m.Mode == "osu" && m.Length > 40 && m.Length < 100).OrderBy(m => m.Set).ThenBy(m => m.Id).First();
            var game = Dir("live-game"); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>());
            var settings = new AppSettings { Attempts = 1, ParallelDownloads = 1, Mirrors = new() { "Sayobot", "Catboy", "Nerinyan" } };
            using var liveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var receipt = Pump(Task.Run(() => new InstallEngine(settings, assertClosed: FixtureGuard(game)).Run(pool, pool.Stages[0], new List<Chart> { map }, game, Dir("live-cache"), "Selected", new(), new(), liveTimeout.Token, null)).WaitAsync(TimeSpan.FromSeconds(125)));
            Console.WriteLine("LIVE collection=" + pool.Stages[0].Maps.Count + " stages=" + tour.Stages.Count + " requested=" + map.Id + " sourceChecksum=" + map.Checksum + " outcome=" + receipt.State + " " + string.Join(" ", receipt.Errors));
            Check(receipt.CollectionCommitted && CollectionStore.Load(game).Entries.Single().Hashes.Single() == map.Checksum, "live exact install");
        });
    }
}

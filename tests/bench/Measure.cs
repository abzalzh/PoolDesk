using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
class Probe
{
    [STAThread] static void Main(string[] args) => TestRunner.Measure(args);
}
partial class TestRunner
{
    [DllImport("user32")] static extern int GetGuiResources(IntPtr process, int type);
    static T FieldOf<T>(object o, string name) => (T)o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
    internal static void Measure(string[] args)
    {
        if (args.Length == 0 || Directory.Exists(args[0]) || File.Exists(args[0]))
            throw new ArgumentException("Choose a new output directory for the fixtures and screenshots.");
        Control.CheckForIllegalCrossThreadCalls = true;
        Application.SetHighDpiMode(args.Contains("96") ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        void Ready(object sender, EventArgs e)
        {
            Application.Idle -= Ready;
            try { RunWork(args); }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            finally { Application.ExitThread(); }
        }
        Application.Idle += Ready;
        Application.Run();
    }
    static void RunWork(string[] args)
    {
        root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root); AppPaths.Root = Dir("state"); Ratings.CacheDirectory = Dir("rating-cache");
        string game = Dir("game"), songs = Dir("game/Songs");
        File.WriteAllText(Path.Combine(game, "osu!.exe"), "");
        AppSettings.Current = new AppSettings { Theme = "Dark", OsuFolder = game, Motion = false }; L.English = args.Contains("en");
        var names = new[] { "home", "collection", "tournament", "manager", "practice", "downloads" };
        using var p = Process.GetCurrentProcess();
        void Wait(int ms = 40) { var w = Stopwatch.StartNew(); do { Application.DoEvents(); Thread.Sleep(3); } while (w.ElapsedMilliseconds < ms); }
        double Time(string key, Action op, int n = 1)
        {
            var ms = new double[n]; for (int i = 0; i < n; i++) { var sw = Stopwatch.StartNew(); op(); ms[i] = sw.Elapsed.TotalMilliseconds; }
            double m = ms.Order().ElementAt(n / 2); Console.WriteLine($"{key}: {m:F2} ms ({n})"); return m;
        }
        void Resources(string name) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); p.Refresh(); Console.WriteLine($"{name}: WS {p.WorkingSet64 / 1048576d:F1} MiB private {p.PrivateMemorySize64 / 1048576d:F1} MiB GDI {GetGuiResources(p.Handle, 0)} USER {GetGuiResources(p.Handle, 1)}"); }
        Shell shell = null;
        Time("shell.show", () => { shell = new Shell { StartPosition = FormStartPosition.Manual, Location = new Point(-15000, -15000), ShowInTaskbar = false }; shell.Show(); Application.DoEvents(); });
        Console.WriteLine("dpi=" + shell.DeviceDpi); shell.Size = new Size(1366, 768); Wait(200);
        Wait(2500); Resources("home"); p.Refresh(); var cpu = p.TotalProcessorTime; var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < 4000) { Application.DoEvents(); Thread.Sleep(30); }
        p.Refresh(); Console.WriteLine($"idle one core {(p.TotalProcessorTime - cpu).TotalMilliseconds / t.Elapsed.TotalMilliseconds * 100:F2}%");
        Snap(shell, "first");
        string[] titles = { "Lumen • Aurora", "Signal & Noise", "流星 — 夜空の向こう", "Северный ветер", "Blue Station", "Orchid / Nightfall", "Silhouette", "Весна & 秋", "Afterimage", "Distant lights", "Coastline", "Under the stars", "Daybreak", "Песня с очень длинным названием & 星の海 — extended version" };
        Chart Demo(int i)
        {
            Chart m = Chart(i); m.Song = titles[(i - 1) % titles.Length]; m.Creator = "Demo"; m.Slot = new[] { "NM1", "NM2", "NM3", "NM4", "HD1", "HD2", "HR1", "HR2", "DT1", "DT2", "FM1", "FM2", "TB1", "ALT1" }[(i - 1) % 14]; m.Difficulty = "Expert"; m.BPM = 165 + i % 60; m.Length = 95 + i % 90; m.AR = 9; m.CS = 4; m.HP = 5; m.OD = 8; m.Mode = "osu"; m.ModStars = m.Stars = m.BaseStars = 5 + i % 22 / 11d; return m;
        }
        var stage = new Stage { Name = "Semifinals", Maps = Enumerable.Range(1, 14).Select(Demo).ToList() };
        var pool = new Pool { Name = "Winter Cup • 2026", Tournament = true, Source = "https://osucollector.com/tournaments/73", Stages = new() { stage } };
        var project = TrainingProject.Create("Winter Cup • Solo"); project.ImportPool(pool); project.Players[0].Name = "Player";
        for (int i = 0; i < 5; i++) project.Attempts.Add(new Attempt { SlotId = project.Slots[0].Id, PlayerId = project.Players[0].Id, Score = 910134 - i * 9200, Accuracy = 98.12m - i * .61m, Combo = 723 - i * 18, Misses = i, Time = new DateTimeOffset(2026, 12, 1, 12, i, 0, TimeSpan.Zero) });
        project.Save(); new BatchPlan { Name = pool.Name, Stage = stage.Name, Maps = stage.Maps, State = "Completed", Root = game, Destination = Dir("cache") }.Save();
        RecentPool.Record(new Pool { Name = "Reading & Control", Source = "https://osucollector.com/collections/123" }); RecentPool.Record(pool);
        string file = Path.Combine(root, "Control & Accuracy.csv");
        File.WriteAllLines(file, new[] { "beatmapId,beatmapsetId,title,difficulty,stars,creator,bpm,length,checksum" }.Concat(stage.Maps.Select(m => FormattableString.Invariant($"{m.Id},{m.Set},{m.Song},Expert,{m.Stars},Demo,{m.BPM},{m.Length},{m.Checksum}"))));
        for (int i = 1; i <= 6; i++) File.WriteAllBytes(Path.Combine(songs, $"{i} - {titles[i - 1].Replace('/', '-')}.osu"), Map(i));
        File.WriteAllBytes(Path.Combine(songs, "seven.osz"), Zip(7));
        File.WriteAllText(Path.Combine(songs, "eight.osu"), System.Text.Encoding.UTF8.GetString(Map(8)) + "\n");
        CollectionStore.Mutate(game, 3, d => CollectionStore.Add(d, "Semifinals", stage.Maps.Select(m => m.Checksum)), null, FixtureGuard(game));
        var pages = FieldOf<Control[]>(shell, "screens"); var tournament = (Window)pages[2];
        shell.Navigate(1); var col = (CollectionPage)pages[1]; Pump(AsValue(col.LoadMaps(file)));
        shell.Navigate(2); tournament.PresentPool(pool); var table = FieldOf<DataGridView>(tournament, "list"); table.CurrentCell = table.Rows[0].Cells[0]; table.Rows[0].Selected = true;
        for (int i = 3; i < 6; i++) { shell.Navigate(i); Wait(140); }
        for (int i = 0; i < 6; i++) { shell.Navigate(i); if (i == 0) Pump(AsValue(((HomePage)pages[0]).RefreshRecent())); Wait(150); Snap(shell, names[i]); }
        void Dialog(Form f, string name = null, float scale = 1, int maxWidth = 0, int maxHeight = 0)
        {
            using (f)
            {
                f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-15000, -15000); f.ShowInTaskbar = false; f.Show(); Application.DoEvents();
                if (scale != 1) f.Scale(new SizeF(scale, scale));
                if (maxWidth > 0) { f.MinimumSize = Size.Empty; f.Size = new Size(Math.Min(maxWidth, f.Width), Math.Min(maxHeight, f.Height)); Application.DoEvents(); }
                if (name != null) Snap(f, name); f.Close();
            }
        }
        Dialog(new SettingsDialog(), "settings"); Dialog(((TrainingPage)pages[4]).CreatePlanner(), "planner");
        Dialog(new StageCheck(stage, LocalInventory.Scan(songs, default, _ => { }), 0), "check");
        if (args.Contains("matrix"))
        {
            int logical = int.TryParse(args.Last(), out var scale) ? scale : shell.DeviceDpi;
            float factor = (float)logical / shell.DeviceDpi;
            if (factor != 1) shell.Scale(new SizeF(factor, factor));
            Console.WriteLine($"target {logical} factor {factor}");
            foreach (string theme in Palette.Themes)
            {
                AppSettings.Current.Theme = theme; ThemeManager.Apply(shell); Wait();
                foreach (var size in new[] { (760, 530), (1024, 600), (1280, 720), (1366, 768), (1920, 1080), (2560, 1440) })
                {
                    shell.MinimumSize = Size.Empty; shell.Size = new Size(size.Item1, size.Item2);
                    for (int i = 0; i < 6; i++)
                    {
                        shell.Navigate(i); Wait(i == 0 ? 110 : 32);
                        var g = Descendants(pages[i]).OfType<DataGridView>().FirstOrDefault(c => c.Visible);
                        if (g != null && (g.Height < 70 || g.Width < 300)) Console.WriteLine($"small table {theme} {size} {names[i]} {g.Size}");
                        Snap(shell, $"{theme}-{size.Item1}-{names[i]}");
                    }
                    var prefix = theme + "-" + size.Item1 + "-";
                    void TestDialog(Form f, string name) => Dialog(f, prefix + name, factor, size.Item1, size.Item2);
                    TestDialog(new HistoryDialog(), "history"); TestDialog(new SettingsDialog(), "settings");
                    TestDialog(((TrainingPage)pages[4]).CreatePlanner(), "planner");
                    TestDialog(new StageCheck(stage, LocalInventory.Scan(songs, default, _ => { }), 0), "check");
                }
            }
            shell.Close(); return;
        }
        Resources("before dialogs"); Time("settings", () => Dialog(new SettingsDialog()), 15); Resources("after dialogs");
        Time("6 pages", () => { for (int i = 0; i < 6; i++) { shell.Navigate(i); Application.DoEvents(); } }, 5);
        shell.Navigate(2);
        var big = new Pool { Name = "Big", Tournament = true, Stages = new() { new Stage { Name = "Big", Maps = Enumerable.Range(1, 1000).Select(Demo).ToList() } } };
        Time("tournament.1000", () => { tournament.PresentPool(big); Application.DoEvents(); }, 3);
        using (var b = new Bitmap(table.Width, table.Height)) Time("grid.paint", () => table.DrawToBitmap(b, table.ClientRectangle), 9);
        shell.Navigate(1);
        string large = Path.Combine(root, "large.csv"); File.WriteAllLines(large, new[] { "beatmapId,beatmapsetId,title,difficulty,stars" }.Concat(Enumerable.Range(1, 50000).Select(i => $"{i},{i},Track {i},Expert,5.5")));
        Time("csv.50000", () => Pump(AsValue(col.LoadMaps(large))));
        Time("csv.parse", () => PoolFiles.Read(large, false));
        var search = FieldOf<TextBox>(col, "search");
        FieldOf<DataGridView>(col, "grid").Focus();
        Time("filter.50000.pair", () => { search.Text = "Track 49999"; Application.DoEvents(); Check(FieldOf<DataGridView>(col, "grid").RowCount == 1, "filter state"); search.Clear(); Application.DoEvents(); }, 5);
        Resources("large"); shell.Close();
        string lib = Dir("library"); for (int i = 1; i <= 1000; i++) File.WriteAllBytes(Path.Combine(lib, i + ".osu"), Map(i));
        Time("index.1000.cold", () => LocalInventory.Scan(lib, default, _ => { })); Time("index.1000.warm", () => LocalInventory.Scan(lib, default, _ => { }), 5);
    }
}

using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

partial class TestRunner
{
    static void PolishCases()
    {
        Test("stage check distinguishes archives, checksums, ID-only copies and unknown slots", () =>
        {
            var stage = new Stage { Name = "Semifinals & Finals" };
            var library = new LocalInventory();
            string[] names = { "Northern Lights", "Orbit", "Afterglow", "Moonrise", "Rain", "Unknown" };
            string[] slots = { "NM1", "NM2", "HD1", "HR1", "DT1", "TB1" };
            for (int i = 0; i < slots.Length; i++)
            {
                var map = Chart(i + 1); map.Song = names[i]; map.Slot = slots[i];
                stage.Maps.Add(map);
                if (i < 4) library.Maps.Add(new LocalMap { Id = map.Id, Hash = i == 3 ? new string('a', 32) : map.Checksum.ToUpperInvariant(), Path = i == 2 ? "archive.osz" : "file.osu" });
            }
            stage.Maps[1].Checksum = null;
            stage.Maps[5].Id = 0;
            var lookup = library.Maps.ToLookup(x => x.Id);
            Check(stage.Maps.Select(m => StageTools.Inspect(m, lookup)).SequenceEqual(new[] {
                MapState.Verified, MapState.IdOnly, MapState.Archive, MapState.Different, MapState.Missing, MapState.Unresolved }), "wrong stage state");
            using var report = new StageCheck(stage, library, 0) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-14000, -14000) };
            report.Show(); Application.DoEvents();
            var grid = Descendants(report).OfType<DataGridView>().Single();
            Check(grid.Height > 100 && grid.RowCount == 6, "report grid collapsed");
            Snap(report, "stage-check");
            Descendants(report).OfType<CheckBox>().Single().Checked = true;
            Check(grid.RowCount == 4 && stage.Maps.Count == 6, "issues filter");
            report.Close();
        });
        Test("share preserves repeated slots without injecting lines or mentions", () =>
        {
            var first = Chart(1); first.Song = "A & B\r\n@everyone";
            var next = Chart(1); next.Slot = "HD1";
            var unknown = new Chart { Slot = "TB" };
            var text = StageTools.Share(new[] { first, next, unknown });
            var rows = text.Split(Environment.NewLine);
            Check(rows.Length == 3 && rows[1].StartsWith("HD1") && rows[0].Contains("A & B") && !text.Contains("@everyone"), "bad lines");
            Check(rows[0].EndsWith("<https://osu.ppy.sh/beatmaps/1>") && !rows[2].Contains("https:"), "bad links");
        });
        Test("planner compares like scores only, with project thresholds and selected player", () =>
        {
            var p = TrainingProject.Create("Solo");
            p.MinSamples = 2; p.EstablishedSamples = 4; p.AccuracyMadLimit = 1;
            void Add(string player, string mods, decimal accuracy) =>
                p.Attempts.Add(new Attempt { PlayerId = player, SlotId = "NM1", Mods = mods, Accuracy = accuracy });
            Add("A", "HD", 91); Add("A", "NM", 99);
            Add("B", "NM", 90); Add("B", "NM", 90); Add("B", "NM", 98); Add("B", "NM", 98);
            Check(p.PracticeSummary(false, "A")["NM1"] == (2, TrainingProject.Focus.Few), "mixed players or mods");
            Check(p.PracticeSummary(true, null)["NM1"] == (6, TrainingProject.Focus.Volatile), "lost team spread");
            p.AccuracyMadLimit = 4;
            Check(p.PracticeSummary(true, null)["NM1"].focus == TrainingProject.Focus.Other, "threshold not inclusive");
            Check(p.PracticeSummary(false, "C").Count == 0, "wrong player");
        });
        Test("planner filters unplayed and low-sample slots and excludes archived maps", () =>
        {
            var p = TrainingProject.Create("Weekend Cup");
            foreach (string slot in new[] { "NM1", "HD1", "HR1", "DT1" })
                p.Slots.Add(new PracticeSlot { Slot = slot, Stage = "SF", MapId = p.Slots.Count + 1, Title = "Orbit", Difficulty = "Hard", Archived = slot == "DT1" });
            for (int i = 0; i < 4; i++)
                p.Attempts.Add(new Attempt { PlayerId = p.Players[0].Id, SlotId = p.Slots[i == 0 ? 1 : 2].Id, Accuracy = 96 });
            p.Save();
            using var page = new TrainingPage(() => null);
            page.SelectProject(p.Id);
            using var planner = page.CreatePlanner();
            planner.StartPosition = FormStartPosition.Manual; planner.Location = new Point(-14000, -14000); planner.ShowInTaskbar = false;
            planner.Show(); Application.DoEvents();
            var grid = Descendants(planner).OfType<DataGridView>().Single();
            var filter = Descendants(planner).OfType<ComboBox>().Single();
            Check(grid.RowCount == 3, "archived slot in planner");
            filter.SelectedIndex = 1;
            Check(grid.RowCount == 2 && ((PracticeSlot)grid.Rows[0].Tag).Slot == "NM1", "wrong practice queue");
            Snap(planner, "practice-queue");
            filter.SelectedIndex = 2;
            Check(grid.RowCount == 1 && ((PracticeSlot)grid.Rows[0].Tag).Slot == "NM1", "unplayed filter");
            filter.SelectedIndex = 3;
            Check(grid.RowCount == 1 && ((PracticeSlot)grid.Rows[0].Tag).Slot == "HD1", "low sample filter");
            planner.Close();
        });
        Test("map details omit unknown stats and preserve Unicode and ampersands", () =>
        {
            var map = Chart(1); map.Creator = "A & B ★";
            Check(Window.MapStats(map).Contains(map.Creator), "no creator fallback");
            map.BPM = 180; map.Length = 125;
            Check(Window.MapStats(map) == "BPM 180   ·   2:05", "partial stats");
        });
        Test("refreshing Songs updates a live presence filter without losing checked maps", () =>
        {
            string game = Dir("refresh-game");
            string songs = Path.Combine(game, "Songs");
            Directory.CreateDirectory(songs);
            File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>());
            string csv = Path.Combine(root, "refresh.csv");
            File.WriteAllText(csv, "beatmapId,beatmapsetId,title,difficulty\n1,1,Song,Hard");
            string previous = AppSettings.Current.OsuFolder;
            try
            {
                AppSettings.Current.OsuFolder = game;
                using var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-14000, -14000), ShowInTaskbar = false, Size = new Size(1050, 700) };
                var page = new CollectionPage(); form.Controls.Add(page); form.Show();
                Pump(AsValue(page.LoadMaps(csv)));
                var controls = Descendants(page).ToList();
                var filter = controls.OfType<ComboBox>().Single(c => c.Items.Contains(DeskUI.T("Отсутствуют", "Missing")));
                var grid = controls.OfType<DataGridView>().Single();
                filter.SelectedIndex = 2;
                controls.OfType<Button>().Single(b => b.Text == DeskUI.T("Выбрать видимые", "Select visible")).PerformClick();
                Check(grid.RowCount == 1, "expected a missing map");
                File.WriteAllBytes(Path.Combine(songs, "new.osu"), Map(1));
                Pump(AsValue(page.RefreshLibrary(game)));
                Check(!page.Working && grid.RowCount == 0, "presence filter not reapplied");
                filter.SelectedIndex = 1;
                Check(grid.RowCount == 1 && Equals(grid.Rows[0].Cells[0].Value, "☑"), "selection lost after scan");
                form.Close();
            }
            finally { AppSettings.Current.OsuFolder = previous; }
        });
        Test("collection reset restores sort and combined search, disposal is repeatable", () =>
        {
            var page = new CollectionPage { Size = new Size(1240, 680) };
            var source = Path.Combine(root, "reset-sort.csv");
            File.WriteAllText(source, "beatmapId,beatmapsetId,title,difficulty,stars\n12,34,One,Hard,4\n56,78,Two,Easy,2");
            Pump(AsValue(page.LoadMaps(source)));
            var sort = Descendants(page).OfType<ComboBox>().Single(c => c.Items.Contains("★ ↑"));
            sort.SelectedIndex = 1;
            var reset = Descendants(page).OfType<Button>().Single(b => b.Text == DeskUI.T("Сбросить", "Reset"));
            reset.PerformClick();
            Check(sort.SelectedIndex == 0 && Descendants(page).OfType<DataGridView>().Single()[1, 0].Value.ToString() == "Two", "sort not reset");
            var map = Chart(123); map.Creator = "Mapper";
            Check(map.Matches(new[] { "mapper", "123", "Off" }) && !map.Matches(new[] { "Mapper", "999" }), "combined match");
            page.Dispose(); page.Dispose();
        });
    }
}

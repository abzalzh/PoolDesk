using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class TestRunner
{
    static void Until(Func<bool> ready)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!ready() && DateTime.UtcNow < deadline) { Application.DoEvents(); Thread.Sleep(10); }
        Check(ready(), "UI did not reach the expected state");
    }

    static void ReleaseCases()
    {
        Test("recent source identity survives renames and routes to the correct workspace", () =>
        {
            RecentPool.Record(new Pool { Name = "Old name", Source = "https://www.osucollector.com/tournaments/73/old" });
            RecentPool.Record(new Pool { Name = "6 Digit World Cup", Source = "https://osucollector.com/tournaments/73" });
            RecentPool.Record(new Pool { Name = "Aim Control / Tech / Alt / Read", Source = Pool.ExampleCollection });
            var recent = RecentPool.Read();
            Check(recent[0].PageIndex == 1 && recent[1].PageIndex == 2 && recent.Count(p => p.Url.Contains("/73")) == 1, "source history");
            Check(!Pool.TrySource("https://example.org/collections/1", out _, out _), "unrelated URL");
        });
        Test("training conflicts, previous revision, export and independent imported copy", () =>
        {
            var project = TrainingProject.Create("Practice"); project.Save();
            var first = TrainingProject.Read(project.FileName); var second = TrainingProject.Read(project.FileName);
            first.Name = "Saturday practice"; first.Save();
            second.Name = "Another edit"; Fails(second.Save);
            Check(TrainingProject.Read(project.FileName).Name == first.Name && TrainingProject.Read(project.FileName + ".bak").Name == "Practice", "newest result or backup lost");
            var export = Path.Combine(root, "unsaved-practice.json"); second.WriteTo(export, false);
            var imported = TrainingProject.Read(export); imported.Id = Guid.NewGuid().ToString("N"); imported.Save();
            Check(TrainingProject.Read(imported.FileName).Name == "Another edit", "copy lost changes");
        });
        Test("queued cancellation leaves active job alone and retries keep separate receipts", () =>
        {
            string game = Dir("release-queue-game"), songs = Path.Combine(game, "Songs"); Directory.CreateDirectory(songs);
            File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>()); File.WriteAllBytes(Path.Combine(songs, "local.osu"), Map(73));
            var plan = new BatchPlan { Name = "6 Digit World Cup", Stage = "Finals", Collection = "Finals", Maps = new() { Chart(73) }, Root = game, Destination = Dir("release-queue-cache") };
            var control = new DownloadControl(); control.Pause(); var first = Jobs.Run(plan, control: control, assertClosed: FixtureGuard(game));
            try
            {
                Until(() => Jobs.Active?.Id == plan.Id);
                var next = plan.RetryWith(plan.Maps); var waiting = Jobs.Run(next, assertClosed: FixtureGuard(game));
                Until(() => File.Exists(next.PathName)); Jobs.Cancel(next.Id);
                Fails(() => Pump(waiting));
                Check(Jobs.Read().Single(p => p.Id == next.Id).State == "Cancelled" && Jobs.Active?.Id == plan.Id && control.Paused, "cancel targeted the wrong job");
                control.Resume(); var receipt = Pump(first);
                var retry = next.RetryWith(next.Maps); var replay = Pump(Jobs.Run(retry, assertClosed: FixtureGuard(game)));
                Check(receipt.Id != replay.Id && Jobs.Read().Single(p => p.Id == next.Id).State == "Cancelled" && retry.State == "Completed", "retry rewrote history");
            }
            finally { control.Resume(); if (!first.IsCompleted) Pump(first); }
            var stale = new BatchPlan { State = "Queued", Name = "Weekend Cup" }; stale.Save();
            Check(Jobs.Read().Single(p => p.Id == stale.Id).State == "Interrupted", "orphaned queue still shown as live");
        });
        Test("failed collection import preserves selection and editable destination", () =>
        {
            string game = Dir("release-collection-game"); Directory.CreateDirectory(Path.Combine(game, "Songs")); File.WriteAllBytes(Path.Combine(game, "osu!.exe"), Array.Empty<byte>());
            AppSettings.Current.OsuFolder = game;
            using var form = new Form { Location = new Point(-14000, -14000), StartPosition = FormStartPosition.Manual, Size = new Size(1000, 700), ShowInTaskbar = false };
            var page = new CollectionPage(); form.Controls.Add(page); form.Show();
            string csv = Path.Combine(root, "keep.csv");
            File.WriteAllText(csv, "beatmapId,beatmapsetId,title,difficulty\n73,12,First song,Hard\n74,12,Second song,Expert");
            Pump(AsValue(page.LoadMaps(csv)));
            var controls = Descendants(page).ToList();
            controls.OfType<Button>().Single(b => b.Text == DeskUI.T("Выбрать видимые", "Select visible")).PerformClick();
            var target = controls.OfType<ComboBox>().Single(c => c.DropDownStyle == ComboBoxStyle.DropDown); target.Text = "My target";
            Fails(() => Pump(AsValue(page.LoadMaps(Path.Combine(root, "absent.csv")))));
            var table = controls.OfType<DataGridView>().Single();
            Check(table.RowCount == 2 && table.Rows.Cast<DataGridViewRow>().All(r => Equals(r.Cells[0].Value, "☑")) && target.Text == "My target", "working selection lost");
            AppSettings.Current.OsuFolder = "";
        });
        Test("tournament family, combined text search and original stage membership", () =>
        {
            L.English = false; AppSettings.Current.Theme = "Dark";
            using var shell = new Shell { Location = new Point(-14000, -14000), StartPosition = FormStartPosition.Manual, ShowInTaskbar = false };
            shell.Show(); shell.Navigate(2);
            var window = Descendants(shell).OfType<Window>().Single(); var stage = new Stage { Name = "Semifinals" };
            var pool = new Pool { Name = "Weekend Cup", Tournament = true, Stages = new() { stage } };
            int i = 0;
            foreach (string slot in new[] { "NM1", "NM2", "HD1", "HD2", "HR1", "DT1", "FM1", "TB1" })
            {
                var chart = Chart(++i); chart.Slot = slot; chart.Song = new[] { "Northern Lights", "Orbit", "Afterglow", "Moonrise" }[(i - 1) % 4];
                chart.Difficulty = i == 3 ? "Expert" : "Hard"; chart.Creator = "Practice"; chart.ModStars = chart.BaseStars = 4.5 + i * .15; stage.Maps.Add(chart);
            }
            window.PresentPool(pool); var controls = Descendants(window).ToList(); var grid = controls.OfType<DataGridView>().Single();
            var family = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Группа слотов");
            var search = controls.OfType<TextBox>().Single(c => c.AccessibleName?.StartsWith("Слот,") == true);
            family.SelectedItem = "HD"; Check(grid.RowCount == 2, "family");
            search.Text = "practice expert hd"; Check(grid.RowCount == 1 && ((Chart)grid.Rows[0].Tag).Slot == "HD1", "combined search");
            Check(stage.Maps.Count == 8 && pool.SelectSlot("NM1").Maps.Count == 1, "filter changed the installation scope");
            Check(window.ListedMaps(false).Single() == stage.Maps[2], "copy scope ignored filters");
            search.Clear(); family.SelectedIndex = 0; grid.CurrentCell = grid.Rows[2].Cells[0]; Application.DoEvents();
            var details = controls.OfType<Button>().Single(b => b.Text == "Параметры карты").Parent;
            void CheckTable() => Check(grid.Height >= grid.ColumnHeadersHeight + 2 * grid.RowTemplate.Height && grid.Bottom <= details.Top,
                $"Tournament grid {grid.Bounds}, details {details.Bounds}, shell {shell.Size}, DPI {shell.DeviceDpi}");
            CheckTable();
            Snap(shell, "release-tournament");
            grid.Rows[0].Selected = true;
            Check(window.ListedMaps(true).SequenceEqual(new[] { stage.Maps[0], stage.Maps[2] }), "selected maps out of stage order");
            shell.Size = new Size(760, 530); Application.DoEvents(); CheckTable();
            shell.Close();
        });
        Test("home renders actionable recent pools and switches to compact navigation", () =>
        {
            AppPaths.Save(RecentPool.FileName, RecentPool.Read().Take(2).ToList());
            TrainingProject.Create("Weekend Cup · Semifinals").Save();
            foreach (var theme in new[] { "Dark", "Light", "Purple" })
            {
                AppSettings.Current.Theme = theme; using var shell = new Shell { Location = new Point(-14000, -14000), StartPosition = FormStartPosition.Manual, ShowInTaskbar = false };
                shell.Show(); shell.Navigate(0); var home = Descendants(shell).OfType<HomePage>().Single();
                Pump(AsValue(home.RefreshRecent())); Application.DoEvents();
                var item = Descendants(home).OfType<WorkspaceButton>().Single(b => b.Text == "6 Digit World Cup");
                Check(item.Visible && item.Width > 200 && item.Height >= item.Font.Height * 2, "recent card is not readable");
                Snap(shell, "release-home-" + theme);
                shell.Size = new Size(760, 540); Application.DoEvents();
                var action = Descendants(home).OfType<Button>().Single(b => b.Text == "Открыть турнир");
                Check(home.ClientRectangle.Contains(home.PointToClient(action.PointToScreen(new Point(action.Width - 1, 0)))), "CTA clipped");
                action.PerformClick(); Check(Descendants(shell).OfType<Window>().Single().Visible, "home CTA did not open tournament"); shell.Close();
            }
        });
    }
}

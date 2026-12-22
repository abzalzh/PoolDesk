using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

partial class TestRunner
{
    static void FinishCases()
    {
        string previous = AppPaths.Root;
        var settings = AppSettings.Current;
        bool english = L.English;
        try
        {
            var game = Game("polish-game");
            AppPaths.Root = Dir("polish-state");
            AppSettings.Current = new() { OsuFolder = game, Motion = false, Theme = "Dark" };
            L.English = false;
            Form Host(Control page)
            {
                var form = new DarkForm { Size = new Size(1250, 710), Font = new Font(Design.Face, Design.Body),
                    StartPosition = FormStartPosition.Manual, Location = new Point(-15000,-15000), ShowInTaskbar = false };
                form.Body.Controls.Add(page);
                form.Show();
                Application.DoEvents();
                return form;
            }
            static Button ActionOf(Control owner, string label) =>
                Descendants(owner).OfType<Button>().Single(b => b.Text == label);
            static DataGridView Table(Control c) => Descendants(c).OfType<DataGridView>().Single();
            const string header = "beatmapId,beatmapsetId,title,difficulty";
            string csv = Path.Combine(root, "ordinary.csv");
            File.WriteAllText(csv, header + "\n23,7,One,Easy\n123,7,Two,Hard\n45,9,Three,Insane");
            Test("universal source accepts Collector HTTPS URLs and rejects deceptive hosts", () =>
            {
                Check(Pool.TrySource(" https://www.osucollector.com/tournaments/23/A?x=1 ", out var kind, out var id) && kind == "tournaments" && id == "23", "tournament");
                Check(Pool.TrySource("https://osucollector.com/collections/88/", out kind, out id) && kind == "collections" && id == "88", "collection");
                foreach (string address in new[] { "http://osucollector.com/collections/123", "https://osucollector.com.example.org/collections/123", "https://user@osucollector.com/collections/123", "https://osucollector.com/collections/123abc" })
                    Check(!Pool.TrySource(address, out _, out _), address);
            });
            Test("file inference, UTF-8 BOM round trip, metadata, duplicate CSV headers and empty tournaments", () =>
            {
                var file = Path.Combine(root, "tourney.csv");
                File.WriteAllText(file, header + ",stage,slot,cs,ar,od,hp,mode,length\n42,3,\"A, B\",Hard,Final,HR1,4.5,9,8,6,osu,405", Encoding.UTF8);
                var p = PoolFiles.Read(file, null);
                var m = p.Stages.Single().Maps.Single();
                Check(p.Tournament && m.Slot == "HR1" && m.Song == "A, B" && m.CS == 4.5 && m.AR == 9 && m.HP == 6 && m.OD == 8 && m.Mode == "osu", "metadata");
                Check(!PoolFiles.Read(csv, null).Tournament && global::Chart.Duration(m.Length) == "6:45" && global::Chart.Duration(null) == "—", "mode or duration");
                var json = Path.Combine(root, "tournament-bom.json");
                PoolFiles.Save(p, json);
                File.WriteAllText(json, File.ReadAllText(json), Encoding.UTF8);
                Check(PoolFiles.Read(json, null).Stages.Single().Maps.Single().CS == 4.5, "JSON with BOM");
                File.WriteAllText(json, "{\"name\":\"Empty\",\"rounds\":[]}");
                Fails(() => PoolFiles.Read(json, null));
                File.WriteAllText(file, header + ",BeatmapID\n1,2,Foo,Hard,99");
                Fails(() => PoolFiles.Read(file, null));
            });
            Test("osu! links match exact difficulty, manual numeric fragments still work", () =>
            {
                var exact = Chart(23);
                var similar = Chart(123);
                similar.Song = "Test id:23";
                foreach (var url in new[] { "https://osu.ppy.sh/b/23", "https://osu.ppy.sh/beatmaps/23?x=1", "https://osu.ppy.sh/beatmapsets/7#osu/23" })
                {
                    var terms = global::Chart.SearchTerms("offline " + url);
                    Check(exact.Matches(terms) && !similar.Matches(terms), "inexact match " + url);
                }
                Check(similar.Matches(global::Chart.SearchTerms("23")), "plain numeric search");
            });
            Test("home starts with two examples, routes both file types and keeps the last good tournament", () =>
            {
                using var shell = new Shell { StartPosition = FormStartPosition.Manual, Location = new Point(-15000,-15000), ShowInTaskbar = false };
                shell.Show();
                var home = Descendants(shell).OfType<HomePage>().Single();
                Pump(AsValue(home.RefreshRecent()));
                Check(Descendants(home).OfType<WorkspaceButton>().Any(b => b.Text == "Турнир") &&
                    Descendants(home).OfType<WorkspaceButton>().Any(b => b.Text == "Коллекция карт") && RecentPool.Read().Count == 0, "examples recorded as history");
                Pump(AsValue(shell.ImportFile(csv)));
                var collection = Descendants(shell).OfType<CollectionPage>().Single();
                Check(collection.Visible && Table(collection).RowCount == 3, "wrong CSV destination");
                var file = Path.Combine(root, "home-tournament.csv");
                File.WriteAllText(file, header + ",stage,slot\n42,3,Alpha,Hard,Final,Custom1");
                Pump(AsValue(shell.ImportFile(file)));
                var tournament = Descendants(shell).OfType<Window>().Single();
                Check(tournament.Visible && tournament.OpenPool.Tournament, "tournament routing");
                var original = tournament.OpenPool;
                var empty = Path.Combine(root, "home-empty.json");
                File.WriteAllText(empty, "{\"rounds\":[]}");
                Fails(() => Pump(AsValue(shell.ImportFile(empty))));
                Check(tournament.OpenPool == original && tournament.Visible, "bad file replaced active pool");
                shell.Close();
            });
            Test("stage dialog explicitly scopes selected, filtered and all, and validates the target", () =>
            {
                var stage = new Stage { Name = "Semifinals", Maps = new() { Chart(1), Chart(2), Chart(3) } };
                var shown = stage.Maps.Take(2).ToList();
                using var dialog = new StageInstall(stage, shown, shown.Skip(1).ToList(), "SF")
                    { StartPosition = FormStartPosition.Manual, Location = new Point(-14000, -14000), ShowInTaskbar = false };
                dialog.Show();
                Application.DoEvents();
                var choices = Descendants(dialog).OfType<ComboBox>().Single();
                Check(dialog.Maps.Single().Id == 2 && dialog.Collection == "SF", "wrong selection");
                choices.SelectedIndex = 1;
                Check(dialog.Maps.SequenceEqual(shown), "hidden maps included");
                Snap(dialog, "stage-picker");
                choices.SelectedIndex = 2;
                Check(dialog.Maps.Count == 3, "stage incomplete");
                Descendants(dialog).OfType<TextBox>().Single().Text = " ";
                Check(!((Button)dialog.AcceptButton).Enabled, "blank target");
                Descendants(dialog).OfType<CheckBox>().Single().Checked = false;
                Check(dialog.Collection == "" && ((Button)dialog.AcceptButton).Enabled, "install without collection");
            });
            Test("Ctrl+A respects filters, selected-only survives search, clear and reset restore the right rows", () =>
            {
                using var page = new CollectionPage();
                using var form = Host(page);
                Pump(AsValue(page.LoadMaps(csv)));
                var grid = Table(page);
                var input = Descendants(page).OfType<TextBox>().Single(c => c.PlaceholderText.StartsWith("Трек"));
                var selected = Descendants(page).OfType<CheckBox>().Single(c => c.Text == "Только выбранные");
                var target = Descendants(page).OfType<ComboBox>().Single(c => c.DropDownStyle == ComboBoxStyle.DropDown);
                target.Text = "Keep";
                input.Text = "https://osu.ppy.sh/beatmaps/23";
                Check(grid.RowCount == 1, "URL filter");
                typeof(DataGridView).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(grid, new object[] { new KeyEventArgs(Keys.Control | Keys.A) });
                input.Clear();
                selected.Checked = true;
                Check(grid.RowCount == 1 && grid[1,0].Value.ToString() == "One", "selected filter");
                input.Text = "Three";
                Check(grid.RowCount == 0, "hidden checks lost");
                ActionOf(page, "Сбросить").PerformClick();
                Check(grid.RowCount == 3 && !selected.Checked && target.Text == "Keep" && grid[0,0].Value.ToString() == "☑", "reset erased selection");
                selected.Checked = true;
                ActionOf(page, "Снять с видимых").PerformClick();
                Check(grid.RowCount == 3 && !selected.Checked && !selected.Visible && grid[0,0].Value.ToString() == "☐", "stuck in empty selection");
            });
            Test("manager retains only visible hashes and reloads external changes", () =>
            {
                var hashes = new[] { Chart(21).Checksum, Chart(22).Checksum, Chart(23).Checksum };
                CollectionStore.Mutate(game, 3, d => CollectionStore.Add(d, "SF", hashes), null, FixtureGuard(game));
                using var page = new ManagerPage();
                using var form = Host(page);
                page.ActivatePage();
                var grid = Table(page);
                Until(() => !page.Working && grid.RowCount == 3);
                grid.CurrentCell = grid[0,1];
                grid.Rows[0].Selected = true;
                grid.Rows[1].Selected = true;
                var input = Descendants(page).OfType<TextBox>().Single(t => t.PlaceholderText.Contains("MD5"));
                input.Text = hashes[1];
                Check(grid.SelectedRows.Count == 1 && grid[3,0].Value.ToString() == hashes[1], "lost visible selection");
                input.Text = hashes[2];
                Check(grid.SelectedRows.Count == 0 && grid.CurrentCell == null, "selection jumped to another difficulty");
                input.Clear();
                CollectionStore.Mutate(game, 3, d => CollectionStore.Add(d, "SF", new[] { Chart(24).Checksum }), null, FixtureGuard(game));
                page.MarkStale();
                Until(() => !page.Working && grid.RowCount == 4);
            });
            Test("recheck detects import without changing game files and rollback clears attention", () =>
            {
                var job = new BatchPlan { Root = game, Destination = AppPaths.Cache, Name = "Winter", Stage = "QF", State = "AwaitingImport", Maps = new() { Chart(33) } };
                var receipt = new InstallReceipt { Root = game, Songs = Stable.Songs(game), JobId = job.Id, State = job.State, Pool = job.Name, Stage = job.Stage, IndexKnown = true, Requested = 1 };
                receipt.Hashes.Add(job.Maps[0].Checksum);
                receipt.PendingImport.AddRange(receipt.Hashes);
                job.Receipt = receipt.Id;
                job.Save();
                receipt.Save();
                string path = Path.Combine(game, "osu!.db");
                Fails(() => receipt.Recheck());
                Check(AppPaths.Load<InstallReceipt>(receipt.FilePath).PendingImport.Count == 1, "lost evidence on missing index");
                FixtureIndex(path, job.Maps);
                var before = File.ReadAllBytes(path);
                using var dialog = new InstallResult(job, receipt) { StartPosition = FormStartPosition.Manual, Location = new Point(-14000,-14000), ShowInTaskbar = false };
                dialog.Show();
                ActionOf(dialog, "Проверить импорт").PerformClick();
                Until(() => ActionOf(dialog, "Проверить импорт").Enabled);
                Check(Table(dialog)[3,0].Value.ToString() == "В индексе osu!" && !ActionOf(dialog,"Подготовить .osz").Visible, "stale report");
                Snap(dialog, "import-recheck");
                receipt = AppPaths.Load<InstallReceipt>(receipt.FilePath);
                Check(receipt.PendingImport.Count == 0 && Jobs.Read().Single(j => j.Id == job.Id).State == "Completed" && File.ReadAllBytes(path).SequenceEqual(before), "recheck");
                InstallHistory.Undo(receipt, false, 2, FixtureGuard(game));
                Check(Jobs.Read().Single(j => j.Id == job.Id).State == "Removed", "rollback not reflected");
                Fails(() => receipt.Recheck());
            });
            Test("retry keeps creation intent until the first commit and preserves an existing collection", () =>
            {
                var map = Chart(1);
                var plan = new BatchPlan { Name = "SF", Root = game, Destination = AppPaths.Cache, Collection = "New", RequireNew = true, Maps = new() { map } };
                Check(plan.RetryWith(plan.Maps).RequireNew == true, "creation guard lost");
                File.WriteAllBytes(Path.Combine(Stable.Songs(game), "local.osu"), Map(1));
                var report = Pump(Jobs.Run(plan, assertClosed: FixtureGuard(game)));
                Check(report.CollectionCommitted && plan.RetryWith(plan.Maps).RequireNew == false && CollectionStore.Load(game).Entries.Count == 2, "retry changed target");
            });
            Test("downloads filter by name and attention and never offer retries for rolled back work", () =>
            {
                AppPaths.Root = Dir("downloads-state");
                new BatchPlan { Name = "Winter", Stage = "QF", State = "Removed" }.Save();
                new BatchPlan { Name = "Spring", Stage = "SF", State = "Completed" }.Save();
                new BatchPlan { Name = "Summer", Stage = "GF", State = "AwaitingImport" }.Save();
                var job = new BatchPlan { Name = "Test cup", Stage = "Ro16", State = "Interrupted", Destination = AppPaths.Cache, Maps = new() { Chart(7) } };
                job.Save();
                using var page = new DownloadsPage();
                using var form = Host(page);
                var grid = Table(page);
                page.SelectJob(job.Id);
                Until(() => grid.RowCount == 4 && grid.CurrentRow != null && grid.CurrentRow.Cells[0].Value.ToString() == job.Name);
                var attention = Descendants(page).OfType<CheckBox>().Single(c => c.Text == "Требуют внимания");
                var input = Descendants(page).OfType<TextBox>().Single();
                attention.Checked = true;
                Check(grid.RowCount == 2 && ActionOf(page,"Повторить").Visible, "retry filter");
                input.Text = "Summer";
                Check(grid.RowCount == 1 && !ActionOf(page,"Повторить").Visible && ActionOf(page,"Отчёт и проверка импорта").Visible, "awaiting import action");
                input.Text = "winter";
                Check(grid.RowCount == 0 && !ActionOf(page,"Повторить").Visible, "hidden action");
                attention.Checked = false;
                Check(grid.RowCount == 1 && !ActionOf(page,"Повторить").Visible && grid[3,0].Value.ToString() == UiText.State("Removed"), "rolled back job");
            });
            Test("training rejects invalid items and manual edits preserve identity, original date and imported attempts", () =>
            {
                AppPaths.Root = Dir("practice-state");
                var p = TrainingProject.Create("Practice");
                p.AddMap("Final", Chart(1));
                p.Attempts.Add(null);
                try { p.Validate(); throw new Exception("null item accepted"); } catch (InvalidDataException) { }
                p.Attempts.Clear();
                var manual = new Attempt { Score = 11, PlayerId = p.Players[0].Id, SlotId = p.Slots[0].Id, Time = DateTimeOffset.Now.AddMinutes(-4) };
                var external = new Attempt { Origin = "scores.db", Score = 77, PlayerId = manual.PlayerId, SlotId = manual.SlotId, Time = manual.Time.AddMinutes(-10) };
                p.Attempts.AddRange(new[] { manual, external });
                p.Save();
                using var page = new TrainingPage(() => null);
                using var form = Host(page);
                var grid = Table(page);
                var edit = ActionOf(page, "Исправить");
                grid.CurrentCell = grid[1,1];
                Check(!edit.Enabled, "import is editable");
                form.Size = new Size(760,530);
                grid.CurrentCell = grid[1,0];
                Check(edit.Enabled && edit.Visible, "manual edit unavailable");
                using var timer = new System.Windows.Forms.Timer { Interval = 120 };
                timer.Tick += (_,_) => {
                    var editor = Application.OpenForms.OfType<EntryForm>().FirstOrDefault(f => f.Modal);
                    if (editor == null) return;
                    timer.Stop();
                    Descendants(editor).OfType<NumericUpDown>().Single(c => c.AccessibleName == "Счёт").Value = 98;
                    Snap(editor, "manual-score");
                    ((Button)editor.AcceptButton).PerformClick();
                };
                timer.Start();
                edit.PerformClick();
                var saved = TrainingProject.Read(p.FileName);
                var after = saved.Attempts.Single(a => a.Id == manual.Id);
                Check(after.Score == 98 && after.Time.EqualsExact(manual.Time) && saved.Attempts.Single(a => a.Id == external.Id).Score == 77, "wrong manual update");
                foreach (bool confirm in new[] { false, true })
                {
                    using var deletion = new System.Windows.Forms.Timer { Interval = 100 };
                    deletion.Tick += (_,_) => {
                        var editor = Application.OpenForms.OfType<EntryForm>().FirstOrDefault(f => f.Modal);
                        if (editor == null) return;
                        deletion.Stop();
                        editor.BeginInvoke((Action)(() => {
                            var question = Application.OpenForms.Cast<Form>().Last(f => f.Modal);
                            if (question != editor) question.DialogResult = confirm ? DialogResult.OK : DialogResult.Cancel;
                        }));
                        ActionOf(editor, "Удалить попытку…").PerformClick();
                        if (!confirm || editor.DialogResult == DialogResult.None) editor.DialogResult = DialogResult.Cancel;
                    };
                    deletion.Start();
                    edit.PerformClick();
                    var remaining = TrainingProject.Read(p.FileName).Attempts;
                    Check(remaining.Count == (confirm ? 1 : 2) && remaining.Any(a => a.Id == external.Id), "delete confirmation or imported attempt");
                }
            });
        }
        finally { L.English = english; AppSettings.Current = settings; AppPaths.Root = previous; }
    }
}

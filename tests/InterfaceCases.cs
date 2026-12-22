using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

partial class TestRunner
{
    static void InterfaceCases()
    {
        Test("scores.db UI preview, cancel and confirm preserve the source", () =>
        {
            string oldRoot=AppPaths.Root; var settings=AppSettings.Current; bool english=L.English;
            try
            {
                string game=Game("score-preview");
                AppPaths.Root=Dir("score-preview-profile");
                AppSettings.Current=new() { Theme="Purple", Motion=false, OsuFolder=game };
                L.English=false;
                var p=TrainingProject.Create("Winter Cup • Solo");
                var m=Chart(8); m.Song="Signal & Noise";
                p.AddMap("SF",m); p.Save();
                string path=Path.Combine(game,"scores.db");
                var bytes=ScoresFixture(m.Checksum); File.WriteAllBytes(path,bytes);
                using var shell=new Shell { StartPosition=FormStartPosition.Manual, Location=new Point(-16000,-16000),ShowInTaskbar=false };
                shell.Show(); shell.Navigate(4); Application.DoEvents();
                var page=Descendants(shell).OfType<TrainingPage>().Single();
                foreach (bool accept in new[]{false,true})
                {
                    int preview=0;
                    using var timer=new System.Windows.Forms.Timer {Interval=150};
                    timer.Tick+=(_,_)=>{
                        var dialog=Application.OpenForms.Cast<Form>().LastOrDefault(f=>f.Modal);
                        if (dialog==null) return;
                        if (dialog.Text.Contains("Игрок из scores.db")) { dialog.DialogResult=DialogResult.OK; return; }
                        timer.Stop();
                        if (!dialog.Text.StartsWith("scores.db")) { dialog.DialogResult=DialogResult.Cancel; return; }
                        preview=Descendants(dialog).OfType<DataGridView>().Single().RowCount;
                        if (!accept) Snap(dialog,"scores-preview");
                        dialog.DialogResult=accept?DialogResult.OK:DialogResult.Cancel;
                    };
                    timer.Start();
                    Descendants(page).OfType<Button>().Single(b=>b.Text=="scores.db…").PerformClick();
                    Until(()=>!page.Working);
                    Check(preview==2 && TrainingProject.Read(p.FileName).Attempts.Count==(accept?2:0), "score preview/commit");
                    Check(File.ReadAllBytes(path).SequenceEqual(bytes),"source changed");
                }
                shell.Close();
            }
            finally { AppPaths.Root=oldRoot; AppSettings.Current=settings; L.English=english; }
        });

        Test("map name prompt renders Unicode and cancel leaves input untouched", () =>
        {
            using var form = new DarkForm { StartPosition=FormStartPosition.Manual, Location=new Point(-16000,-16000),ShowInTaskbar=false };
            form.Show();
            string name="Снег & 星";
            bool viewed=false;
            using var timer=new System.Windows.Forms.Timer { Interval=180 };
            timer.Tick+=(_,_)=>{
                var dialog=Application.OpenForms.Cast<Form>().LastOrDefault(f=>f.Modal);
                if (dialog==null) return;
                timer.Stop();
                viewed=Descendants(dialog).OfType<TextBox>().Single().Text==name;
                Snap(dialog, "name-prompt");
                dialog.DialogResult=DialogResult.Cancel;
            };
            timer.Start();
            Check(DeskUI.Ask(form,"Коллекция",name)==null && viewed,"cancel");
            form.Close();
        });

        Test("reject ID-only payloads and audio paths outside the map directory", () =>
        {
            string song = Dir(Path.Combine("audio", "song")), osu = Path.Combine(song,"map.osu");
            File.WriteAllText(osu,"BeatmapID: 123");
            string zip = Path.Combine(root, "bad-map.osz");
            ZipFile.CreateFromDirectory(song, zip);
            var request = Chart(123); request.Checksum = null;
            Fails(() => DownloadQueue.Validate(zip, new[] { request }));
            Check(!LocalInventory.Scan(song, default, _ => {}).Match(request).Installed, "invalid local map");
            File.WriteAllBytes(osu, Map(123));
            var local = new LocalMap { Path = osu };
            string audio = Path.Combine(song, "audio.wav");
            File.WriteAllBytes(audio, Array.Empty<byte>());
            Check(MapActions.AudioFile(local) == audio, "local track not found");
            File.WriteAllText(osu, @"AudioFilename: ..\song\audio.wav");
            Check(MapActions.AudioFile(local) == null, "audio traversal");
        });

        Test("legacy language, saved preferences, failed apply and safe localised error text", () =>
        {
            string old = AppPaths.Root; var settings = AppSettings.Current; bool english = L.English;
            try
            {
                AppPaths.Root = Dir("old-profile");
                File.WriteAllText(Path.Combine(AppPaths.Root,"settings.json"),"""{"IncludeVideo":true,"Theme":"Purple","ParallelDownloads":2}""");
                File.WriteAllText(L.SettingsFile, "en");
                AppSettings.Load(); L.Load();
                Check(L.English && AppSettings.Current.Theme=="Purple" && AppSettings.Current.IncludeVideo, "2.3.0 preferences");
                L.English = false; Check(L.Save(), "language save");
                AppSettings.Load(); L.Load();
                var before = AppSettings.Current;
                Check(!L.English && before.ParallelDownloads==2, "language migration");
                var changed = before.Copy(); changed.Theme = "Dark";
                AppPaths.Root = L.SettingsFile;
                Fails(changed.Apply);
                Check(AppSettings.Current == before && before.Theme == "Purple", "settings shown as saved");
                AppPaths.Root = old;
                Check(DeskUI.Problem(new IOException("internal file details", unchecked((int)0x80070070))).Contains("места"), "low space");
                L.English = true;
                Check(DeskUI.Problem(new UnauthorizedAccessException("internal path")).StartsWith("Access denied"), "write denied");
            }
            finally { AppPaths.Root=old; AppSettings.Current=settings; L.English=english; }
        });

        Test("live language and theme change, same-ID selections, map menu and compact layout", () =>
        {
            var previous = AppSettings.Current; bool english = L.English;
            try
            {
                string game = Game("workspace240");
                AppSettings.Current = new() { OsuFolder=game, Theme="Dark", Motion=false };
                L.English = false;
                using var shell = new Shell { Location=new Point(-16000,-16000), StartPosition=FormStartPosition.Manual, ShowInTaskbar=false };
                shell.Show(); shell.MinimumSize = Size.Empty; shell.Size = new Size(760,530);
                shell.Navigate(1); Application.DoEvents();
                var page = Descendants(shell).OfType<CollectionPage>().Single();
                int layouts=0;
                var panel=page.Controls.OfType<TableLayoutPanel>().Single();
                panel.Layout+=(_,_)=>{ if (++layouts>250) throw new Exception("Continuous layout at compact width"); };
                string csv = Path.Combine(root, "同じ & Кириллица.csv");
                File.WriteAllText(csv, "beatmapId,beatmapsetId,title,difficulty,stars,checksum\n" +
                    $"11,7,秋 & Зима,Hard,3.0,{Chart(11).Checksum}\n11,7,Лето & 星,Hard,4.0,{Chart(12).Checksum}");
                Pump(AsValue(page.LoadMaps(csv)));
                var search = Descendants(page).OfType<TextBox>().Single(x => x.PlaceholderText.Contains("ID"));
                var g = Descendants(page).OfType<DataGridView>().Single();
                search.Text="秋";
                Descendants(page).OfType<Button>().Single(b => b.Text=="Выбрать видимые").PerformClick();
                L.English=true; shell.ApplyLanguage(); Application.DoEvents();
                Check(search.Text=="秋" && g.RowCount==1 && g.Rows[0].Cells[0].Value.ToString()=="☑", "lost filter or selection");
                Check(g.Columns[1].HeaderText=="Artist / track", "old table language");
                search.Clear(); Application.DoEvents();
                Check(g.RowCount==2 && g.Rows[1].Cells[0].Value.ToString()=="☐", "different revision selected");
                Check(g.Height>=70, "collapsed compact grid");
                foreach (int extra in new[] {0, 1, SystemInformation.VerticalScrollBarWidth-1, SystemInformation.VerticalScrollBarWidth+1})
                {
                    layouts=0;
                    shell.Width=page.LogicalToDeviceUnits(750)+shell.Width-page.Width+extra;
                    Application.DoEvents();
                    int settled=layouts;
                    Application.DoEvents();
                    Check(layouts-settled<5 && g.Height>=70,"unstable scrollbar boundary");
                }
                shell.Width=760;
                Application.DoEvents();
                g.CurrentCell=g.Rows[0].Cells[0];
                var opening = typeof(ToolStripDropDown).GetMethod("OnOpening",BindingFlags.Instance|BindingFlags.NonPublic);
                opening.Invoke(g.ContextMenuStrip, new object[]{new System.ComponentModel.CancelEventArgs()});
                Check(g.ContextMenuStrip.Items.Cast<ToolStripItem>().Any(i => i.Text=="Add to practice project…" && i.Enabled), "project action missing");
                shell.Navigate(2);
                var w = Descendants(shell).OfType<Window>().Single();
                var map = Chart(55); map.ModStars=map.Stars=5;
                w.PresentPool(new Pool {Name="Поиск & 星",Tournament=true,Stages=new(){new Stage{Name="GF",Maps=new(){map}}}});
                var table = Descendants(w).OfType<DataGridView>().Single();
                table.CurrentCell=table.Rows[0].Cells[0];
                foreach (string theme in Palette.Themes)
                {
                    AppSettings.Current.Theme=theme; ThemeManager.Apply(shell); Application.DoEvents();
                    var style=table.Rows[0].Cells[1].InheritedStyle;
                    Check(style.BackColor==Palette.Current.Surface && style.SelectionBackColor==Palette.Current.Selected, "stale row theme "+theme);
                }
                L.English=false; shell.ApplyLanguage();
                Check(table.CurrentRow?.Tag==map && table.Rows.Count==1, "lost tournament selection");
                shell.Close();
            }
            finally { AppSettings.Current=previous; L.English=english; }
        });
    }
}

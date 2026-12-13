using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

static class UiText {
    internal static string Pick(string ru,string en) => DeskUI.T(ru, en);
    internal static string State(string state) { if(state == "AwaitingImport") return Pick("Ожидает импорта в osu!", "Waiting for osu! import"); if(L.English) return state; return state switch { "Queued"=>"В очереди", "Completed"=>"Завершено", "Partial"=>"Частично", "Cancelled"=>"Отменено", "Interrupted"=>"Прервано", "Removed"=>"Удалено", "Running"=>"В процессе", _=>state }; }
}
class SettingsDialog : Preferences { }
class HistoryDialog : DarkForm {
    internal HistoryDialog() {
        Text=UiText.Pick("История установок","Installation history"); Font=new Font("Segoe UI Variable Text",10); Size=new Size(940,550); MinimumSize=new Size(760,420); StartPosition=FormStartPosition.CenterParent;
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(20)};
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); for(int i=1;i<4;i++) panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); Body.Controls.Add(panel);
        var list=new ListBox{Dock=DockStyle.Fill,BackColor=Window.Surface,ForeColor=Window.Ink,HorizontalScrollbar=true}; panel.Controls.Add(list);
        DeskUI.StyleList(list);
        var note=new Label{AutoSize=true,ForeColor=Window.Muted,Text=UiText.Pick("Удаляются только добавленные этой установкой записи. Изменённые и общие карты сохраняются.","Only entries added by this installation are removed. Changed and shared maps are kept."),Margin=new Padding(0,12,0,8)}; panel.Controls.Add(note);
        var maps=new CheckBox{Text=UiText.Pick("Также удалить неизменённые карты, созданные PoolDesk","Also delete unchanged maps created by PoolDesk"),AutoSize=true,ForeColor=Window.Ink}; panel.Controls.Add(maps);
        var remove=new ReadableButton { Text=UiText.Pick("Откатить установку…","Undo installation…"), AutoSize=true,
            MinimumSize=new Size(0,Design.ControlHeight), Padding=new Padding(10,3,10,3), Anchor=AnchorStyles.Left, Enabled=false };
        panel.Controls.Add(remove);
        bool working = false;
        list.SelectedIndexChanged += (_, _) => { maps.Checked=false; remove.Enabled=!working && list.SelectedItem is InstallReceipt { Undone:false }; };
        panel.Resize += (_, _) => note.MaximumSize=maps.MaximumSize=new Size(Math.Max(100, panel.ClientSize.Width-panel.Padding.Horizontal-10),0);
        Action reload=()=> { list.Items.Clear(); list.Items.AddRange(InstallHistory.ReadAll().Where(x=>!string.IsNullOrEmpty(x.Root)).Cast<object>().ToArray()); }; reload();
        remove.Click+=async delegate {
            var receipt=list.SelectedItem as InstallReceipt; if(receipt==null) return;
            try {
                Stable.Closed();
                if(!DeskUI.Confirm(this, receipt + "\n" + UiText.Pick("Отменить изменения коллекции?", "Undo collection changes?") +
                    (maps.Checked ? UiText.Pick("\nТакже удалить неизменённые папки PoolDesk.", "\nAlso delete unchanged PoolDesk folders.") : ""))) return;
                working=true; remove.Enabled=maps.Enabled=list.Enabled=false; bool delete=maps.Checked;
                var warnings=await Task.Run(()=>InstallHistory.Undo(receipt,delete,AppSettings.Current.BackupCount));
                DarkForm.ShowMessage(this,UiText.Pick("Откат завершён.","Undo complete.")+"\n"+string.Join("\n",warnings)); reload();
            } catch(Exception ex) { DarkForm.ShowMessage(this,DeskUI.Problem(ex)); }
            finally { working=false; maps.Enabled=list.Enabled=true; remove.Enabled=list.SelectedItem is InstallReceipt { Undone:false }; }
        };
        FormClosing += (_, e) => { if (working) e.Cancel = true; };
        ThemeManager.Apply(this,AppSettings.Current.Theme=="Light");
    }
}
static class SupportTools {
    internal static void OpenLogs() { Directory.CreateDirectory(AppPaths.Logs); Process.Start(new ProcessStartInfo(AppPaths.Logs){UseShellExecute=true}); }
    internal static string Diagnostics() {
        return "PoolDesk "+BuildInfo.Version+"\nOS: "+Environment.OSVersion+"\n.NET: "+Environment.Version+"\nArchitecture: "+System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture+
            "\nLanguage: "+(L.English?"en":"ru")+"\nThreads: "+AppSettings.Current.ParallelDownloads+"\nAttempts: "+AppSettings.Current.Attempts+
            "\nMirrors: "+string.Join(", ",AppSettings.Current.Mirrors)+"\nCache MiB: "+(AppPaths.CacheSize()/1048576.0).ToString("0.0")+"\nosu folder valid: "+OsuLocator.Valid(AppSettings.Current.OsuFolder);
    }
    internal static bool IsNewer(Version candidate,string installed) {
        static Version Normal(Version v)=>new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));
        var current=Normal(Version.Parse(installed.Split('-')[0]));var next=Normal(candidate);
        return next>current||next==current&&installed.Contains('-');
    }
    internal static async Task<string> CheckUpdate() {
        using(var http=new HttpClient{Timeout=TimeSpan.FromSeconds(20)}) {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PoolDesk/"+BuildInfo.Version);
            using(var doc=await InputPolicy.Json(http,"https://api.github.com/repos/abzalzh/PoolDesk/releases?per_page=30",default)) {
                foreach(var release in doc.RootElement.EnumerateArray()) {
                    if(release.GetProperty("draft").GetBoolean()||release.GetProperty("prerelease").GetBoolean()) continue;
                    string tag=release.GetProperty("tag_name").GetString(); Version version;
                    if(tag==null||!tag.StartsWith("v",StringComparison.OrdinalIgnoreCase)||!Version.TryParse(tag.TrimStart('v','V'),out version)||!IsNewer(version,BuildInfo.Version)) continue;
                    return "https://github.com/abzalzh/PoolDesk/releases/tag/"+Uri.EscapeDataString(tag);
                }
            }
        }
        return null;
    }
}

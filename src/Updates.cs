using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal sealed record ReleaseInfo(string Version, string Notes, string Url, long Size, string Sha256);

internal static class Updates
{
    const string repository = "abzalzh/PoolDesk";
    const int limit = 256 * 1024 * 1024;
    static readonly HttpClient http = Create();
    static HttpClient Create()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PoolDesk/" + BuildInfo.Version);
        return client;
    }
    internal static ReleaseInfo Parse(JsonElement release, string installed)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        string tag = release.GetProperty("tag_name").GetString() ?? "";
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) || version.Build < 0 ||
            version.Revision >= 0 || tag != "v" + version || !SupportTools.IsNewer(version,installed)) return null;
        string name = $"PoolDesk-{version}-Setup.exe";
        string url = $"https://github.com/{repository}/releases/download/{tag}/{name}";
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name || asset.GetProperty("browser_download_url").GetString() != url) continue;
            string digest = asset.TryGetProperty("digest", out var hash) ? hash.GetString() : null;
            long bytes = asset.GetProperty("size").GetInt64();
            if (bytes is <= 0 or > limit || digest?.Length != 71 || !digest.StartsWith("sha256:",StringComparison.Ordinal) || !digest[7..].All(Uri.IsHexDigit)) break;
            return new(version.ToString(), release.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "", url, bytes, digest[7..]);
        }
        throw new InvalidDataException(T("У новой версии нет проверяемого установщика. Установка остановлена.", "The release has no verifiable installer. Installation stopped."));
    }

    internal static async Task<string> Download(HttpClient client, ReleaseInfo info, IProgress<int> progress, CancellationToken token)
    {
        var uri = new Uri(info.Url);
        if (info.Url != $"https://github.com/{repository}/releases/download/v{info.Version}/PoolDesk-{info.Version}-Setup.exe" ||
            !Version.TryParse(info.Version,out _) || info.Size is <= 0 or > limit) throw new InvalidDataException();
        for (int hop = 0; hop < 4; hop++)
        {
            using var response = await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var redirect = response.Headers.Location;
                if (redirect?.IsAbsoluteUri != true || redirect.Scheme != "https" || !redirect.IsDefaultPort || redirect.UserInfo.Length > 0 ||
                    redirect.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com")) throw new InvalidDataException();
                uri = redirect;
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long len && len != info.Size) throw new InvalidDataException();
            string dir = Path.Combine(AppPaths.Root,"Updates",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"PoolDesk-{info.Version}-Setup.exe");
            try
            {
                using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                using (var output = new FileStream(file+".part",FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                {
                    long count = 0; int previous = -1;
                    byte[] buffer = new byte[131072];
                    int n;
                    using var readLimit = CancellationTokenSource.CreateLinkedTokenSource(token);
                    while (true)
                    {
                        readLimit.CancelAfter(TimeSpan.FromSeconds(45));
                        n = await input.ReadAsync(buffer,readLimit.Token).ConfigureAwait(false);
                        readLimit.CancelAfter(Timeout.Infinite);
                        if (n == 0) break;
                        count += n;
                        if (count > info.Size) throw new InvalidDataException();
                        await output.WriteAsync(buffer.AsMemory(0,n),token).ConfigureAwait(false);
                        int percent = (int)(count * 100 / info.Size);
                        if (previous != percent) progress?.Report(previous = percent);
                    }
                    if (count != info.Size) throw new InvalidDataException();
                }
                token.ThrowIfCancellationRequested();
                if (!InstallHistory.Sha(file+".part").Equals(info.Sha256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(T("SHA-256 не совпадает. Установка остановлена.","SHA-256 mismatch. Installation stopped."));
                File.Move(file+".part", file);
                return file;
            }
            finally { if (File.Exists(file+".part")) File.Delete(file+".part"); }
        }
        throw new InvalidDataException();
    }

    internal static async Task Check(Control owner, bool automatic = false)
    {
        string stamp = Path.Combine(AppPaths.Root,"last-check.txt");
        try
        {
            if (automatic && (!AppSettings.Current.AutoUpdates || File.GetLastWriteTimeUtc(stamp) > DateTime.UtcNow.AddDays(-1))) return;
            using var doc = await InputPolicy.Json(http,$"https://api.github.com/repos/{repository}/releases/latest",default);
            var update = Parse(doc.RootElement,BuildInfo.Version);
            if (owner.IsDisposed) return;
            Directory.CreateDirectory(AppPaths.Root);
            File.WriteAllText(stamp,DateTime.UtcNow.ToString("O"));
            if (update == null)
            {
                if (!automatic) DarkForm.ShowMessage(owner.FindForm(),T("Нет более свежей стабильной версии.","No newer stable release found."));
                return;
            }
            if (automatic && (!owner.Enabled || Jobs.Busy || !AppSettings.Current.AutoUpdates)) return;
            automatic = false;
            using var prompt = new UpdatePrompt(update);
            if (prompt.ShowDialog(owner.TopLevelControl) != DialogResult.OK) return;
            var shell = Application.OpenForms.OfType<Shell>().FirstOrDefault();
            if (shell == null || !shell.CanUpdate) throw new InvalidOperationException(T("Заверши операции и сохрани проекты.","Finish current operations and save your projects first."));
            if (owner is Preferences pref) pref.Close();
            string path = prompt.Installer;
            shell.BeginInvoke(new Action(() => Guard(shell, () => {
                if (!shell.CanUpdate) return;
                using var input = File.OpenRead(path);
                if (!Convert.ToHexString(SHA256.HashData(input)).Equals(update.Sha256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) });
                shell.Close();
            })));
        }
        catch (Exception) when (automatic) { /* Offline startup stays quiet. Manual checks show errors. */ }
    }

    internal sealed class UpdatePrompt : DarkForm
    {
        internal string Installer;
        internal UpdatePrompt(ReleaseInfo update)
        {
            Text = "PoolDesk  ·  " + T("Обновление","Update");
            Font = new Font(Design.Face,10); Size = new Size(655,462); MinimumSize = new Size(480,350);
            StartPosition = FormStartPosition.CenterParent;
            var page = Page(); Body.Controls.Add(page);
            Add(page,DeskUI.Text($"PoolDesk   {BuildInfo.Version}  →  {update.Version}",16));
            var notes = ThemeManager.Mark(new Panel { Dock=DockStyle.Fill, AutoScroll=true, Padding=new Padding(12) }, Tone.Surface);
            var body = DeskUI.Text(update.Notes.ReplaceLineEndings());
            body.Location = new Point(12,12); notes.Controls.Add(body);
            notes.Resize += (_,_) => body.MaximumSize = new Size(Math.Max(100,notes.Width-52),0);
            Add(page,notes,true);
            Add(page,DeskUI.Text(T("Запустится Setup для Windows. Portable-копия останется на месте.",
                "Runs Windows Setup. Your portable copy stays in place."),9,Tone.Muted));
            var bar = new SmoothProgress { Height = 5, Dock = DockStyle.Top };
            Add(page,bar);
            var go = Button(T("Скачать Setup","Download Setup") + $"  ·  {update.Size/1048576d:0.0} MiB", () => {}, true);
            var cancel = Button(T("Отмена","Cancel"), () => Close());
            Add(page, Row(go,cancel)); CancelButton = cancel;
            var stop = new CancellationTokenSource();
            FormClosing += (_,_) => stop.Cancel();
            Disposed += (_,_) => stop.Dispose();
            go.Click += (_,_) => _ = GuardAsync(this, async () => {
                if (Installer != null) { DialogResult = DialogResult.OK; return; }
                go.Enabled = false;
                try
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    deadline.CancelAfter(TimeSpan.FromMinutes(10));
                    Installer = await Download(http,update,new Progress<int>(v=>{ if(!IsDisposed) bar.Value=v; }),deadline.Token);
                    if (!IsDisposed) go.Text = T("Закрыть PoolDesk и установить","Close PoolDesk and install");
                }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested)
                { throw new IOException(T("Время загрузки истекло. Повтори попытку.","Download timed out. Try again.")); }
                finally { if(!IsDisposed) go.Enabled = true; }
            });
        }
    }
}

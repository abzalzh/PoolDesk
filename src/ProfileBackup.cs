using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal static class ProfileBackup
{
    static IEnumerable<string> Files()
    {
        foreach (string name in new[] { "settings.json", "recent-pools.json", "language.txt", "stable-folder.txt" })
        {
            string path = Path.Combine(AppPaths.Root,name);
            if (File.Exists(path)) yield return path;
        }
        foreach (string name in new[] { "Projects","Jobs","History","Logs","CrashLogs" })
        {
            string dir = Path.Combine(AppPaths.Root,name);
            if (!Directory.Exists(dir)) continue;
            if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            foreach (var path in Directory.EnumerateFiles(dir))
                if (Path.GetExtension(path) is ".json" or ".log" or ".txt" or ".bak") yield return path;
        }
    }
    internal static void Write(string target, string game)
    {
        if (AppPaths.Inside(target,AppPaths.Root)) throw new IOException(T("Выбери папку вне данных PoolDesk.", "Choose a folder outside PoolDesk data."));
        var hashes = new Dictionary<string,string>();
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var files = Files().Order().ToList();
        string db = string.IsNullOrEmpty(game) ? null : Path.Combine(game,"collection.db");
        if (File.Exists(db)) files.Add(db);
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var file in files)
                {
                    if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
                    string name = file == db ? "osu/collection.db" : "PoolDesk/" + Path.GetRelativePath(AppPaths.Root,file).Replace('\\','/');
                    using var input = File.OpenRead(file);
                    hashes.Add(name, Convert.ToHexString(SHA256.HashData(input)));
                    input.Position = 0;
                    using var entry = zip.CreateEntry(name,CompressionLevel.Fastest).Open();
                    input.CopyTo(entry);
                }
                using var index = zip.CreateEntry("manifest.json").Open();
                JsonSerializer.Serialize(index,new { version = BuildInfo.Version, sha256 = hashes });
            }
            using (var zip = ZipFile.OpenRead(temp))
                foreach (var item in hashes)
                {
                    using var stream = zip.GetEntry(item.Key).Open();
                    if (Convert.ToHexString(SHA256.HashData(stream)) != item.Value) throw new InvalidDataException();
                }
            if (files.Any(file => InstallHistory.Sha(file) != hashes[file == db ? "osu/collection.db" : "PoolDesk/" + Path.GetRelativePath(AppPaths.Root,file).Replace('\\','/')]))
                throw new IOException(T("Данные изменились. Повтори копирование.","Data changed. Retry the backup."));
            File.Move(temp,target);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    internal static async Task Save(Control owner)
    {
        if (Jobs.Busy || Application.OpenForms.OfType<Shell>().Any(s=>!s.CanUpdate))
            throw new InvalidOperationException(T("Заверши операции и сохрани проекты.","Finish current operations and save your projects first."));
        if (!Confirm(owner, T("В ZIP войдут настройки, проекты, задания, история, журналы и доступная collection.db. В архиве есть личные данные. Храни его у себя.",
            "The ZIP contains settings, projects, jobs, history, logs and collection.db if available. It contains personal data. Keep it private."))) return;
        string target = PickFile(owner,"ZIP|*.zip",true,$"PoolDesk-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        if (target == null) return;
        owner.Enabled = false;
        try
        {
            await Task.Run(()=>Write(target,AppSettings.Current.OsuFolder));
            if (!owner.IsDisposed) DarkForm.ShowMessage(owner.FindForm(),T("Копия проверена","Backup verified") + "\n" + target);
        }
        finally { if (!owner.IsDisposed) owner.Enabled = true; }
    }
}

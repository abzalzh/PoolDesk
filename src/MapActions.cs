using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal static class MapActions
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern uint mciSendString(string command, IntPtr result, int size, IntPtr callback);
    static bool playing;
    internal static void Stop()
    {
        if (playing) mciSendString("close pooldeskPreview", IntPtr.Zero, 0, IntPtr.Zero);
        playing = false;
    }

    internal static string AudioFile(LocalMap file)
    {
        if (file == null || file.IsArchive) return null;
        string folder = Path.GetDirectoryName(file.Path);
        string data = Encoding.UTF8.GetString(InputPolicy.ReadFile(file.Path, InputPolicy.DifficultyBytes));
        foreach (var line in data.Split('\n'))
        {
            if (!line.TrimStart().StartsWith("AudioFilename:", StringComparison.OrdinalIgnoreCase)) continue;
            string name = line[(line.IndexOf(':') + 1)..].Trim();
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or "..") return null;
            string path = Path.Combine(folder, name);
            if (Path.GetExtension(name).ToLowerInvariant() is not (".mp3" or ".wav") ||
                !File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
            return path;
        }
        return null;
    }

    static void Play(LocalMap file, Chart map)
    {
        Stop();
        string audio = LocalInventory.StillInstalled(file, map) ? AudioFile(file) : null;
        if (audio == null || mciSendString($"open \"{audio}\" alias pooldeskPreview", IntPtr.Zero, 0, IntPtr.Zero) != 0)
            throw new IOException(T("Не удалось открыть локальный MP3 или WAV. Проверь папку карты.", "Cannot open the local MP3 or WAV. Check the map folder."));
        playing = true;
        if (mciSendString("play pooldeskPreview", IntPtr.Zero, 0, IntPtr.Zero) != 0)
        {
            Stop();
            throw new IOException(T("Windows не удалось воспроизвести аудио.", "Windows could not play this audio file."));
        }
    }

    internal static void Attach(DataGridView grid, Func<int, Chart> chart, Func<Chart, MapMatch> lookup,
        Func<string> stage, Func<Chart, string, Task> install, Func<bool> busy)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false, Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false } };
        grid.ContextMenuStrip = menu;
        grid.Disposed += (_, _) => menu.Dispose();
        grid.VisibleChanged += (_, _) => { if (!grid.Visible) Stop(); };
        grid.CellMouseDown += (_, e) => {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            if (!grid.Rows[e.RowIndex].Selected) grid.ClearSelection();
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[Math.Max(0,e.ColumnIndex)];
        };
        menu.Opening += (_, e) => {
            while (menu.Items.Count > 0) menu.Items[0].Dispose();
            if (grid.CurrentCell == null || grid.CurrentCell.RowIndex >= grid.RowCount) { e.Cancel = true; return; }
            var map = chart(grid.CurrentCell.RowIndex);
            if (map == null) { e.Cancel = true; return; }
            e.Cancel = false;
            var match = lookup(map);
            var p = Palette.Current;
            menu.BackColor = p.Surface; menu.ForeColor = p.Text;
            void Copy(string value)
            {
                Clipboard.SetText(value);
                (grid.TopLevelControl as Shell)?.Notify(T("Скопировано","Copied"));
            }
            void Item(string text, Action action, bool enabled = true)
            {
                var button = menu.Items.Add(text, null, (_, _) => Guard(grid, action));
                button.Enabled = enabled;
                button.Padding = new Padding(10, 5, 10, 5);
                button.ForeColor = enabled ? p.Text : p.Muted;
            }
            Item(T("Открыть на osu.ppy.sh", "Open on osu.ppy.sh"), () => Process.Start(new ProcessStartInfo(map.Url) { UseShellExecute = true })?.Dispose(), map.Id > 0);
            Item(T("Открыть папку карты", "Open beatmap folder"), () => {
                string folder = Path.GetDirectoryName(match.File.Path);
                if (Directory.Exists(folder)) Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
            }, match.Installed);
            Item(T("Прослушать MP3 / WAV", "Play MP3 / WAV"), () => Play(match.File, map), match.Installed);
            if (playing) Item(T("Остановить аудио", "Stop audio"), Stop);
            menu.Items.Add(new ToolStripSeparator());
            Item(T("Скопировать Beatmap ID", "Copy Beatmap ID"), () => Copy(map.Id.ToString()), map.Id > 0);
            Item(T("Скопировать Beatmapset ID", "Copy Beatmapset ID"), () => Copy(map.Set.ToString()), map.Set > 0);
            Item(T("Скопировать ссылку", "Copy link"), () => Copy(map.Url), map.Id > 0);
            Item(T("Скопировать название", "Copy title"), () => Copy(map.Song), !string.IsNullOrEmpty(map.Song));
            menu.Items.Add(new ToolStripSeparator());
            var shell = grid.TopLevelControl as Shell;
            Item(T("В тренировочный проект…", "Add to practice project…"), () => shell.AddToPractice(stage(), map), shell != null && map.Available && !busy());
            Item(T("В коллекцию…", "Add to collection…"), () => _ = GuardAsync(grid, async () => {
                var game = StableRoot(grid);
                if (game == null) return;
                var collections = await Task.Run(() => CollectionStore.Load(game));
                if (grid.IsDisposed || busy() || !grid.Visible) return;
                int index = Choice.Pick(grid.FindForm(), T("Коллекция назначения", "Target collection"),
                    new[] { T("+ Новая коллекция", "+ New collection") }.Concat(collections.Entries.Select(g => g.Name)).ToArray());
                if (index < 0) return;
                string name = index == 0 ? Ask(grid, T("Название коллекции", "Collection name")) : collections.Entries[index - 1].Name;
                if (!string.IsNullOrWhiteSpace(name) && Confirm(grid, map.Song + " [" + map.Difficulty + "] → " + name + "\n" +
                    T("Установить при необходимости и обновить collection.db?", "Install if needed and update collection.db?") + "\n" +
                    (string.IsNullOrEmpty(map.Checksum) ? T("MD5 не указан. Проверка по ID.", "No source MD5. ID check only.") : map.Checksum)))
                    await install(map, name);
            }), map.Available && !busy());
        };
    }

    sealed class MenuColors : ProfessionalColorTable
    {
        public override Color MenuBorder => Palette.Current.Stroke;
        public override Color MenuItemBorder => Palette.Current.Selected;
        public override Color MenuItemSelected => Palette.Current.Selected;
        public override Color ToolStripDropDownBackground => Palette.Current.Surface;
        public override Color SeparatorDark => Palette.Current.Stroke;
        public override Color SeparatorLight => Palette.Current.Surface;
    }
}

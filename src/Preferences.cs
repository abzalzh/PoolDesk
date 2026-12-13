using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using static DeskUI;

internal class Preferences : DarkForm
{
    readonly ListBox categories = new() { Dock = DockStyle.Fill, IntegralHeight = false, AccessibleName = T("Раздел настроек", "Settings category") };
    readonly Panel content = new() { Dock = DockStyle.Fill };
    readonly AppSettings settings = AppSettings.Current.Copy();
    TableLayoutPanel section;
    internal Preferences()
    {
        Text = T("Настройки", "Settings") + " · PoolDesk"; Font = new Font("Segoe UI", 10); Size = new Size(760, 565); MinimumSize = new Size(610, 425); StartPosition = FormStartPosition.CenterParent;
        Body.SuspendLayout(); content.SuspendLayout();
        Body.Padding = new Padding(14);
        var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145)); columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); columns.Controls.Add(categories, 0, 0); columns.Controls.Add(content, 1, 0); Body.Controls.Add(columns);
        StyleList(categories);
        categories.SelectedIndexChanged += (s, e) =>
        {
            for (int i = 0; i < content.Controls.Count; i++) content.Controls[i].Visible = i == categories.SelectedIndex;
        };
        Category(T("Оформление", "Appearance"));
        var theme = DeskUI.Combo(Shell.ThemeLabels()); theme.SelectedIndex = Array.IndexOf(Palette.Themes, settings.Theme); Field(T("Тема приложения", "Theme"), theme);
        var motion = Check(T("Анимации меню и фона", "Menu and background motion"), settings.Motion);
        var language = DeskUI.Combo("Русский", "English"); language.SelectedIndex = L.English ? 1 : 0; Field(T("Язык", "Language"), language);
        var sound = Check(T("Звуки завершения и ошибок", "Completion and error sounds"), settings.Sounds);
        Category("osu!stable");
        var path = Input("osu!.exe"); path.Text = settings.OsuFolder; Field(T("Папка игры", "Game directory"), path);
        Field("", Button(T("Определить / выбрать…", "Detect / browse…"), () =>
        {
            var found = OsuLocator.Find(path.Text); using var f = new FolderBrowserDialog { SelectedPath = found.FirstOrDefault() ?? path.Text };
            if (f.ShowDialog(this) == DialogResult.OK) path.Text = f.SelectedPath;
        }));
        var copies = Number(T("Количество копий collection.db", "Collection backups to keep"), settings.BackupCount, 3, 50);
        var pattern = Input("{pool} — {stage}"); pattern.Text = settings.NamePattern; Field(T("Имя коллекции турнира", "Tournament collection name"), pattern);
        var slotPattern = Input("{pool} · {slot}"); slotPattern.Text = settings.SlotPattern;
        Field(T("Имя коллекции слота","Slot collection name"),slotPattern);
        Field("", DeskUI.Text("{pool}    ·    {stage}    ·    {slot}", 9, Tone.Muted));
        Category(T("Загрузки", "Downloads"));
        var workers = Number(T("Одновременные загрузки", "Parallel downloads"), settings.ParallelDownloads, 1, 6);
        var attempts = Number(T("Попыток на зеркало", "Attempts per mirror"), settings.Attempts, 1, 5);
        var cache = Number(T("Лимит кеша, ГиБ", "Cache limit, GiB"), settings.CacheLimitGB, 1, 50);
        var video = Check(T("Сохранять видео карт", "Include beatmap videos"), settings.IncludeVideo);
        var speed = new NumericUpDown { Minimum = 0, Maximum = 10000, DecimalPlaces = 2, Increment = 0.5m, Value = settings.SpeedMiB };
        Field(T("МиБ/с · 0 без лимита","MiB/s limit · 0 unlimited"), speed);
        Field("", Button(T("Очистить кеш карт", "Clear map cache"), () => { if (Jobs.Busy) throw new IOException(T("Идёт загрузка.", "Download in progress.")); if (Confirm(this, T("Удалить кеш карт PoolDesk?", "Clear PoolDesk's map cache?"))) AppPaths.CleanCache(0); }));
        Category(T("О программе", "About"));
        Field("PoolDesk", DeskUI.Text(BuildInfo.Version, 14)); Field(T("Диагностика", "Diagnostics"), Button(T("Посмотреть и скопировать", "Preview and copy"), () =>
        {
            string d = SupportTools.Diagnostics(); if (Confirm(this, d + "\n\n" + T("Скопировать?", "Copy?"))) Clipboard.SetText(d);
        }));
        Field("", Button(T("Открыть журналы", "Open logs"), SupportTools.OpenLogs));
        var updates = Check(T("Проверять обновления при запуске","Check for updates on startup"),settings.AutoUpdates);
        Field("", Button(T("Проверить обновления", "Check for updates"), () => _ = GuardAsync(this, () => Updates.Check(this))));
        Field("", Button(T("Резервная копия ZIP","Back up to ZIP"), () => _ = GuardAsync(this, () => ProfileBackup.Save(this))));
        Category(T("Зеркала","Mirrors"));
        var autoMirror = Check(T("Выбирать самое отзывчивое зеркало","Choose the fastest responding mirror"),settings.AutoMirror);
        var lifetime = new System.Threading.CancellationTokenSource();
        Disposed += (_,_) => { if (!lifetime.IsCancellationRequested) { lifetime.Cancel(); lifetime.Dispose(); } };
        Button test = null;
        var status = DeskUI.Text("", 9, Tone.Muted);
        test = Button(T("Проверить зеркала","Check mirrors"), () => _ = GuardAsync(this, async () => {
            test.Enabled = false; status.Text = T("Проверяю…","Checking…");
            try {
                var health = await MirrorHealth.Measure(lifetime.Token, true);
                if (!IsDisposed) status.Text = string.Join("\n",health.Select(p=>p.Key + "    ·    " + (p.Value == null ?
                    T("Нет ответа","Unavailable") : T("Работает","Online") + "   " + p.Value + T(" мс"," ms"))));
            } finally { if (!IsDisposed) test.Enabled = true; }
        }));
        Field("", Row(test, status));
        var mirrors = new ListBox { Height = 140, IntegralHeight = false }; StyleList(mirrors); mirrors.Height = mirrors.ItemHeight * settings.Mirrors.Count + 6; mirrors.Items.AddRange(settings.Mirrors.ToArray()); Field(T("Приоритет зеркал", "Mirror priority"), mirrors);
        Field("", Button(T("Поднять выбранное зеркало", "Move selected mirror up"), () => { int i = mirrors.SelectedIndex; if (i <= 0) return; var item = mirrors.SelectedItem; mirrors.Items.RemoveAt(i); mirrors.Items.Insert(i - 1, item); mirrors.SelectedIndex = i - 1; }));
        var save = Button(T("Сохранить", "Save"), () =>
        {
            string osu = path.Text.Trim(); if (osu.Length > 0 && !OsuLocator.Valid(osu)) throw new IOException(T("В выбранной папке нет osu!.exe.", "Selected folder does not contain osu!.exe."));
            if (string.IsNullOrWhiteSpace(pattern.Text)) throw new IOException(T("Введи шаблон имени.", "Enter a name template."));
            if (!slotPattern.Text.Contains("{slot}")) throw new InvalidOperationException(T("Укажи {slot} в шаблоне слота.","Include {slot} in the slot template."));
            settings.SlotPattern = slotPattern.Text.Trim(); settings.SpeedMiB = speed.Value; settings.AutoMirror = autoMirror.Checked;
            settings.NamePattern = pattern.Text.Trim(); settings.OsuFolder = osu; settings.Theme = Palette.Themes[theme.SelectedIndex]; settings.Motion = motion.Checked;
            settings.BackupCount = (int)copies.Value; settings.ParallelDownloads = (int)workers.Value; settings.Attempts = (int)attempts.Value; settings.CacheLimitGB = (int)cache.Value;
            settings.IncludeVideo = video.Checked; settings.Sounds = sound.Checked; settings.Mirrors = mirrors.Items.Cast<string>().ToList();
            settings.AutoUpdates = updates.Checked;
            settings.Language = language.SelectedIndex == 1 ? "en" : "ru";
            settings.Apply();
            L.Load();
            DialogResult = DialogResult.OK;
        }, true);
        var close = Button(T("Отмена", "Cancel"), () => DialogResult = DialogResult.Cancel);
        var footer = Row(save, close); footer.FlowDirection = FlowDirection.RightToLeft; footer.Dock = DockStyle.Bottom; Body.Controls.Add(footer); AcceptButton = save; CancelButton = close;
        section.ResumeLayout(false);
        categories.SelectedIndex = 0;
        content.ResumeLayout(true); Body.ResumeLayout(true);
    }
    internal void SelectGameTab() => categories.SelectedIndex = 1;
    void Category(string name)
    {
        section?.ResumeLayout(false);
        var tab = new Panel { Dock = DockStyle.Fill, Visible = false, AutoScroll = true };
        categories.Items.Add(name); content.Controls.Add(tab);
        section = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(14) };
        section.SuspendLayout();
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43)); section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
        tab.Controls.Add(section); var heading = DeskUI.Text(name, 16); Add(section, heading); section.SetColumnSpan(heading, 2);
    }
    void Field(string caption, Control c)
    {
        int row = section.RowStyles.Count;
        section.RowCount = row + 1;
        section.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        c.Dock = DockStyle.Fill;
        if (caption.Length == 0)
        {
            section.Controls.Add(c, 0, row);
            section.SetColumnSpan(c, 2);
            if (c is Button) c.Anchor = AnchorStyles.Right;
            return;
        }
        section.Controls.Add(DeskUI.Text(caption), 0, row);
        section.Controls.Add(c, 1, row);
    }
    CheckBox Check(string caption, bool value) { var c = new CheckBox { Text = caption, AutoSize = true, Checked = value }; Field("", c); return c; }
    NumericUpDown Number(string caption, int value, int min, int max) { var c = new NumericUpDown { Maximum = max, Minimum = min, Value = value }; Field(caption, c); return c; }
}

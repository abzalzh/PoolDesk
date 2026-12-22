using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static DeskUI;

internal sealed class StageInstall : DarkForm
{
    readonly ComboBox scope = Combo();
    readonly TextBox name = Input("");
    readonly CheckBox create = new() { AutoSize = true, Checked = true, Margin = new Padding(0, 12, 0, 2) };
    readonly List<List<Chart>> choices = new();
    internal List<Chart> Maps => choices[scope.SelectedIndex];
    internal string Collection => create.Checked ? name.Text.Trim() : "";

    internal StageInstall(Stage stage, List<Chart> visible, List<Chart> selected, string suggestion)
    {
        Text = T("Установить в osu!stable", "Install in osu!stable");
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font(Design.Face, Design.Body);
        Size = new Size(540, 355);
        MinimumSize = new Size(420, 310);
        MaximizeBox = MinimizeBox = false;
        Body.AutoScroll = true;
        var page = Page();
        page.Dock = DockStyle.Top;
        page.AutoSize = true;
        Body.Controls.Add(page);
        var title = DeskUI.Text(stage.Name, Design.Section);
        title.AutoSize = false;
        title.AutoEllipsis = true;
        title.Dock = DockStyle.Top;
        title.Height = title.Font.Height + 6;
        Add(page, title);
        void Option(string label, List<Chart> maps)
        {
            scope.Items.Add(label + "  ·  " + maps.Count);
            choices.Add(maps);
        }
        if (selected.Count > 0 && selected.Count < visible.Count)
            Option(T("Выделенные карты", "Selected maps"), selected);
        if (visible.Count > 0 && visible.Count < stage.Maps.Count)
            Option(T("Карты по фильтру", "Filtered maps"), visible);
        Option(T("Вся стадия", "Entire stage"), stage.Maps);
        scope.AccessibleName = T("Какие карты установить", "Maps to install");
        scope.SelectedIndex = 0;
        scope.Dock = DockStyle.Top;
        Add(page, scope);
        create.Text = T("Добавить в коллекцию", "Add to collection");
        Add(page, create);
        name.AccessibleName = name.PlaceholderText = T("Название коллекции", "Collection name");
        name.Dock = DockStyle.Top;
        name.Text = suggestion;
        Add(page, name);
        var ok = Button(T("Установить", "Install"), () => DialogResult = DialogResult.OK, true);
        var cancel = Button(T("Отмена", "Cancel"), () => DialogResult = DialogResult.Cancel);
        void ValidateName()
        {
            name.Enabled = create.Checked;
            ok.Enabled = !create.Checked || name.Text.Trim().Length > 0;
        }
        create.CheckedChanged += (_, _) => ValidateName();
        name.TextChanged += (_, _) => ValidateName();
        ValidateName();
        var actions = Row(ok, cancel);
        actions.Margin = new Padding(0, 12, 0, 0);
        Add(page, actions);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}

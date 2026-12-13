using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

class RecentPool {
    public string Name="", Url="";
    internal int PageIndex => Pool.TrySource(Url, out var kind, out _) ? (kind == "tournaments" ? 2 : 1) : -1;
    string Identity => Pool.TrySource(Url, out var kind, out var id) ? kind + "/" + id : "";
    static readonly object fileLock = new();
    public override string ToString() => Name+"   ·   "+Url;
    internal static string FileName => Path.Combine(AppPaths.Root,"recent-pools.json");
    internal static List<RecentPool> Read() {
        try { lock (fileLock) return AppPaths.Load<List<RecentPool>>(FileName).Where(p => p != null && p.PageIndex > 0)
                    .DistinctBy(p => p.Identity).Take(100).ToList(); }
        catch(Exception e) { CrashLog.Write(e); return new List<RecentPool>(); }
    }
    internal static void Record(Pool pool) {
        var item = new RecentPool { Name = pool.Name, Url = pool.Source };
        if (item.PageIndex < 0) return;
        lock (fileLock) {
            var entries = Read(); entries.RemoveAll(x => x.Identity == item.Identity);
            entries.Insert(0, item); AppPaths.Save(FileName, entries.Take(100).ToList());
        }
    }
}

static class CrashLog {
    internal static string Folder => Path.Combine(AppPaths.Root,"CrashLogs");
    internal static void Write(Exception error) {
        try {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder,DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N")+".log"),
                DateTimeOffset.Now+"  PoolDesk "+BuildInfo.Version+"  "+Environment.OSVersion+Environment.NewLine+Privacy.Redact(error.ToString()));
        } catch { }
    }
}

static class Choice {
    internal static string CollectionName(Form owner,string initialName,int mapCount) {
        using var form = new DarkForm { Text=UiText.Pick("Установить слот", "Install slot"),
            StartPosition=FormStartPosition.CenterParent,Size=new Size(620,255),
            Font=new Font("Segoe UI",10),ForeColor=Window.Ink };
        var layout = new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(18),ColumnCount=1,RowCount=3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        var label = new Label { Dock=DockStyle.Fill,Text=UiText.Pick("Карты из всех стадий: ","Maps from all stages: ")+mapCount+"\n"+
            UiText.Pick("Название коллекции:","Collection name:") };
        var input = new TextBox { Dock=DockStyle.Top,Text=initialName,BackColor=Window.Surface,ForeColor=Window.Ink };
        var buttons = new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft };
        var ok = new ReadableButton { Text=UiText.Pick("Установить","Install"),Width=145,Height=34,FlatStyle=FlatStyle.Flat,
            BackColor=Window.Pink,ForeColor=Window.Bg,DialogResult=DialogResult.OK };
        var cancel = new ReadableButton { Text=UiText.Pick("Отмена","Cancel"),Width=110,Height=34,FlatStyle=FlatStyle.Flat,
            BackColor=Window.Surface,ForeColor=Window.Ink,DialogResult=DialogResult.Cancel };
        input.TextChanged += (s,e) => ok.Enabled=!string.IsNullOrWhiteSpace(input.Text);
        ok.Enabled=!string.IsNullOrWhiteSpace(input.Text);
        buttons.Controls.Add(ok); buttons.Controls.Add(cancel);
        layout.Controls.Add(label,0,0); layout.Controls.Add(input,0,1); layout.Controls.Add(buttons,0,2);
        form.Body.Controls.Add(layout); form.AcceptButton=ok; form.CancelButton=cancel;
        ThemeManager.Apply(form,AppSettings.Current.Theme=="Light");
        form.Shown += (s,e) => { input.Focus(); input.SelectAll(); };
        return form.ShowDialog(owner)==DialogResult.OK ? input.Text.Trim() : null;
    }

    internal static int Pick(Form owner,string title,string[] items,int current=0) {
        using var form=new DarkForm {Text=title,StartPosition=FormStartPosition.CenterParent,Size=new Size(610,400),Font=new Font("Segoe UI Variable Text",10),ForeColor=Window.Ink};
        var list=new ListBox {Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,BackColor=Window.Surface,ForeColor=Window.Ink,IntegralHeight=false,HorizontalScrollbar=true,ItemHeight=32,DrawMode=DrawMode.OwnerDrawFixed};
        list.DrawItem+=(s,e)=> {
            if(e.Index<0) return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            using var brush=new SolidBrush(selected?Palette.Current.Selected:list.BackColor);
            e.Graphics.FillRectangle(brush,e.Bounds);
            TextRenderer.DrawText(e.Graphics,items[e.Index],list.Font,Rectangle.Inflate(e.Bounds,-10,0),selected?Palette.Current.Text:list.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        using var tip = new ToolTip();
        int hover = -1;
        list.MouseMove += (_, e) => {
            int i = list.IndexFromPoint(e.Location);
            if (hover == i) return;
            hover = i; tip.SetToolTip(list, i < 0 ? null : items[i]);
        };
        form.KeyPreview = true; form.KeyDown += (_, e) => { if(e.KeyCode == Keys.Escape) form.DialogResult = DialogResult.Cancel; };
        list.Items.AddRange(items);
        if(items.Length>0) list.SelectedIndex=Math.Clamp(current,0,items.Length-1);
        var ok=new Button {Text=UiText.Pick("Выбрать","Select"),Dock=DockStyle.Bottom,Height=40,FlatStyle=FlatStyle.Flat,BackColor=Window.Pink,ForeColor=Window.Bg,DialogResult=DialogResult.OK};
        list.DoubleClick+=(s,e)=>form.DialogResult=DialogResult.OK;
        form.Body.Padding=new Padding(16); form.Body.Controls.Add(list); form.Body.Controls.Add(ok); form.AcceptButton=ok;
        ThemeManager.Apply(form,AppSettings.Current.Theme=="Light");
        return form.ShowDialog(owner)==DialogResult.OK?list.SelectedIndex:-1;
    }
}

class ReadableButton : Button {
    internal bool NavigationActive;
    bool hover,pressed;
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=pressed=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){pressed=true;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e) {
        var p=Palette.Current;var g=e.Graphics;g.Clear(Parent?.BackColor??p.Canvas);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int inset=Math.Max(1,DeviceDpi/96),r=Math.Min(Math.Min(Width,Height)-3,2*Design.Radius*DeviceDpi/96);
        if(r<2)return;
        var rect=new Rectangle(inset,inset,Width-2*inset-1,Height-2*inset-1);
        using var shape=new System.Drawing.Drawing2D.GraphicsPath();
        shape.AddArc(rect.Left,rect.Top,r,r,180,90);shape.AddArc(rect.Right-r,rect.Top,r,r,270,90);
        shape.AddArc(rect.Right-r,rect.Bottom-r,r,r,0,90);shape.AddArc(rect.Left,rect.Bottom-r,r,r,90,90);shape.CloseFigure();
        var fill=!Enabled?p.Raised:NavigationActive?p.Selected:pressed?FlatAppearance.MouseDownBackColor:hover?FlatAppearance.MouseOverBackColor:BackColor;
        using var bg=new SolidBrush(fill.IsEmpty?BackColor:fill);g.FillPath(bg,shape);
        if(FlatAppearance.BorderSize!=0){using var pen=new Pen(Enabled?FlatAppearance.BorderColor:p.Stroke);g.DrawPath(pen,shape);}
        if(NavigationActive){using var rail=new Pen(p.Accent,3*inset);g.DrawLine(rail,rect.X+4,rect.Y+7,rect.X+4,rect.Bottom-7);}
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|
            (TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter);
        var textRect=Rectangle.Inflate(rect,-8*inset,-2);
        TextRenderer.DrawText(g,Text,Font,textRect,Enabled?ForeColor:p.Muted,flags);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(rect,-4,-4),ForeColor,BackColor);
    }
}

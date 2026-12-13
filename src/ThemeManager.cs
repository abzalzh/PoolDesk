using System;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class Palette {
    internal readonly Color Canvas, Surface, Raised, Stroke, Text, Muted, Accent, OnAccent, Selected, Warning;
    private Palette(params string[] values) {
        var c=values.Select(x=>ColorTranslator.FromHtml("#"+x)).ToArray();
        (Canvas,Surface,Raised,Stroke,Text,Muted,Accent,OnAccent,Selected,Warning)=(c[0],c[1],c[2],c[3],c[4],c[5],c[6],c[7],c[8],c[9]);
    }
    internal static readonly string[] Themes={"System","Dark","Light","Purple"};
    internal static readonly Palette Dark=new("0B0D13","151923","202635","475065","F4F6FB","B2BCD0","B6A4FF","19132E","35304F","F2C27D");
    internal static readonly Palette Light=new("F4F5FA","FFFFFF","EBECF4","788397","202234","4B5369","583DA5","FFFFFF","E1D9FC","784604");
    internal static readonly Palette Purple=new("181322","241C32","332740","665573","F8F2FB","C9B9D3","D1ACF3","281534","463152","F4C680");
    internal Color SlotInk(string slot) {
        string code = (slot ?? "").ToUpperInvariant();
        if (code.StartsWith("HD")) return Warning;
        if (code.StartsWith("HR")) return this == Light ? Color.FromArgb(139, 52, 78) : Color.FromArgb(244, 169, 189);
        if (code.StartsWith("NM")) return this == Light ? Color.FromArgb(32, 96, 92) : Color.FromArgb(146, 216, 204);
        if (code.StartsWith("DT")) return this == Light ? Color.FromArgb(37,79,140) : Color.FromArgb(151,201,255);
        if (code.StartsWith("FM")) return this == Light ? Color.FromArgb(59,102,39) : Color.FromArgb(178,222,141);
        if (code.StartsWith("TB")) return this == Light ? Color.FromArgb(134,65,16) : Color.FromArgb(255,180,122);
        return Accent;
    }
    static Palette system;
    internal static void RefreshSystem() => system = null;
    internal static Palette Current {
        get {
            var theme=AppSettings.Current.Theme;
            if(theme=="System") {
                if (system != null) return system;
                try { theme=Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==1?"Light":"Dark"; }
                catch { theme="Dark"; }
                system = theme == "Light" ? Light : Dark;
            }
            return theme=="Light"?Light:theme=="Purple"?Purple:Dark;
        }
    }
}
internal enum Tone { Canvas, Surface, Raised, Accent, Muted, Warning }
internal static class ThemeManager {
    sealed class Role { public Tone Value; public ControlChrome Chrome; }
    static readonly ConditionalWeakTable<Control,Role> roles=new();
    internal static T Mark<T>(T c,Tone tone) where T:Control { roles.GetOrCreateValue(c).Value=tone; return c; }
    static Tone Initial(Control c) {
        if(c is CaptionButton) return Tone.Canvas;
        if(c is Button && c.BackColor.ToArgb()==Window.Pink.ToArgb()) return Tone.Accent;
        if(c.ForeColor.ToArgb()==Window.Muted.ToArgb() && c is Label) return Tone.Muted;
        if(c is TextBoxBase or ListBox or ComboBox or NumericUpDown or Button or DataGridView || c.BackColor.ToArgb()==Window.Surface.ToArgb()) return Tone.Surface;
        return Tone.Canvas;
    }
    internal static void Apply(Control root,bool light) => Apply(root,light ? Palette.Light : Palette.Current);
    static void PaintArrows(object sender, PaintEventArgs e)
    {
        if (SystemInformation.HighContrast || sender is not Control c) return;
        var p = Palette.Current;
        var g = e.Graphics;
        g.Clear(p.Raised);
        int mid = c.Width/2, y = c.Height/4;
        using var pen = new Pen(p.Text,1.4f);
        g.DrawLines(pen,new[]{new Point(mid-3,y+1),new Point(mid,y-2),new Point(mid+3,y+1)});
        g.DrawLines(pen,new[]{new Point(mid-3,c.Height-y-2),new Point(mid,c.Height-y+1),new Point(mid+3,c.Height-y-2)});
    }
    internal static void Apply(Control root) => Apply(root,Palette.Current);
    internal static void Apply(Control c,Palette p) {
        var style=roles.GetValue(c,x=>new Role{Value=Initial(x)});
        var role=style.Value;
        if (c is NumericUpDown numeric)
        {
            numeric.BorderStyle = BorderStyle.FixedSingle;
            foreach (Control arrows in numeric.Controls)
                if (arrows is not TextBoxBase)
                {
                    arrows.Paint -= PaintArrows;
                    arrows.Paint += PaintArrows;
                }
        }
        if (c is TextBox input) input.BorderStyle=BorderStyle.FixedSingle;
        if (c is ComboBox box) box.FlatStyle=FlatStyle.Flat;
        if (c is TextBox or ComboBox or ScrollBar or NumericUpDown or ScrollableControl { AutoScroll: true } and not Form) style.Chrome ??= new ControlChrome(c);
        Color bg=role switch { Tone.Accent=>p.Accent,Tone.Raised=>p.Raised,Tone.Surface=>p.Surface,_=>p.Canvas };
        Color fg=role switch { Tone.Accent=>p.OnAccent,Tone.Muted=>p.Muted,Tone.Warning=>p.Warning,_=>p.Text };
        c.BackColor=c is Label or CheckBox ? c.Parent?.BackColor??bg : bg;
        c.ForeColor=fg;
        if(c is Label label && label.Parent is GeometryPanel) label.BackColor=Color.Transparent;
        if(c is LinkLabel link) { link.LinkColor=p.Accent; link.ActiveLinkColor=p.Text; link.VisitedLinkColor=p.Accent; }
        if(c is Button b) {
            b.UseVisualStyleBackColor=false; b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderColor=role==Tone.Accent?p.Accent:p.Stroke;
            b.FlatAppearance.MouseOverBackColor=Design.Hover(p, role==Tone.Accent); b.FlatAppearance.MouseDownBackColor=role==Tone.Accent?p.Accent:p.Raised;
        }
        if(c is DataGridView g) {
            g.EnableHeadersVisualStyles=false; g.BackgroundColor=p.Surface; g.GridColor=p.Stroke;
            // The getter can return a merged style rather than the stored instance.
            g.DefaultCellStyle = new DataGridViewCellStyle(g.DefaultCellStyle) {
                BackColor=p.Surface, ForeColor=p.Text, SelectionBackColor=p.Selected, SelectionForeColor=p.Text
            };
            g.AlternatingRowsDefaultCellStyle.BackColor=p.Raised; g.AlternatingRowsDefaultCellStyle.ForeColor=p.Text;
            g.ColumnHeadersDefaultCellStyle.BackColor=p.Raised; g.ColumnHeadersDefaultCellStyle.ForeColor=p.Muted;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor=p.Raised; g.ColumnHeadersDefaultCellStyle.SelectionForeColor=p.Text;
            foreach(DataGridViewColumn col in g.Columns) if(!col.DefaultCellStyle.ForeColor.IsEmpty) col.DefaultCellStyle.ForeColor=p.Accent;
        }
        foreach(Control child in c.Controls) Apply(child,p);
        c.Invalidate();
    }
}

using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class DeskGrid : DataGridView
{
    public DeskGrid() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (HorizontalScrollBar.Visible && VerticalScrollBar.Visible && !SystemInformation.HighContrast)
        {
            using var brush = new SolidBrush(BackgroundColor);
            e.Graphics.FillRectangle(brush, VerticalScrollBar.Left, HorizontalScrollBar.Top,
                VerticalScrollBar.Width, HorizontalScrollBar.Height);
        }
    }
}

internal static class Design
{
    internal const string Face = "Segoe UI";
    internal const float Body = 10, Heading = 17, Section = 13;
    internal const int Gap = 8, Inset = 18, ControlHeight = 34, RowHeight = 36, Radius = 8, Icon = 22;
    internal const int SlideFrame = 15, SlideDuration = 175, MotionFrame = 33, SearchDelay = 145;
    internal const int FeedbackDuration = 140;
    internal static bool Animate => AppSettings.Current.Motion && SystemInformation.UIEffectsEnabled && !SystemInformation.HighContrast;
    internal static Color Blend(Color from,Color to,double t) => Color.FromArgb(
        (int)Math.Round(from.R + (to.R-from.R)*t), (int)Math.Round(from.G + (to.G-from.G)*t), (int)Math.Round(from.B + (to.B-from.B)*t));
    internal static Color Hover(Palette p, bool primary) => primary ? Color.FromArgb(
        (p.Accent.R * 9 + p.Text.R) / 10, (p.Accent.G * 9 + p.Text.G) / 10, (p.Accent.B * 9 + p.Text.B) / 10) : p.Selected;
}

// Keep native editing, scrolling, accessibility and keyboard handling. Paint just the chrome.
internal sealed class ControlChrome : NativeWindow
{
    const int Paint = 0x0f, NcPaint = 0x85, Print = 0x317, PrintClient = 0x318;
    readonly Control owner;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetWindowDC(IntPtr handle);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr handle, IntPtr dc);
    internal ControlChrome(Control control)
    {
        owner = control;
        control.HandleCreated += (_, _) => AssignHandle(control.Handle);
        control.HandleDestroyed += (_, _) => ReleaseHandle();
        if (control.IsHandleCreated) AssignHandle(control.Handle);
        if (control is TextBox input && input.PlaceholderText.Length != 0)
            input.TextChanged += (_, _) => { if (input.TextLength <= 1) input.Invalidate(); };
        control.GotFocus += (_, _) => control.Invalidate();
        control.LostFocus += (_, _) => control.Invalidate();
    }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg is not (Paint or NcPaint or Print or PrintClient or 0x114 or 0x115) || owner.IsDisposed ||
            owner.Width < 3 || owner.Height < 3 || SystemInformation.HighContrast || Handle == IntPtr.Zero) return;
        if (owner is ScrollableControl view && !view.VerticalScroll.Visible && !view.HorizontalScroll.Visible) return;
        bool printing = m.Msg is Print or PrintClient;
        IntPtr dc = printing ? m.WParam : GetWindowDC(Handle);
        if (dc == IntPtr.Zero) return;
        try
        {
            using var g = Graphics.FromHdc(dc);
            var p = Palette.Current;
            if (owner is ScrollBar scroll)
                PaintScroll(g, scroll.ClientRectangle, scroll is VScrollBar, scroll.Maximum - scroll.Minimum + 1,
                    scroll.LargeChange, scroll.Value - scroll.Minimum, scroll.ClientRectangle.Contains(scroll.PointToClient(Control.MousePosition)), p);
            else if (owner is ScrollableControl panel)
            {
                Size client = panel.ClientSize;
                Point mouse = panel.PointToClient(Control.MousePosition);
                if (panel.VerticalScroll.Visible)
                    PaintScroll(g, new Rectangle(client.Width, 0, panel.Width - client.Width, client.Height), true,
                        panel.DisplayRectangle.Height, client.Height, -panel.AutoScrollPosition.Y, mouse.X >= client.Width && panel.Bounds.Size.Width > mouse.X && mouse.Y >= 0 && mouse.Y < client.Height, p);
                if (panel.HorizontalScroll.Visible)
                    PaintScroll(g, new Rectangle(0, client.Height, client.Width, panel.Height - client.Height), false,
                        panel.DisplayRectangle.Width, client.Width, -panel.AutoScrollPosition.X, mouse.Y >= client.Height && panel.Height > mouse.Y && mouse.X >= 0 && mouse.X < client.Width, p);
            }
            else
            {
                int w = owner.Width, h = owner.Height;
                if (owner is TextBox { TextLength: 0, Multiline: false } input && input.PlaceholderText.Length > 0 && (printing || m.Msg == Paint))
                {
                    var area = Rectangle.Inflate(new Rectangle(0, 0, w, h), -2, -2);
                    using var bg = new SolidBrush(input.BackColor);
                    if (input.Focused) { area.X += 3; area.Width = Math.Max(0, area.Width - 3); }
                    g.FillRectangle(bg, area);
                    TextRenderer.DrawText(g, input.PlaceholderText, input.Font, area, p.Muted,
                        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                if (owner is ComboBox)
                {
                    int width = Math.Min(w - 1, SystemInformation.VerticalScrollBarWidth + 2);
                    using var fill = new SolidBrush(p.Raised);
                    g.FillRectangle(fill, w - width, 0, width, h);
                    using var ink = new Pen(p.Muted, 1.5f);
                    int x = w - width / 2, y = h / 2;
                    g.DrawLines(ink, new[] { new Point(x-4,y-2), new Point(x,y+2), new Point(x+4,y-2) });
                }
                using var border = new Pen(owner.ContainsFocus ? p.Accent : p.Stroke);
                g.DrawRectangle(border, 0, 0, w-1, h-1);
                if (owner is ComboBox) g.DrawRectangle(border, 1, 1, w-3, h-3);
            }
        }
        finally { if (!printing) ReleaseDC(Handle, dc); }
    }
    static void PaintScroll(Graphics g, Rectangle area, bool vertical, int range, int page, int value, bool hover, Palette p)
    {
        int w = vertical ? area.Width : area.Height, length = vertical ? area.Height : area.Width;
        if (w < 3 || length <= 2*w || range <= 0) return;
        using var track = new SolidBrush(p.Surface);
        g.FillRectangle(track, area);
        int available = length - 2*w;
        int thumb = Math.Min(available, Math.Max(w, (int)((long)available * page / range)));
        int offset = w + (int)((long)(available-thumb) * value / Math.Max(1, range-page));
        int width = Math.Max(3, w/3), start = (w-width)/2 + (vertical ? area.X : area.Y);
        using var ink = new SolidBrush(hover ? p.Accent : p.Muted);
        g.FillRectangle(ink, vertical ? new Rectangle(start,offset,width,thumb) : new Rectangle(offset,start,thumb,width));
        using var line = new Pen(p.Muted);
        foreach (int sign in new[] {-1, 1})
        {
            int pos = sign < 0 ? w/2 : length-w/2;
            Point Pt(int a,int b) => vertical ? new Point(area.X+w/2+a,pos+b*sign) : new Point(pos+b*sign,area.Y+w/2+a);
            g.DrawLines(line, new[]{Pt(-3,-1),Pt(0,2),Pt(3,-1)});
        }
    }
}

class DarkComboBox : ComboBox
{
    readonly ToolTip hint = new();
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        string value = Text;
        hint.SetToolTip(this, TextRenderer.MeasureText(value, Font).Width + 30 > Width ? value : null);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) hint.Dispose();
        base.Dispose(disposing);
    }
    protected override void OnDropDown(EventArgs e)
    {
        int width = Width;
        foreach (var item in Items.Cast<object>().Take(200))
            width = Math.Max(width, TextRenderer.MeasureText(GetItemText(item), Font).Width + 36);
        DropDownWidth = Math.Min(width, Screen.FromControl(this).WorkingArea.Width);
        base.OnDropDown(e);
    }
}

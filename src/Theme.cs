using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

class SmoothProgress : Control {
    int current, maximum = 100;
    double shown, start, target;
    long began;
    readonly Timer timer = new() { Interval = Design.SlideFrame };
    void Advance()
    {
        target = Math.Clamp((double)current/maximum,0,1);
        if (!Visible || !Design.Animate || target <= shown)
        {
            timer.Stop(); shown = target; Invalidate(); return;
        }
        start = shown; began = Environment.TickCount64; timer.Start();
    }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    [DefaultValue(100)]
    public int Maximum { get { return maximum; } set { if(maximum==value) return; maximum = Math.Max(1,value); Advance(); } }
    [DefaultValue(0)]
    public int Value { get { return current; } set { current = Math.Max(0,value); Advance(); } }
    public SmoothProgress() {
        timer.Tick += (_,_) => {
            double t = Math.Min(1, (Environment.TickCount64 - began)/(double)Design.FeedbackDuration);
            if (!Visible || !Design.Animate) t=1;
            shown = start + (target-start)*(1-(1-t)*(1-t));
            if(t>=1) timer.Stop();
            Invalidate();
        };
        DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw,true); }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(Palette.Current.Stroke);
        int width = (int)(ClientSize.Width * shown);
        if(width > 0) using(var brush = new LinearGradientBrush(ClientRectangle,Palette.Current.Accent,Palette.Current.Muted,0f))
            e.Graphics.FillRectangle(brush,0,0,width,Height);
    }
}

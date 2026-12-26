using System.Drawing.Drawing2D;

internal static class DownloadFeedbackMotion
{
    internal static (float Offset, float Alpha) Arrival(float progress)
    {
        float t = Math.Clamp(progress, 0, 1);
        if(t>=1) return (0,0);
        float offset = -40 * (1 - GlassMotion.EaseOut(t)) - 4 * MathF.Sin(MathF.PI * t);
        return (offset, Math.Min(GlassMotion.EaseOut(t * 5), GlassMotion.EaseOut((1-t)*5)));
    }
    internal static float SavedOffset(float progress)
    {
        float t = Math.Clamp(progress, 0, 1);
        return t >= 1 ? 0 : -7 * MathF.Sin(2 * MathF.PI * t) * (1-t);
    }
    internal static Rectangle Position(Rectangle anchor, Rectangle area, Size size, int gap, float offset)
    {
        int x = anchor.Right - size.Width;
        int y = anchor.Bottom + gap;
        if (y + size.Height > area.Bottom) y = anchor.Top - gap - size.Height;
        return new Rectangle(
            Math.Clamp(x + (int)MathF.Round(offset), area.Left, Math.Max(area.Left, area.Right-size.Width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom-size.Height)), size.Width, size.Height);
    }
}

// The feedback floats above native WebKit HWNDs without changing the
// browser's focus, mouse hit tests, or tab order. It is never an OS notification.
internal sealed class DownloadFeedback : IDisposable
{
    private readonly Form _owner;
    private readonly Func<Rectangle> _anchor;
    private readonly Func<ChromePalette> _palette;
    private readonly AnimationPulse _pulse = new();
    private readonly System.Windows.Forms.Timer _hold = new() { Interval = 3900 };
    private Bubble? _bubble;
    private long _started;
    private bool _complete;
    private int _completedCount;

    internal DownloadFeedback(Form owner, Func<Rectangle> anchor, Func<ChromePalette> palette)
    {
        _owner = owner; _anchor = anchor; _palette = palette;
        _pulse.Tick += (_, _) => Frame();
        _hold.Tick += (_, _) => Reset();
        _owner.Move += Relayout;
        _owner.Resize += Relayout;
        _owner.VisibleChanged += Relayout;
    }

    internal void ShowApproved()
    {
        if (_complete || !GlassMotion.Enabled || !Available) return;
        Show(false);
    }
    internal void ShowCompleted()
    {
        if (!Available) return;
        _completedCount = _complete ? Math.Min(_completedCount+1, 999) : 1;
        Show(true);
    }
    private bool Available => !_owner.IsDisposed && _owner.Visible &&
        _owner.WindowState != FormWindowState.Minimized && _anchor().Width > 0;

    private void Show(bool complete)
    {
        _bubble?.Dispose();
        _hold.Stop();
        _pulse.Stop();
        _complete = complete;
        _started = GlassMotion.Now;
        _bubble = new Bubble(_palette(), _owner.DeviceDpi, complete,
            _completedCount > 1 ? $"{_completedCount} downloads saved" : "Download saved");
        if (!complete) _bubble.Opacity = 0;
        if (!Place(0)) { Reset(); return; }
        _bubble.Show(_owner);
        if (complete) _hold.Start();
        if (GlassMotion.Enabled) _pulse.Start();
    }
    private void Frame()
    {
        if (_bubble is null || !Available) { Reset(); return; }
        bool motion = GlassMotion.Enabled;
        float t = GlassMotion.Progress(_started, _complete ? 290 : 310);
        if (!_complete)
        {
            if (!motion || t >= 1) { Reset(); return; }
            var frame = DownloadFeedbackMotion.Arrival(t);
            Place(frame.Offset);
            _bubble.Opacity = frame.Alpha;
            return;
        }
        Place(0, motion ? DownloadFeedbackMotion.SavedOffset(t) : 0);
        if (!motion || t >= 1) _pulse.Stop();
    }
    private bool Place(float offset, float vertical = 0)
    {
        if (_bubble is null || !Available) return false;
        Rectangle anchor = _anchor();
        if (!_complete) anchor.Width = Math.Max(1, (anchor.Width + _bubble.Width) / 2);
        anchor.Offset(0, (int)MathF.Round(vertical * _owner.DeviceDpi / 96f));
        Rectangle area = Rectangle.Intersect(_owner.Bounds, Screen.FromRectangle(anchor).WorkingArea);
        if (area.Width < _bubble.Width || area.Height < _bubble.Height) return false;
        _bubble.Bounds = DownloadFeedbackMotion.Position(anchor, area, _bubble.Size, _complete ? 7 : 0,
            offset * _owner.DeviceDpi / 96f);
        return true;
    }
    private void Relayout(object? sender, EventArgs e) { if (_bubble is not null && !Place(0)) Reset(); }
    private void Reset()
    {
        _hold.Stop(); _pulse.Stop();
        _bubble?.Dispose(); _bubble = null;
        _complete = false; _completedCount = 0;
    }
    public void Dispose()
    {
        _owner.Move -= Relayout;
        _owner.Resize -= Relayout;
        _owner.VisibleChanged -= Relayout;
        Reset(); _hold.Dispose(); _pulse.Dispose();
    }


    internal static bool CheckWindowForFixture()
    {
        using var bubble = new Bubble(ChromePalette.Default, 96, true, "Download saved");
        using var frame = new Bitmap(bubble.Width, bubble.Height);
        bubble.DrawToBitmap(frame,bubble.ClientRectangle);
        return bubble.CheckWindowForFixture() && bubble.AccessibleRole==AccessibleRole.Alert &&
            bubble.AccessibleName=="Download saved" &&
            (SystemInformation.HighContrast || frame.GetPixel(bubble.Width-10,4).ToArgb()!=frame.GetPixel(bubble.Width-10,bubble.Height-5).ToArgb());
    }

    private sealed class Bubble : Form
    {
        private readonly ChromePalette _palette;
        private readonly bool _complete;
        private readonly float _dpi;
        private readonly Font _labelFont = new("Segoe UI", 9, FontStyle.Bold);
        private readonly string _label;
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams {
            get { var p = base.CreateParams; p.ExStyle |= 0x080000A0; return p; } // NOACTIVATE, TOOLWINDOW, TRANSPARENT
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = -1; return; } // HTTRANSPARENT
            if (m.Msg == 0x0021) { m.Result = 3; return; } // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        internal bool CheckWindowForFixture()
        {
            Message hit = Message.Create(IntPtr.Zero,0x0084,IntPtr.Zero,IntPtr.Zero);
            WndProc(ref hit);
            Message activate = Message.Create(IntPtr.Zero,0x0021,IntPtr.Zero,IntPtr.Zero);
            WndProc(ref activate);
            return ShowWithoutActivation && (CreateParams.ExStyle & 0x080000A0)==0x080000A0 &&
                hit.Result==-1 && activate.Result==3;
        }
        internal Bubble(ChromePalette palette, int dpi, bool complete, string label)
        {
            _palette = PopupMaterial.GlassPalette(palette);
            _complete = complete; _label = label; _dpi = dpi / 96f;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            AccessibleName = complete ? label : "Download started";
            AccessibleRole = AccessibleRole.Alert;
            Size = new Size(P(complete ? 170 : 27), P(complete ? 35 : 27));
            DoubleBuffered = true;
            using var path = Shape(new RectangleF(0, 0, Width, Height), P(complete ? 12 : 13));
            Region = new Region(path);
        }
        private int P(int n) => Math.Max(1,(int)MathF.Round(n*_dpi));
        private static GraphicsPath Shape(RectangleF r, int radius)
        {
            int d = radius * 2;
            var shape = new GraphicsPath();
            shape.AddArc(r.Left,r.Top,d,d,180,90);
            shape.AddArc(r.Right-d,r.Top,d,d,270,90);
            shape.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            shape.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            shape.CloseFigure();
            return shape;
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
            bool hc=SystemInformation.HighContrast;
            Color ink=hc ? SystemColors.WindowText : _palette.Ink;
            Color top=hc ? SystemColors.Window : _palette.Light ? Color.FromArgb(246,249,252) : Color.FromArgb(53,62,75);
            Color bottom=hc ? SystemColors.Window : _palette.Light ? Color.FromArgb(221,229,238) : Color.FromArgb(31,39,53);
            using var fill = new LinearGradientBrush(ClientRectangle, top, bottom, LinearGradientMode.Vertical);
            g.FillRectangle(fill, ClientRectangle);
            using var path=Shape(new RectangleF(.5f,.5f,Width-1f,Height-1f),P(_complete?12:12));
            using var rim=new Pen(hc?ink:Color.FromArgb(_palette.Light?110:74,_palette.Light?Color.Black:Color.White));
            g.DrawPath(rim,path);
            var center=new PointF(_complete?P(17):Width/2f,Height/2f);
            using var mark=new Pen(hc ? ink : _palette.Light ? Color.FromArgb(15,91,182) : Color.FromArgb(140,199,255),1.7f*_dpi)
                { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round };
            if(_complete)
            {
                g.DrawLines(mark,(PointF[])[new(center.X-P(5),center.Y),new(center.X-P(2),center.Y+P(3)),new(center.X+P(5),center.Y-P(4))]);
                TextRenderer.DrawText(g,_label,_labelFont,new Rectangle(P(32),0,Width-P(39),Height),ink,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            }
            else
            {
                g.DrawLine(mark,center.X,center.Y-P(6),center.X,center.Y+P(3));
                g.DrawLines(mark,(PointF[])[new(center.X-P(4),center.Y),new(center.X,center.Y+P(4)),new(center.X+P(4),center.Y)]);
                g.DrawLine(mark,center.X-P(5),center.Y+P(7),center.X+P(5),center.Y+P(7));
            }
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_complete) AccessibilityNotifyClients(AccessibleEvents.SystemAlert, -1);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) _labelFont.Dispose();
            base.Dispose(disposing);
        }
    }
}

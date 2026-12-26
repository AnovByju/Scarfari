using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// A transient, nonactivating visual only. The original ToolStrip menu retains
// its native keyboard navigation, submenu geometry and item hit targets.
internal sealed class PageMenuReveal : Form
{
    private readonly Form _owner;
    private readonly Rectangle _final;
    private readonly Point _pivot;
    private readonly int _radius;
    private readonly Bitmap _full;
    private readonly Bitmap? _weak;
    private readonly double _opacity;
    private readonly Action? _finish;
    private readonly bool _opening;
    private static readonly Dictionary<Form,PageMenuReveal> Active=[];
    private bool _released;
    internal bool CompactForFixture=>Visible && Width==DownloadsRevealMotion.Bounds(_final,_pivot,0).Width;
    private readonly AnimationPulse _pulse=new();
    private long _start;
    private float _frost;
    private bool _ending;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {
        get{var cp=base.CreateParams;cp.ExStyle|=0x080000A0;return cp;}
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x84){m.Result=-1;return;}
        if(m.Msg==0x21){m.Result=3;return;}
        base.WndProc(ref m);
    }
    internal PageMenuReveal(Form owner,Rectangle final,Point pivot,int radius,Bitmap full,Bitmap? weak,byte opacity,Action? finish,bool opening=true)
    {
        _owner=owner;_final=final;_pivot=pivot;_radius=radius;
        _full=full;_weak=weak;_opacity=opacity/255d;_finish=finish;_opening=opening;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;DoubleBuffered=true;
        _pulse.Tick+=(_,_)=>Frame();
    }
    internal void Begin()
    {
        if(_owner.IsDisposed || !_owner.Visible){Complete();return;}
        if(Active.TryGetValue(_owner,out var prior) && prior!=this)prior.Complete();
        Active[_owner]=this;
        Apply(_opening?0:1,_opening?0:1);
        Show(_owner);
        _start=GlassMotion.Now;
        _owner.Move+=OwnerChanged;_owner.Resize+=OwnerChanged;_owner.VisibleChanged+=OwnerChanged;
        _pulse.Start();
    }
    private void OwnerChanged(object? sender,EventArgs e)=>Complete();
    private void Frame()
    {
        if(_ending || IsDisposed)return;
        double seconds=GlassMotion.Elapsed(_start)/1000;
        if(!GlassMotion.Enabled || seconds>=DownloadsRevealMotion.Duration){Complete();return;}
        Apply(DownloadsRevealMotion.Sample(_opening?0:1,0,_opening,seconds).Phase,
            DownloadsRevealMotion.FrostTime(_opening?0:1,_opening,seconds));
    }
    private void Apply(double phase,double frost)
    {
        _frost=DownloadsRevealMotion.Frost(frost);
        Bounds=DownloadsRevealMotion.Bounds(_final,_pivot,phase);
        var old=Region;
        int radius=Math.Max(1,(int)Math.Round(_radius*DownloadsRevealMotion.Scale(phase)));
        using var path=SafariSearchPopup.Round(ClientRectangle,radius);
        Region=new Region(path);old?.Dispose();
        Opacity=_opacity*DownloadsRevealMotion.SubtleFade(phase);
        Invalidate();
    }
    private void Complete(){if(_ending)return;_ending=true;if(_finish is not null)_finish();else Dispose();}
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        if(_weak is null || _frost>=1){g.DrawImage(_full,ClientRectangle);return;}
        g.DrawImage(_weak,ClientRectangle);
        using var attrs=new ImageAttributes();
        attrs.SetColorMatrix(new ColorMatrix{Matrix33=_frost});
        attrs.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(_full,ClientRectangle,0,0,_full.Width,_full.Height,GraphicsUnit.Pixel,attrs);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing && !_released){
            _released=true;_ending=true;
            if(Active.TryGetValue(_owner,out var active) && active==this)Active.Remove(_owner);
            _owner.Move-=OwnerChanged;_owner.Resize-=OwnerChanged;_owner.VisibleChanged-=OwnerChanged;
            _pulse.Dispose();_full.Dispose();_weak?.Dispose();
        }
        base.Dispose(disposing);
    }
}

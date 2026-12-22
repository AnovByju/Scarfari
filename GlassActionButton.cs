using System.Drawing.Drawing2D;

// Native Button behavior is preserved for keyboard, click and accessibility;
// only its glass appearance and pointer feedback are custom drawn.
internal sealed class GlassActionButton : Button
{
    private readonly Func<ChromePalette> _palette;
    private readonly Action<Graphics,Point> _underlay;
    private readonly AnimationPulse _motion=new();
    private double _from,_at,_target,_velocity;
    private long _since;
    private bool _over,_pressed;
    internal GlassActionButton(Func<ChromePalette> palette,Action<Graphics,Point> underlay)
    {
        _palette=palette;_underlay=underlay;
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        MouseEnter+=(_,_)=>{_over=true;ReTarget();};
        MouseLeave+=(_,_)=>{_over=false;_pressed=false;ReTarget();};
        MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left){_pressed=true;ReTarget();}};
        MouseUp+=(_,_)=>{_pressed=false;ReTarget();};
        MouseCaptureChanged+=(_,_)=>{if(!Capture){_pressed=false;ReTarget();}};
        _motion.Tick+=(_,_)=>{
            double elapsed=GlassMotion.Elapsed(_since);
            var (pos,vel)=GlassMotion.DampedSpring(_from,_target,_velocity,elapsed,GlassMotion.HoverMs);
            _at=pos;
            if(elapsed>=GlassMotion.HoverMs){_velocity=0;_at=_target;_motion.Stop();}
            Invalidate();
        };
        GotFocus+=(_,_)=>Invalidate();LostFocus+=(_,_)=>Invalidate();
    }
    private void ReTarget(){
        double target=_pressed?2:_over?1:0;
        if(target==_target)return;
        if(_motion.Enabled){
            var (pos,vel)=GlassMotion.DampedSpring(_from,_target,_velocity,GlassMotion.Elapsed(_since),GlassMotion.HoverMs);
            _from=pos;_velocity=vel;
        } else {
            _from=_at;_velocity=0;
        }
        _target=target;_since=GlassMotion.Now;
        if(GlassMotion.Enabled)_motion.Start();else{_motion.Stop();_velocity=0;_at=target;Invalidate();}
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        _underlay(e.Graphics,Location);
        if(Width<4 || Height<4)return;
        var colors=_palette();
        int pad=Width>=6 && Height>=6 && _at>1?2:1;
        var box=Rectangle.Inflate(ClientRectangle,-pad,-pad);
        using var shell=SafariSearchPopup.Round(box,box.Height/2);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var fill=LiquidMaterial.CompactTint(box,colors,false);
        e.Graphics.FillPath(fill,shell);
        if(Enabled && _at>0 && !SystemInformation.HighContrast){
            using var hover=new SolidBrush(LiquidMaterial.Hover(colors.Light,(float)Math.Min(1,_at)));
            e.Graphics.FillPath(hover,shell);
        }
        LiquidMaterial.Rim(e.Graphics,shell,box,colors,Focused,
            _motion.Enabled ? GlassMotion.EaseInOut(GlassMotion.Progress(_since,GlassMotion.HoverMs)) : 1);
        TextRenderer.DrawText(e.Graphics,Text,Font,box,Enabled?colors.Ink:colors.Muted,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
    }
    protected override void Dispose(bool disposing){if(disposing)_motion.Dispose();base.Dispose(disposing);}
}

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private readonly record struct HistoryImageKey(Tab Tab,nint Page,int Generation,nint Entry,string Url);
    private readonly List<(HistoryImageKey Key,Bitmap Image)> _historyImages=[];
    private HistorySwipeVisual? _historySwipe;
    private long _historySwipeRevision;

    [DllImport("WebKit2.dll")] private static extern nint WKPageGetBackForwardList(nint page);
    [DllImport("WebKit2.dll")] private static extern nint WKBackForwardListGetCurrentItem(nint list);
    [DllImport("WebKit2.dll")] private static extern nint WKBackForwardListGetBackItem(nint list);
    [DllImport("WebKit2.dll")] private static extern nint WKBackForwardListGetForwardItem(nint list);
    [DllImport("WebKit2.dll")] private static extern nint WKBackForwardListItemCopyURL(nint item);

    private static HistoryImageKey? HistoryKey(Tab tab,HistorySwipeDirection direction)
    {
        if(tab.Page==0)return null;
        try{
            nint list=WKPageGetBackForwardList(tab.Page);
            if(list==0)return null;
            nint entry=direction==HistorySwipeDirection.Back?WKBackForwardListGetBackItem(list):
                direction==HistorySwipeDirection.Forward?WKBackForwardListGetForwardItem(list):WKBackForwardListGetCurrentItem(list);
            if(entry==0)return null;
            nint url=WKBackForwardListItemCopyURL(entry);
            try{
                string value=url==0?"":Kit.ConsumeString(Kit.WKURLCopyString(url));
                return Uri.TryCreate(value,UriKind.Absolute,out var parsed) && parsed.Scheme is "http" or "https"
                    ?new(tab,tab.Page,tab.ViewGeneration,entry,value):null;
            }finally{Kit.Release(url);}
        }catch(EntryPointNotFoundException){return null;}
    }
    private void RememberHistoryImage(PreviewIdentity source,Bitmap frame)
    {
        // Local transient cache: never load another page or capture private tabs.
        if(source.Tab!=_active || HasPrivateTab(source.Tab) ||
            HistoryKey(source.Tab,HistorySwipeDirection.None) is not {} key || key.Url!=source.Url)return;
        double scale=Math.Min(1,960d/Math.Max(frame.Width,frame.Height));
        var image=new Bitmap(Math.Max(1,(int)(frame.Width*scale)),Math.Max(1,(int)(frame.Height*scale)),PixelFormat.Format24bppRgb);
        using(var painter=Graphics.FromImage(image))painter.DrawImage(frame,0,0,image.Width,image.Height);
        for(int i=_historyImages.Count-1;i>=0;i--){
            if(_historyImages[i].Key==key || _historyImages[i].Key.Tab!=source.Tab){
                _historyImages[i].Image.Dispose();_historyImages.RemoveAt(i);
            }
        }
        _historyImages.Add((key,image));
        while(_historyImages.Count>3){_historyImages[0].Image.Dispose();_historyImages.RemoveAt(0);}
    }
    private void ClearHistoryImages()
    {
        foreach(var entry in _historyImages)entry.Image.Dispose();
        _historyImages.Clear();
    }
    private Bitmap? HistoryDestination(Tab tab,HistorySwipeDirection direction)
    {
        if(HasPrivateTab(tab) || HistoryKey(tab,direction) is not {} key)return null;
        foreach(var entry in _historyImages)
            if(entry.Key==key)return (Bitmap)entry.Image.Clone();
        return null;
    }
    private Bitmap? HistoryOutgoing(Tab tab)
    {
        if(HasPrivateTab(tab))return null;
        if(tab.ShowsSharedStart){
            if(_overviewHomePreview is {} start)return (Bitmap)start.Clone();
            if(_home.Visible && _home.Width>32 && _home.Height>32 && (long)_home.Width*_home.Height<=4_500_000){
                var frame=new Bitmap(_home.Width,_home.Height);_home.DrawToBitmap(frame,_home.ClientRectangle);return frame;
            }
            return null;
        }
        return CopySharpOverviewWebsite(tab)??CopyCachedOverviewWebsite(tab);
    }
    private void TrackHistorySwipe(long revision,Tab tab,HistorySwipeDirection direction,float phase,Func<bool> current)
    {
        if(_historySwipe is not { IsDisposed:false } existing || _historySwipeRevision!=revision ||
            existing.Direction!=direction){
            ClearHistorySwipe();
            var visual=new HistorySwipeVisual(_area,HistoryOutgoing(tab),HistoryDestination(tab,direction),direction,_toolbar.Palette.Frame,current);
            _historySwipe=visual;_historySwipeRevision=revision;
            _area.Controls.Add(visual);visual.BringToFront();visual.Visible=true;
        }
        _historySwipe!.Track(phase);
    }
    private void SettleHistorySwipe(long revision,bool commit,HistorySwipeDirection direction,Func<bool> current,Action navigate)
    {
        if(_historySwipe is not {} visual || _historySwipeRevision!=revision || visual.Direction!=direction && commit){
            ClearHistorySwipe();if(commit && current())navigate();return;
        }
        visual.Settle(commit,()=>{
            bool valid=commit && current();
            if(ReferenceEquals(_historySwipe,visual))ClearHistorySwipe();
            if(valid)navigate();
        });
    }
    private void CancelHistorySwipe(long revision,bool animate=false)
    {
        if(_historySwipeRevision!=revision || _historySwipe is not {} visual)return;
        if(animate)visual.Settle(false,()=>{if(ReferenceEquals(_historySwipe,visual))ClearHistorySwipe();});
        else ClearHistorySwipe();
    }
    private void ClearHistorySwipe()
    {
        var old=_historySwipe;_historySwipe=null;_historySwipeRevision=0;
        old?.Dispose();
    }
}

internal sealed class HistorySwipeVisual : Control
{
    private readonly Control _viewport;
    private readonly Bitmap? _page,_destination;
    private readonly Color _matte;
    private readonly Func<bool> _current;
    private readonly AnimationPulse _pulse=new();
    private float _phase,_from,_to;
    private long _began;
    private double _duration;
    private Action? _complete;
    internal HistorySwipeDirection Direction{get;}
    private int Sign=>Direction==HistorySwipeDirection.Back?1:-1;
    internal float Phase=>_phase;
    private bool Full=>_page is not null;
    internal HistorySwipeVisual(Control viewport,Bitmap? page,Bitmap? destination,HistorySwipeDirection direction,Color matte,Func<bool> current)
    {
        _viewport=viewport;_page=page;_destination=destination;Direction=direction;_matte=matte;_current=current;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
        TabStop=false;Visible=false;
        _viewport.Resize+=ViewportResized;_pulse.Tick+=(_,_)=>Advance();
        PositionFrame();
    }
    private void ViewportResized(object? sender,EventArgs e)=>PositionFrame();
    private void PositionFrame()
    {
        if(Full){Bounds=_viewport.ClientRectangle;return;}
        int side=Math.Max(42,LogicalToDeviceUnits(58));
        int x=(int)(Math.Min(_viewport.Width*.20f,LogicalToDeviceUnits(120))*_phase);
        Bounds=new Rectangle(Sign>0?Math.Max(0,x):Math.Max(0,_viewport.Width-side-x),
            Math.Max(0,(_viewport.Height-side)/2),side,side);
        using var shape=new GraphicsPath();shape.AddEllipse(ClientRectangle);Region?.Dispose();Region=new Region(shape);
    }
    internal void Track(float phase){
        _pulse.Stop();_complete=null;_phase=Math.Clamp(phase,0,1);PositionFrame();Invalidate();
    }
    internal void Settle(bool commit,Action complete)
    {
        float to=commit?1:0;
        if(_pulse.Enabled && _to==to)return;
        _from=_phase;_to=to;_complete=complete;_began=GlassMotion.Now;
        _duration=Math.Clamp(Math.Abs(_to-_from)*230,85,210);
        _pulse.Start();
    }
    private void Advance()
    {
        if(!_current()){var done=_complete;_complete=null;_pulse.Stop();done?.Invoke();return;}
        double elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(_began,GlassMotion.Now).TotalMilliseconds;
        float t=(float)Math.Clamp(elapsed/_duration,0,1);
        _phase=_from+(_to-_from)*GlassMotion.EaseInOut(t);PositionFrame();Invalidate();
        if(t>=1){_pulse.Stop();var done=_complete;_complete=null;done?.Invoke();}
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(_matte);g.InterpolationMode=InterpolationMode.Bilinear;
        if(Full){
            int travel=(int)Math.Round(Width*_phase*(_destination is null?.35f:1f));
            int offset=travel*Sign;
            if(_destination is not null){
                int behind=(int)Math.Round((Width-travel)*.22)*-Sign;
                g.DrawImage(_destination,new Rectangle(behind,0,Width,Height));
            }
            g.DrawImage(_page!,new Rectangle(offset,0,Width,Height));
            int edge=Sign>0?offset:Width+offset;
            if(travel>0){using var shadow=new SolidBrush(Color.FromArgb(48,0,0,0));g.FillRectangle(shadow,Sign>0?Math.Max(0,edge-4):edge,0,4,Height);}
            if(_destination is null && travel>LogicalToDeviceUnits(25))DrawArrow(g,new PointF(Sign>0?travel/2f:Width-travel/2f,Height/2f));
        }else DrawArrow(g,new PointF(Width/2f,Height/2f));
    }
    private void DrawArrow(Graphics g,PointF center)
    {
        g.SmoothingMode=SmoothingMode.AntiAlias;
        bool light=_matte.GetBrightness()>.55f;
        using var pen=new Pen(light?Color.FromArgb(195,30,30,30):Color.FromArgb(220,245,245,245),Math.Max(2,LogicalToDeviceUnits(2))){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        float d=LogicalToDeviceUnits(8),x=center.X,y=center.Y;
        g.DrawLines(pen,new PointF[]{new(x+Sign*d*.6f,y-d),new(x-Sign*d*.6f,y),new(x+Sign*d*.6f,y+d)});
    }
    protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=-1;return;}base.WndProc(ref m);}
    protected override void Dispose(bool disposing){if(disposing){_viewport.Resize-=ViewportResized;_pulse.Dispose();_page?.Dispose();_destination?.Dispose();Region?.Dispose();}base.Dispose(disposing);}

    internal static bool CheckFixture()
    {
        // Controlled pixel fixture proves the moving reveal in both directions,
        // without touching any actual screen or input device.
        using var parent=new Panel{Size=new Size(400,200)};
        Bitmap Solid(Color c){var image=new Bitmap(400,200);using var g=Graphics.FromImage(image);g.Clear(c);return image;}
        foreach(var direction in new[]{HistorySwipeDirection.Back,HistorySwipeDirection.Forward}){
            using var visual=new HistorySwipeVisual(parent,Solid(Color.Red),Solid(Color.Blue),direction,Color.Black,()=>true);
            parent.Controls.Add(visual);visual.Visible=true;visual.Track(.5f);
            using var frame=new Bitmap(400,200);visual.DrawToBitmap(frame,visual.ClientRectangle);
            Color first=frame.GetPixel(75,100),last=frame.GetPixel(325,100);
            if(direction==HistorySwipeDirection.Back?(first.B<200||last.R<200):(first.R<200||last.B<200))return false;
            visual.Track(0);if(visual.Phase!=0 || visual.Size!=parent.ClientSize)return false;
        }
        return true;
    }
}

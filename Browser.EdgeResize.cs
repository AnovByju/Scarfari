using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private ResizeInputFrame? _edgeInput;
    private sealed record EdgeDrag(int Hit,Point Pointer,Rectangle Bounds);
    private EdgeDrag? _edgeDrag;

    private int ResizeBand => LogicalToDeviceUnits(9);
    private int ResizeCorner => LogicalToDeviceUnits(26);
    private bool CanUseEdgeInput => !_closing && !Disposing && !IsDisposed && Visible && !_fullscreen &&
        WindowState==FormWindowState.Normal && !SystemInformation.HighContrast;

    private void SyncEdgeInput()
    {
        if (!IsHandleCreated) return;
        if (!CanUseEdgeInput) { _edgeInput?.Hide(); return; }
        _edgeInput ??= ResizeInputFrame.Create(this);
        _edgeInput?.Place(ClientSize,ResizeBand,ResizeCorner);
    }

    private void BeginEdgeDrag(int hit,Point pointer)
    {
        if (!CanUseEdgeInput || hit is <10 or >17 || _restoreDrag is not null) return;
        if (!WindowChrome.IsForeground(Handle)) Activate();
        if (!CanUseEdgeInput) return;
        _edgeDrag=new EdgeDrag(hit,pointer,Bounds);
        Capture=true;
        if (!Capture) { _edgeDrag=null; return; }
        _inNativeSizeMove=true;
        _startCommittedSize=ClientSize;
        _captionMoved=_captionCancelled=false;
        _captionStartBounds=Bounds;
    }

    private bool HandleEdgeDragMessage(ref Message message)
    {
        if (_edgeDrag is not { } drag) return false;
        if (message.Msg is WindowChrome.CancelModeMessage or WindowChrome.CaptureChangedMessage) {
            FinishEdgeDrag(revert:false);
            return false;
        }
        if (message.Msg is not (WindowChrome.ClientMouseMoveMessage or WindowChrome.ClientMouseUpMessage)) return false;
        var point=PointToScreen(WindowChrome.ScreenPoint(message.LParam));
        if (message.Msg==WindowChrome.ClientMouseUpMessage) {
            FinishEdgeDrag(revert:false);
        } else if ((message.WParam.ToInt64()&1)==0) {
            FinishEdgeDrag(revert:false);
        } else {
            var target=ResizeInputFrame.DragBounds(drag.Bounds,drag.Hit,
                new Size(point.X-drag.Pointer.X,point.Y-drag.Pointer.Y),MinimumSize,MaximumSize);
            if (target!=Bounds) Bounds=target;
        }
        message.Result=0;
        return true;
    }

    private bool FinishEdgeDrag(bool revert)
    {
        if (_edgeDrag is not { } drag) return false;
        _edgeDrag=null;
        if (revert && CanUseEdgeInput) Bounds=drag.Bounds;
        _inNativeSizeMove=false;
        if (Capture) Capture=false;
        if (!IsDisposed && !Disposing && !_closing) {
            if (HasNativeStart && WindowState==FormWindowState.Normal) PresentStartResize();
            SynchronizeActiveViewport(repaint:false);
            QueueViewportRepaint();
        }
        return true;
    }

    private bool CheckEdgeInput()
    {
        if (SystemInformation.HighContrast) return true;
        SyncEdgeInput();
        if (_edgeInput is not { } frame) return false;
        var before=Bounds;
        var size=ClientSize;
        int r=ResizeCorner/2,e=Math.Max(1,ResizeBand/2);
        (Point at,int hit,Size delta)[] edges=[
            (new(e,size.Height/2),10,new(-34,0)),(new(size.Width-1-e,size.Height/2),11,new(33,0)),
            (new(size.Width/2,e),12,new(0,-29)),(new(size.Width/2,size.Height-1-e),15,new(0,31)),
            (new(r,r),13,new(-21,-19)),(new(size.Width-1-r,r),14,new(23,-17)),
            (new(r,size.Height-1-r),16,new(-28,19)),(new(size.Width-1-r,size.Height-1-r),17,new(26,25))
        ];
        try {
            if (!frame.CheckMask(size,edges.Select(x=>x.at))) return false;
            foreach (var (press,hit,delta) in edges) {
                if (frame.Hit(press)!=hit) return false;
                var screen=PointToScreen(press);
                WindowChrome.SendPointerMessage(frame.Handle,0x0201,1,press);
                var moved=screen+delta;
                WindowChrome.SendPointerMessage(Handle,WindowChrome.ClientMouseMoveMessage,1,PointToClient(moved));
                WindowChrome.SendPointerMessage(Handle,WindowChrome.ClientMouseUpMessage,0,PointToClient(moved));
                var expected=ResizeInputFrame.DragBounds(before,hit,delta,MinimumSize,MaximumSize);
                if (Bounds!=expected || _edgeDrag is not null) return false;
                Bounds=before;
            }
            var left=edges[0].at;
            var start=PointToScreen(left);
            WindowChrome.SendPointerMessage(frame.Handle,0x0201,1,left);
            WindowChrome.SendPointerMessage(Handle,WindowChrome.ClientMouseMoveMessage,1,PointToClient(start+new Size(before.Width+100,0)));
            if (Width!=MinimumSize.Width || Right!=before.Right || !FinishEdgeDrag(revert:true) || Bounds!=before) return false;
            return true;
        } finally {
            if (_edgeDrag is not null) FinishEdgeDrag(revert:false);
            Bounds=before;
        }
    }

    // A faintly composited child receives mouse input only in the resize band.
    // Unlike the parent's hit test, it remains above WebKit and WebView2 HWNDs.
    private sealed class ResizeInputFrame : NativeWindow,IDisposable
    {
        private readonly Browser _owner;
        private Size _size;
        private int _band,_corner;
        private bool _visible;
        private ResizeInputFrame(Browser owner)=>_owner=owner;
        internal static ResizeInputFrame? Create(Browser owner)
        {
            var frame=new ResizeInputFrame(owner);
            try {
                frame.CreateHandle(new CreateParams {
                    Parent=owner.Handle, Style=0x44000000, ExStyle=0x08080000,
                    Caption="Scarfari window resize border"
                });
                if(SetLayeredWindowAttributes(frame.Handle,0,1,2)) return frame;
            } catch(System.ComponentModel.Win32Exception) { }
            frame.Dispose();
            return null;
        }

        internal void Place(Size size,int band,int corner)
        {
            if (Handle==0 || size.Width<=2*band || size.Height<=2*band) { Hide(); return; }
            if (_size!=size || _band!=band || _corner!=corner) {
                var region=CreateRectRgn(0,0,size.Width,size.Height);
                var inner=CreateRectRgn(band,band,size.Width-band,size.Height-band);
                try {
                    // Internal square samples belong to the diagonal grips even
                    // where the rounded outline cuts away the outermost pixel.
                    if (region==0 || inner==0 || CombineRgn(region,region,inner,4)==0) { Hide(); return; }
                    foreach (var point in new [] {
                        new Point(0,0),new Point(size.Width-corner,0),
                        new Point(0,size.Height-corner),new Point(size.Width-corner,size.Height-corner)
                    }) {
                        var grip=CreateRectRgn(point.X,point.Y,point.X+corner,point.Y+corner);
                        if (grip==0) { Hide(); return; }
                        try { if (CombineRgn(region,region,grip,2)==0) { Hide(); return; } }
                        finally { DeleteObject(grip); }
                    }
                    if(SetWindowRgn(Handle,region,false)==0) { Hide(); return; }
                    region=0; // Windows owns the accepted region.
                } finally {
                    if (region!=0) DeleteObject(region);
                    if (inner!=0) DeleteObject(inner);
                }
                _size=size; _band=band; _corner=corner;
            }
            SetWindowPos(Handle,0,0,0,size.Width,size.Height,0x0010|0x0040);
            _visible=true;
        }

        internal void Hide()
        {
            if (Handle!=0 && _visible) {
                SetWindowPos(Handle,0,0,0,0,0,0x0001|0x0002|0x0004|0x0010|0x0080);
                _visible=false;
            }
        }
        public void Dispose() { if (Handle!=0) DestroyHandle(); }

        internal int Hit(Point p)
        {
            if (p.X<0 || p.Y<0 || p.X>=_size.Width || p.Y>=_size.Height) return 0;
            if(p.Y<_corner) {
                if(p.X<_corner) return 13;
                if(p.X>=_size.Width-_corner) return 14;
            }
            if(p.Y>=_size.Height-_corner) {
                if(p.X<_corner) return 16;
                if(p.X>=_size.Width-_corner) return 17;
            }
            return WindowChrome.ResizeHit(p,_size,_band,_corner);
        }

        internal bool CheckMask(Size size,IEnumerable<Point> targets)
        {
            if (!_visible || Handle==0 || GetTopWindow(_owner.Handle)!=Handle) return false;
            var mask=CreateRectRgn(0,0,0,0);
            if (mask==0) return false;
            try {
                return GetWindowRgn(Handle,mask)>1 && !PtInRegion(mask,size.Width/2,size.Height/2) &&
                    targets.All(p=>PtInRegion(mask,p.X,p.Y));
            } finally { DeleteObject(mask); }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x0021) { m.Result=3; return; } // MA_NOACTIVATE; we activate only on left press.
            if (m.Msg==0x0020) {
                var hit=Hit(_owner.PointToClient(Cursor.Position));
                Cursor.Current=hit switch {
                    10 or 11=>Cursors.SizeWE,12 or 15=>Cursors.SizeNS,
                    13 or 17=>Cursors.SizeNWSE,14 or 16=>Cursors.SizeNESW,_=>Cursors.Default
                };
                m.Result=1;
                return;
            }
            if (m.Msg==0x0201 || m.Msg==0x0203) {
                var point=WindowChrome.ScreenPoint(m.LParam);
                _owner.BeginEdgeDrag(Hit(point),_owner.PointToScreen(point));
                m.Result=0;
                return;
            }
            base.WndProc(ref m);
        }

        internal static Rectangle DragBounds(Rectangle start,int hit,Size delta,Size min,Size max)
        {
            bool left=hit is 10 or 13 or 16,right=hit is 11 or 14 or 17;
            bool top=hit is 12 or 13 or 14,bottom=hit is 15 or 16 or 17;
            int Limit(int value,int low,int high)=>Math.Clamp(value,Math.Max(1,low),high>0?Math.Max(low,high):int.MaxValue);
            int width=Limit(start.Width+(left?-delta.Width:right?delta.Width:0),min.Width,max.Width);
            int height=Limit(start.Height+(top?-delta.Height:bottom?delta.Height:0),min.Height,max.Height);
            return new Rectangle(left?start.Right-width:start.Left,top?start.Bottom-height:start.Top,width,height);
        }

        [DllImport("user32.dll",SetLastError=true)] private static extern bool SetLayeredWindowAttributes(nint hwnd,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd,nint region,bool redraw);
        [DllImport("user32.dll")] private static extern int GetWindowRgn(nint hwnd,nint region);
        [DllImport("user32.dll")] private static extern nint GetTopWindow(nint hwnd);
        [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left,int top,int right,int bottom);
        [DllImport("gdi32.dll")] private static extern int CombineRgn(nint dst,nint first,nint second,int mode);
        [DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region,int x,int y);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    }
}

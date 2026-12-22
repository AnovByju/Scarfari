internal sealed partial class Browser
{
    private sealed class RestoreDrag(Point pressed,double horizontal,double vertical,bool immersive,bool wasMaximized,Rectangle normal)
    {
        internal readonly Point Pressed=pressed;
        internal readonly double Horizontal=horizontal,Vertical=vertical;
        internal readonly bool Immersive=immersive,WasMaximized=wasMaximized;
        internal readonly Rectangle Normal=normal;
        internal bool Moving;
    }

    private RestoreDrag? _restoreDrag;
    private bool _applyingDragRestore;

    private bool IsToolbarCaption(Point screen)
    {
        if (_toolbar is not { Visible:true }) return false;
        if (_sidebar is { Visible:true } && _sidebar.Header is { Visible:true } header &&
            header.ClientRectangle.Contains(header.PointToClient(screen))) {
            var local=header.PointToClient(screen);
            return !header.Controls.Cast<Control>().Any(c=>c.Visible && c.Bounds.Contains(local));
        }
        return _toolbar.IsWindowCaption(_toolbar.PointToClient(screen));
    }

    private bool HandleMaximizedToolbarDrag(ref Message m)
    {
        if (m.Msg==WindowChrome.CaptionPressMessage && m.WParam==2 &&
            (!_fullscreen || _fullscreenChromeVisible) && WindowState==FormWindowState.Maximized &&
            IsToolbarCaption(WindowChrome.ScreenPoint(m.LParam))) {
            var point=WindowChrome.ScreenPoint(m.LParam);
            var local=PointToClient(point);
            _restoreDrag=new RestoreDrag(point,
                local.X/(double)Math.Max(1,ClientSize.Width),
                local.Y/(double)Math.Max(1,_toolbar.Height),_fullscreen,!_fullscreen||_wasMaximized,RestoreBounds);
            Capture=true;
            if (!Capture) { _restoreDrag=null; return false; }
            m.Result=0;
            return true;
        }
        if (_restoreDrag is not { } drag) return false;
        if (m.Msg is WindowChrome.CancelModeMessage or WindowChrome.CaptureChangedMessage) {
            if (!_applyingDragRestore) EndToolbarRestoreDrag();
            return false;
        }
        if (m.Msg is not (WindowChrome.ClientMouseMoveMessage or WindowChrome.ClientMouseUpMessage)) return false;
        var screen=PointToScreen(WindowChrome.ScreenPoint(m.LParam));
        bool released=m.Msg==WindowChrome.ClientMouseUpMessage;
        if (!released && (m.WParam.ToInt64() & 1)==0) {
            EndToolbarRestoreDrag(); // Never follow the cursor after a missed mouse-up.
        } else {
            if (!drag.Moving) {
                var threshold=SystemInformation.DragSize;
                if (Math.Abs(screen.X-drag.Pressed.X)<Math.Max(2,threshold.Width/2) &&
                    Math.Abs(screen.Y-drag.Pressed.Y)<Math.Max(2,threshold.Height/2)) {
                    if (released) EndToolbarRestoreDrag();
                    m.Result=0;
                    return true;
                }
                _applyingDragRestore=true;
                try {
                    // Restore the OS-managed normal size before applying the cursor anchor.
                    if (drag.Immersive) SetFullscreen(false,restoreMaximized:false);
                    else WindowState=FormWindowState.Normal;
                    if (WindowState!=FormWindowState.Normal) { EndToolbarRestoreDrag(); m.Result=0; return true; }
                    _edgeSnappedBounds=null;
                    drag.Moving=true;
                    if (!Capture) Capture=true;
                    if (!Capture) { EndToolbarRestoreDrag(); m.Result=0; return true; }
                } finally { _applyingDragRestore=false; }
            }
            Location=WindowChrome.RestoredToolbarLocation(screen,Size,_toolbar.Height,drag.Horizontal,drag.Vertical);
            if (released) {
                EndToolbarRestoreDrag();
                var display=Screen.FromPoint(screen);
                SnapCaptionDrop(screen,display.Bounds,display.WorkingArea);
            }
        }
        m.Result=0;
        return true;
    }

    private void EndToolbarRestoreDrag()
    {
        _restoreDrag=null;
        if (Capture) Capture=false;
    }

    private bool CancelToolbarRestoreDrag()
    {
        if (_restoreDrag is not { } drag) return false;
        EndToolbarRestoreDrag();
        if (drag.Moving) {
            if (!drag.Normal.IsEmpty) Bounds=drag.Normal;
            if (drag.WasMaximized) MaximizeCaption();
            if (drag.Immersive) SetFullscreen(true);
        }
        return true;
    }

    private bool CheckToolbarDragRestore(Rectangle normal,Rectangle work)
    {
        if (!IsHandleCreated || WindowState!=FormWindowState.Maximized) return false;
        var row=Math.Max(LogicalToDeviceUnits(10),_toolbar.Height/2);
        var start=Enumerable.Range(0,_toolbar.Width).Select(x=>_toolbar.PointToScreen(new Point(x,row)))
            .FirstOrDefault(p=>p.X>work.Left+work.Width/4 && IsToolbarCaption(p) && WindowChrome.TestHit(Handle,p)==2);
        if (start==Point.Empty) return false;
        var hit=_toolbar.Back;
        if (hit.Visible && IsToolbarCaption(hit.PointToScreen(new Point(hit.Width/2,hit.Height/2)))) return false;
        double horizontal=PointToClient(start).X/(double)ClientSize.Width;
        double vertical=PointToClient(start).Y/(double)_toolbar.Height;
        void Press()=>WindowChrome.SendPointerMessage(Handle,WindowChrome.CaptionPressMessage,2,start);
        void Move(Point p)=>WindowChrome.SendPointerMessage(Handle,WindowChrome.ClientMouseMoveMessage,1,PointToClient(p));
        void Release(Point p)=>WindowChrome.SendPointerMessage(Handle,WindowChrome.ClientMouseUpMessage,0,PointToClient(p));
        try {
            Press();
            Move(start);
            Release(start);
            if(WindowState!=FormWindowState.Maximized || _restoreDrag is not null) return false;
            Press();
            var halfway=new Point(start.X-38,Math.Min(work.Bottom-50,start.Y+135));
            Move(halfway);
            if(WindowState!=FormWindowState.Normal || Size!=normal.Size ||
                Location!=WindowChrome.RestoredToolbarLocation(halfway,Size,_toolbar.Height,horizontal,vertical)) return false;
            var released=new Point(halfway.X+52,halfway.Y+35);
            Move(released);
            Release(released);
            if(_restoreDrag is not null || WindowState!=FormWindowState.Normal ||
                Bounds!=new Rectangle(WindowChrome.RestoredToolbarLocation(released,normal.Size,_toolbar.Height,horizontal,vertical),normal.Size))
                return false;
            // A second real drag up uses the same snap decision and the retained normal dimensions.
            SnapCaptionDrop(new Point(work.Left+work.Width/2,work.Top+1),Screen.FromRectangle(work).Bounds,work);
            if(WindowState!=FormWindowState.Maximized) return false;
            Press();
            Move(halfway);
            if(!CancelToolbarRestoreDrag() || WindowState!=FormWindowState.Maximized || _restoreDrag is not null) return false;
            Press();
            Move(halfway);
            Move(new Point(work.Left+work.Width/2,work.Top+1));
            Release(new Point(work.Left+work.Width/2,work.Top+1));
            return WindowState==FormWindowState.Maximized && RectangleToScreen(ClientRectangle)==work && _restoreDrag is null;
        } finally { if (_restoreDrag is not null) EndToolbarRestoreDrag(); }
    }

    private void CheckStoppedWindowChrome()
    {
        var original=Bounds;
        var display=Screen.FromHandle(Handle);
        var work=display.WorkingArea;
        var monitor=display.Bounds;
        static void Verify(bool condition,string stage)
        {
            if (!condition) throw new InvalidOperationException("Stopped renderer window fixture: "+stage);
        }
        bool RecoverySpansViewport() => _rendererRecoveryPanel is { Visible:true } panel &&
            panel.Bounds==_area.ClientRectangle && _rendererReloadButton is { Visible:true,Enabled:true };
        void Enter(bool maximized)
        {
            if (maximized) MaximizeCaption();
            SetFullscreen(true);
            Verify(_fullscreen && !_toolbar.Visible && RectangleToScreen(ClientRectangle)==monitor &&
                _area.Bounds==ClientRectangle && RecoverySpansViewport(),"enter immersive");
            RevealFromFullscreenEdge();
            Verify(_toolbar.Visible && RecoverySpansViewport(),"reveal toolbar");
        }
        Point Caption()
        {
            int row=_toolbar.Height/2;
            return Enumerable.Range(0,_toolbar.Width).Select(x=>_toolbar.PointToScreen(new Point(x,row)))
                .First(p=>p.X>=monitor.Left+monitor.Width/4 && IsToolbarCaption(p) && WindowChrome.TestHit(Handle,p)==2);
        }
        void Press(Point p) => WindowChrome.SendPointerMessage(Handle,WindowChrome.CaptionPressMessage,2,p);
        void Move(Point p) => WindowChrome.SendPointerMessage(Handle,WindowChrome.ClientMouseMoveMessage,1,PointToClient(p));
        void Release(Point p) => WindowChrome.SendPointerMessage(Handle,WindowChrome.ClientMouseUpMessage,0,PointToClient(p));
        try {
            // A full egress via the caption should retain the actual restore size, even
            // when the window originally entered fullscreen from a snapped state.
            Enter(maximized:true);
            var start=Caption();
            Press(start);
            UpdateFullscreenPointer(new Point(start.X,monitor.Top+_toolbar.Height+120));
            Verify(_toolbar.Visible,"toolbar stayed revealed during capture");
            Move(new Point(start.X+25,monitor.Top+135));
            Verify(!_fullscreen && WindowState==FormWindowState.Normal && Size==original.Size &&
                RecoverySpansViewport(),"drag restores the normal window over the recovery view");
            Verify(CancelToolbarRestoreDrag() && _fullscreen && RecoverySpansViewport(),"cancel restored immersive");
            RevealFromFullscreenEdge();
            start=Caption();
            Press(start);
            // A press + release with coalesced mouse motion must not strand the drag.
            Release(new Point(start.X+24,monitor.Top+156));
            Verify(!_fullscreen && WindowState==FormWindowState.Normal && Size==original.Size &&
                RecoverySpansViewport() && _restoreDrag is null,"release without a move leaves immersive");
            SnapCaptionDrop(new Point(work.Left+work.Width/2,monitor.Top+1),monitor,work);
            Verify(WindowState==FormWindowState.Maximized && RectangleToScreen(ClientRectangle)==work &&
                RecoverySpansViewport(),"snap still works over the recovery view");
            SetFullscreen(true);
            Verify(_fullscreen && RectangleToScreen(ClientRectangle)==monitor && RecoverySpansViewport(),
                "fullscreen can reenter from maximize");
            SetFullscreen(false);
            Verify(WindowState==FormWindowState.Maximized && RectangleToScreen(ClientRectangle)==work &&
                RecoverySpansViewport(),"normal immersive exit restores maximized state");
        } finally {
            if (_restoreDrag is not null) EndToolbarRestoreDrag();
            if (_fullscreen) SetFullscreen(false,restoreMaximized:false);
            WindowState=FormWindowState.Normal;
            Bounds=original;
        }
    }
}

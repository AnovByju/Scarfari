using System.Runtime.InteropServices;

// Keep DWM's shadow/resize behavior while removing the light accent stripe.
// Fullscreen uses the native maximize/restore placement path with monitor bounds.
internal static class WindowChrome
{
    internal const int GetMinMaxInfoMessage = 0x0024, CalculateClientMessage = 0x0083, HitTestMessage = 0x0084;
    private const uint RefreshFrame = 0x0020 | 0x0001 | 0x0002 | 0x0004 | 0x0010;
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int bytes);
    internal static int LastBorderResult { get; private set; } = -1;
    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr hwnd);
    internal const int NonClientPaintMessage=0x0085, NonClientActivateMessage=0x0086;
    internal const int SizeMessage=0x0005,SizeMaximized=2;
    internal const int EnterSizeMoveMessage=0x0231,ExitSizeMoveMessage=0x0232,MovingMessage=0x0216,
        CancelModeMessage=0x001f,CaptionDoubleClickMessage=0x00a3;
    internal const int CaptionPressMessage=0x00a1,ClientMouseMoveMessage=0x0200,
        ClientMouseUpMessage=0x0202,CaptureChangedMessage=0x0215;

    internal static Point RestoredToolbarLocation(Point cursor,Size restored,int toolbarHeight,double x,double y)
    {
        int anchorX=(int)Math.Round(Math.Clamp(x,0,1)*Math.Max(0,restored.Width-1));
        int anchorY=(int)Math.Round(Math.Clamp(y,0,1)*Math.Max(0,toolbarHeight-1));
        return new Point(cursor.X-anchorX,cursor.Y-anchorY);
    }

    internal static void SendPointerMessage(nint hwnd,int message,nint keys,Point point)
    {
        var packed=new nint(unchecked((int)((uint)(ushort)point.X | ((uint)(ushort)point.Y<<16))));
        _=SendMessageW(hwnd,message,keys,packed);
    }

    internal readonly record struct EdgeSnap(bool Maximize,Rectangle Bounds);
    internal static EdgeSnap? SnapTarget(Point p,Rectangle screen,Rectangle work,int threshold)
    {
        if(!screen.Contains(p) || work.Width<2 || work.Height<2) return null;
        // A taskbar may reserve space on any side. Use the physical edge and the
        // working-area edge as drop targets, but always leave the taskbar clear.
        if(p.Y<=screen.Top+threshold || Math.Abs(p.Y-work.Top)<=threshold)
            return new EdgeSnap(true,work);
        int half=work.Width/2;
        if(p.X<=screen.Left+threshold || Math.Abs(p.X-work.Left)<=threshold)
            return new EdgeSnap(false,new Rectangle(work.Left,work.Top,half,work.Height));
        if(p.X>=screen.Right-1-threshold || Math.Abs(p.X-(work.Right-1))<=threshold)
            return new EdgeSnap(false,new Rectangle(work.Left+half,work.Top,work.Width-half,work.Height));
        return null;
    }
    internal static int TestHit(nint hwnd,Point screen)
    {
        var packed=new nint(unchecked((int)((uint)(ushort)screen.X | ((uint)(ushort)screen.Y<<16))));
        return (int)SendMessageW(hwnd,HitTestMessage,0,packed);
    }
    internal static int ResizeHit(Point p,Size size,int edge,int corner)
    {
        if(p.X<0 || p.Y<0 || p.X>=size.Width || p.Y>=size.Height) return 0;
        bool l=p.X<edge, r=p.X>=size.Width-edge, t=p.Y<edge, b=p.Y>=size.Height-edge;
        if(t) return p.X<corner ? 13 : p.X>=size.Width-corner ? 14 : 12;
        if(b) return p.X<corner ? 16 : p.X>=size.Width-corner ? 17 : 15;
        if(l) return p.Y<corner ? 13 : p.Y>=size.Height-corner ? 16 : 10;
        if(r) return p.Y<corner ? 14 : p.Y>=size.Height-corner ? 17 : 11;
        return 0;
    }
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window,nint update,nint region,uint flags);
    internal static void PaintStartFrame(nint window, bool immediate = true) =>
        RedrawWindow(window,0,0,0x0001 | 0x0020 | 0x0080 | (immediate ? 0x0100u : 0u)); // INVALIDATE | NOERASE | ALLCHILDREN, optionally UPDATENOW

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd,int mode);
    [DllImport("user32.dll")] private static extern IntPtr ChildWindowFromPointEx(IntPtr parent, PointValue location, uint flags);
    internal static IntPtr TestImmediateChild(IntPtr window, Point location) =>
        ChildWindowFromPointEx(window, new PointValue { X = location.X, Y = location.Y }, 1);
    internal static void PaintPageClient(IntPtr window, IntPtr dc) => SendMessageW(window, 0x0318, dc, new IntPtr(4));
    internal static void SendTestMessage(IntPtr window, int msg) => SendMessageW(window, msg, IntPtr.Zero, IntPtr.Zero);
    internal static void Restore(IntPtr hwnd) => ShowWindow(hwnd,9);
    internal static void Minimize(IntPtr hwnd)
    {
        // Use the system-command path first so the shell and taskbar track it.
        SendMessageW(hwnd,0x0112,new IntPtr(0xF020),IntPtr.Zero);
        if (!IsIconic(hwnd)) ShowWindow(hwnd,6);
    }
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out FrameRect rect);
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PointValue { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo {
        public PointValue Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack;
    }
    internal static Point ScreenPoint(IntPtr coordinate)
    {
        var packed=coordinate.ToInt64();
        return new Point(unchecked((short)packed),unchecked((short)(packed>>16)));
    }
    internal static Rectangle OuterBounds(IntPtr hwnd) =>
        GetWindowRect(hwnd,out var r) ? Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom) : Rectangle.Empty;

    internal static void SetMonitorMaximizeBounds(IntPtr messageData, Size monitor)
    {
        if(messageData==IntPtr.Zero || monitor.Width<1 || monitor.Height<1) return;
        var info=Marshal.PtrToStructure<MinMaxInfo>(messageData);
        // Windows treats maximize position as an offset from the current
        // monitor. Virtual-desktop coordinates here would double that offset.
        info.MaxPosition=new PointValue { X=0,Y=0 };
        info.MaxSize=new PointValue { X=monitor.Width,Y=monitor.Height };
        info.MaxTrack=info.MaxSize;
        Marshal.StructureToPtr(info,messageData,false);
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    internal static bool IsForeground(IntPtr hwnd) => GetForegroundWindow() == hwnd;
    internal static void DisableResizeTransitions(IntPtr hwnd)
    {
        int disabled = 1;
        _ = DwmSetWindowAttribute(hwnd, 3, ref disabled, sizeof(int)); // Only this preview window.
    }

    internal static void RefreshClientFrame(IntPtr hwnd) =>
        SetWindowPos(hwnd,IntPtr.Zero,0,0,0,0,RefreshFrame);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int bytes);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd,nint region,bool redraw);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint hwnd,nint region);
    [DllImport("gdi32.dll")] private static extern nint CreatePolygonRgn([In] PointValue[] points,int count,int fill);
    private static PointValue[] CompactOutline(Size size,int radius)
    {
        int r=Math.Min(radius,Math.Min(size.Width,size.Height)/2);
        int steps=Math.Max(12,r);
        var points=new PointValue[4*(steps+1)];
        // A squarer, gradually joining curve than the old circular arcs.
        for(int corner=0;corner<4;corner++){
            float x=corner is 0 or 3 ? r : size.Width-r;
            float y=corner is 0 or 1 ? r : size.Height-r;
            for(int i=0;i<=steps;i++){
                double a=Math.PI*(corner+2+i/(double)steps)/2;
                double dx=Math.Cos(a),dy=Math.Sin(a);
                points[corner*(steps+1)+i]=new PointValue {
                    X=(int)Math.Round(x+r*Math.CopySign(Math.Pow(Math.Abs(dx),.74),dx)),
                    Y=(int)Math.Round(y+r*Math.CopySign(Math.Pow(Math.Abs(dy),.74),dy))
                };
            }
        }
        return points;
    }
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region,int x,int y);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);

    internal static bool ApplyCornerMask(nint hwnd,Size outer,int radius,bool redraw)
    {
        if(radius==0) return SetWindowRgn(hwnd,0,redraw)!=0;
        var outline=CompactOutline(outer,radius);
        var region=CreatePolygonRgn(outline,outline.Length,1);
        if(region==0) return false;
        if(SetWindowRgn(hwnd,region,redraw)!=0) return true; // Windows owns this handle now.
        DeleteObject(region);
        return false;
    }
    internal static string CornerDiagnostic {get;private set;}="";
    internal static bool CheckCornerMask(nint hwnd,Rectangle client,bool rounded)
    {
        var region=CreateRectRgn(0,0,0,0);
        if(region==0) return false;
        try {
            int result=GetWindowRgn(hwnd,region);
            CornerDiagnostic=$"region={result}";
            if(!rounded) return result==0;
            if(result<=1 || client.Width<40 || client.Height<40) return false;
            var origin=OuterBounds(hwnd).Location;
            client.Offset(-origin.X,-origin.Y);
            int x=client.Left,y=client.Top,r=client.Right-1,b=client.Bottom-1;
            int mx=(x+r)/2,my=(y+b)/2;
            CornerDiagnostic += $"; corners={PtInRegion(region,x+2,y+2)},{PtInRegion(region,r-2,y+2)},{PtInRegion(region,x+2,b-2)},{PtInRegion(region,r-2,b-2)} edges={PtInRegion(region,mx,y)},{PtInRegion(region,mx,b)},{PtInRegion(region,x,my)},{PtInRegion(region,r,my)}";
            return !PtInRegion(region,x+2,y+2) && !PtInRegion(region,r-2,y+2) &&
                !PtInRegion(region,x+2,b-2) && !PtInRegion(region,r-2,b-2) &&
                PtInRegion(region,mx,y) && PtInRegion(region,mx,b) &&
                PtInRegion(region,x,my) && PtInRegion(region,r,my);
        } finally { DeleteObject(region); }
    }
    internal static int CornerPreference(IntPtr hwnd) =>
        OperatingSystem.IsWindowsVersionAtLeast(10,0,22000) &&
            DwmGetWindowAttribute(hwnd,33,out int value,sizeof(int))==0 ? value : -1;
    internal static void SetCorners(IntPtr hwnd,bool rounded)
    {
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)) return;
        int preference=rounded && !SystemInformation.HighContrast ? 2 : 1;
        _ = DwmSetWindowAttribute(hwnd,33,ref preference,sizeof(int));
    }
    internal static void SetDarkBorder(IntPtr hwnd,bool darkAppearance=true)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)) return;
        int dark=darkAppearance?1:0, border=SystemInformation.HighContrast ? unchecked((int)0xffffffff) : unchecked((int)0xfffffffe);
        _ = DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));
        LastBorderResult = DwmSetWindowAttribute(hwnd,34,ref border,sizeof(int));
        int caption = SystemInformation.HighContrast ? unchecked((int)0xffffffff) : darkAppearance ? 0x001b1918 : 0x00f7f4f1;
        _ = DwmSetWindowAttribute(hwnd,35,ref caption,sizeof(int));
    }
}

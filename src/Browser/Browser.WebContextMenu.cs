using System.Runtime.InteropServices;
using System.Text;
using System.Globalization;

internal sealed partial class Browser
{
    internal bool CanShowWebContextMenu(Tab tab)=>!_closing && !IsDisposed && !_showOverview &&
        !_home.Visible && DisplayedTab==tab && !tab.RendererStopped && tab.Host.Visible;
    internal bool IsWebContextFixture=>_smoke is not null;
    internal bool OpenWebLinkInBackground(Tab source,string? address)
    {
        if(!CanShowWebContextMenu(source) || !WebLinkHit.SafeAddress(address,out var url) || _items.Count>=20)return false;
        AddTab(false,url,privateTab:HasPrivateTab(source),background:true,privateSessionSource:source);
        return true;
    }
    internal ContextMenuStrip? ShowWebContextMenu(Tab tab,Point screen,IReadOnlyList<WebContextMenuBridge.Row> rows,Action<WebContextMenuBridge.Row> choose)
    {
        if(!CanShowWebContextMenu(tab))return null;
        var menu=new ScarfariContextMenu(()=>_toolbar.Palette,PaintContextBackdrop,websiteStyle:true);
        menu.AccessibleName="Web page actions";
        void AddRows(ToolStripItemCollection items,IReadOnlyList<WebContextMenuBridge.Row> entries) {
            foreach(var row in entries) {
                if(row.Separator){items.Add(new ToolStripSeparator());continue;}
                var item=new ToolStripMenuItem(row.Title){Enabled=row.Enabled,Checked=row.Checked};
                if(row.Children is { } nested)AddRows(item.DropDownItems,nested);
                else item.Click+=(_,_)=>choose(row);
                items.Add(item);
            }
        }
        AddRows(menu.Items,rows);
        menu.Closed+=(_,_)=>DisposeMenuAfterClose(menu);
        menu.Show(tab.Host,tab.Host.PointToClient(screen));
        if(menu.Visible)return menu;
        menu.Dispose();
        return null;
    }
}

internal sealed partial class Tab
{
    private WebContextMenuBridge? _webContextMenu;
    private void AttachWebContextMenu()
    {
        if (Window!=IntPtr.Zero && Host.FindForm() is Browser browser)
            _webContextMenu=WebContextMenuBridge.TryAttach(this,browser);
    }
    private void DetachWebContextMenu(){_webContextMenu?.Dispose();_webContextMenu=null;}
    internal bool RouteMiddleWebNavigation(string address) => _webContextMenu?.RouteMiddleNavigation(address)==true;
    internal bool ClaimMiddleWebLink(string address,out bool alreadyOpened)
    {
        alreadyOpened=false;
        return _webContextMenu?.ClaimMiddle(address,out alreadyOpened)==true;
    }
}

// WinCairo's Win port routes the proposed menu through an HMENU on the owned
// WebView window and dispatches by position with WM_MENUCOMMAND. The public
// WKPageSelectContextMenuItem API doesn't expose the originating iframe from its
// menu callback. Mirror the exact live tree instead and let WebKit execute its
// own entry, so editing, selection, iframe links and native actions remain native.
internal sealed class WebContextMenuBridge : IDisposable
{
    internal sealed record Row(nint Menu,int Index,uint Id,string Title,bool Enabled,bool Checked,bool Separator,List<Row>? Children,string? BackgroundLink=null);
    internal static Func<string[],int>? ChooseForFixture=null;
    private const uint InitMenuPopup=0x0117, MenuCommand=0x0126, NcDestroy=0x0082;
    private const uint NotifyByPosition=0x08000000, MenuStyle=0x10;
    private const uint ItemState=1,ItemId=2,ItemSubmenu=4,ItemType=0x100,ByPosition=0x400;
    private readonly Tab _tab;
    private readonly Browser _browser;
    private readonly nint _window;
    private readonly Subclass _subclass;
    private ContextMenuStrip? _popup;
    private int _generation;
    private Point? _requestedAt;
    private bool _disposed;
    private WebLinkHit? _hit;
    private long _middleAt=-1000;
    private string? _middleOpened;
    private bool _middleNativeClaimed;
    private Point? _middleDown;
    private string? _middlePageAddress;

    private WebContextMenuBridge(Tab tab,Browser browser)
    {
        _tab=tab;_browser=browser;_window=tab.Window;_subclass=HandleMessage;
    }
    internal static WebContextMenuBridge? TryAttach(Tab tab,Browser browser)
    {
        var bridge=new WebContextMenuBridge(tab,browser);
        if(!SetWindowSubclass(tab.Window,bridge._subclass,1,0))return null;
        tab.Host.VisibleChanged+=bridge.OnHostVisibilityChanged;
        bridge._hit=WebLinkHit.Attach(tab.Page);
        return bridge;
    }

    private nint HandleMessage(nint hwnd,uint message,nuint wparam,nint lparam,nuint id,nuint reference)
    {
        if(message==NcDestroy) {
            Dispose();
            return DefSubclassProc(hwnd,message,wparam,lparam);
        }
        try {
            // Observe only; the exact original wheel message still reaches WebKit.
            if(message is 0x020A or 0x020E or 0x0114 or 0x0115)_browser.ObserveNativePageScroll(_tab);
            // Also invalidate for background-hover scrolling while a popup is open.
            if(message is 0x020A or 0x020E or 0x0114 or 0x0115 or 0x0246 or 0x0100 or 0x0104 or 0x0201)
                _browser.ForgetWebsitePopupScene(_tab);
            if(message is 0x0201 or 0x0204 or 0x0100 or 0x0104 or 0x020A or 0x020E) {
                _middleDown=null;_middleAt=-1000;
            }
            if(message==0x0207) {
                _middleDown=WindowChrome.ScreenPoint(lparam); _middleAt=Environment.TickCount64;
                _middleOpened=null; _middleNativeClaimed=false; _middlePageAddress=PrecisionHistoryPageCheck.CommittedUrl(_tab.Page);
            }
            if(message==0x0208 && _middleDown is Point down) {
                _middleDown=null;
                var up=WindowChrome.ScreenPoint(lparam);
                if(Math.Abs(down.X-up.X)<=8 && Math.Abs(down.Y-up.Y)<=8 && _browser.CanShowWebContextMenu(_tab)) {
                    _middleAt=Environment.TickCount64;
                    var stamp=_middleAt;
                    _tab.Host.BeginInvoke((Action)(async()=>await ProbeMiddleAsync(up,stamp)));
                }
            }
            if(message==0x0204) _hit?.Clear();
            if(message is 0x0204 or 0x0205) {
                _requestedAt=WindowChrome.ScreenPoint(lparam);
                var pt=_requestedAt.Value;
                if(ClientToScreen(hwnd,ref pt))_requestedAt=pt;
            }
            if((message is 0x0100 or 0x0104) && (wparam is 0x5D or 0x79))_requestedAt=null;
            if(message==InitMenuPopup && !_disposed && ((nuint)lparam>>16)==0 && !_browser.IsDisposed &&
                _tab.Host.IsHandleCreated && _browser.CanShowWebContextMenu(_tab)) {
                var menu=(nint)wparam;
                var info=new MenuInfo{Size=(uint)Marshal.SizeOf<MenuInfo>(),Mask=MenuStyle};
                if(GetMenuInfo(menu,ref info) && (info.Style&NotifyByPosition)!=0) {
                    int budget=256;
                    var rows=ReadMenu(menu,0,ref budget);
                    var link=_hit?.TakeAddress();
                    if(rows is not null && WebLinkHit.SafeAddress(link,out var target)) {
                        int nativeIndex=rows.FindIndex(r=>r.Title.Equals("Open Link in New Window",StringComparison.OrdinalIgnoreCase) || r.Title.Equals("Open Link in New Tab",StringComparison.OrdinalIgnoreCase));
                        if(nativeIndex>=0) rows[nativeIndex]=rows[nativeIndex] with {Title="Open Link in New Tab",BackgroundLink=target};
                        else rows.Insert(0,new(menu,-1,0,"Open Link in New Tab",true,false,false,null,target));
                    }
                    if(rows is { Count:>0 }) {
                        int generation=++_generation;
                        var anchor=_requestedAt ?? Cursor.Position;
                        _requestedAt=null;
                        // A failed EndMenu leaves standard Windows behavior intact.
                        if(EndMenu()) {
                            _tab.Host.BeginInvoke((Action)(()=>Open(menu,rows,anchor,generation)));
                            return 0;
                        }
                    }
                }
            }
        } catch(InvalidOperationException) { /* During window destruction, leave the native path intact. */ }
        return DefSubclassProc(hwnd,message,wparam,lparam);
    }

    private void Open(nint menu,List<Row> rows,Point anchor,int generation)
    {
        if(!Current(menu,generation))return;
        string address=Kit.ReadUrl(_tab.Page);
        ClosePopup();
        void Choose(Row row) {
            if(!Current(menu,generation) || Kit.ReadUrl(_tab.Page)!=address)return;
            if(row.BackgroundLink is {} target){_browser.OpenWebLinkInBackground(_tab,target);return;}
            if(!IsMenu(row.Menu) || !TryReadItem(row.Menu,row.Index,out var now) ||
                now.Id!=row.Id || now.Submenu!=0 || (now.State&3)!=0 || ReadTitle(row.Menu,row.Index)!=row.Title)return;
            SendMessage(_window,MenuCommand,(nuint)row.Index,row.Menu);
        }
        if(_browser.IsWebContextFixture && ChooseForFixture is { } fixture) {
            var choices=rows.Where(row=>row.Enabled && !row.Separator && row.Children is null).ToArray();
            int index=fixture(choices.Select(row=>row.Title).ToArray());
            if((uint)index<(uint)choices.Length)Choose(choices[index]);
            return;
        }
        _popup=_browser.ShowWebContextMenu(_tab,anchor,rows,row=>{
            // A command can synchronously navigate or hide the WebKit host. Dispatch after
            // WinForms has hidden its menu to avoid reentering ToolStrip's close logic.
            if(!Current(menu,generation) || !_tab.Host.IsHandleCreated)return;
            try{_tab.Host.BeginInvoke((Action)(()=>Choose(row)));}
            catch(InvalidOperationException){/* The host was destroyed before dispatch. */}
        });
        if(_popup is {} open) open.Closed+=(_,_)=>{if(ReferenceEquals(_popup,open))_popup=null;};
    }
    private bool Current(nint menu,int generation)=>!_disposed && generation==_generation && _tab.Window==_window &&
        _browser.CanShowWebContextMenu(_tab) && IsMenu(menu);

    private static List<Row>? ReadMenu(nint menu,int depth,ref int budget)
    {
        if(depth>8 || !IsMenu(menu))return null;
        int count=GetMenuItemCount(menu);
        if(count<0 || count>budget)return null;
        budget-=count;
        var rows=new List<Row>(count);
        for(int i=0;i<count;i++){
            if(!TryReadItem(menu,i,out var item))return null;
            bool separator=(item.Type&0x800)!=0;
            if((item.Type&0x104)!=0)return null; // Owner-drawn or bitmap-only: keep WebKit's native handling.
            var title=separator?"":ReadTitle(menu,i);
            if(!separator && title.Length==0)return null;
            List<Row>? nested=item.Submenu==0?null:ReadMenu(item.Submenu,depth+1,ref budget);
            if(item.Submenu!=0 && nested is null)return null;
            rows.Add(new(menu,i,item.Id,title,(item.State&3)==0,(item.State&8)!=0,separator,nested));
        }
        return rows;
    }
    private static bool TryReadItem(nint menu,int index,out MenuItemInfo item)
    {
        item=new(){Size=(uint)Marshal.SizeOf<MenuItemInfo>(),Mask=ItemState|ItemId|ItemType|ItemSubmenu};
        return GetMenuItemInfo(menu,(uint)index,true,ref item);
    }
    private static string ReadTitle(nint menu,int index)
    {
        var title=new StringBuilder(1024);
        GetMenuString(menu,(uint)index,title,title.Capacity,ByPosition);
        return title.ToString();
    }

    internal bool ClaimMiddle(string address,out bool alreadyOpened)
    {
        alreadyOpened=false;
        if(Environment.TickCount64-_middleAt>1000 || _middlePageAddress!=PrecisionHistoryPageCheck.CommittedUrl(_tab.Page) ||
            !WebLinkHit.SafeAddress(address,out var url))return false;
        alreadyOpened=string.Equals(_middleOpened,url,StringComparison.Ordinal);
        if(_middleNativeClaimed && !alreadyOpened)return false;
        _middleNativeClaimed=true;
        _middleOpened=url;
        return true;
    }

    internal bool RouteMiddleNavigation(string address)
    {
        if(!_browser.CanShowWebContextMenu(_tab) || !ClaimMiddle(address,out var duplicate))return false;
        if(duplicate)return true;
        // WebKit's policy callback is synchronous: returning true ignores only
        // this exact link action. Open after the callback unwinds.
        var page=_tab.Page;
        var committed=_middlePageAddress;
        try {
            _tab.Host.BeginInvoke((Action)(()=>{
                if(!_disposed && _tab.Page==page && PrecisionHistoryPageCheck.CommittedUrl(page)==committed)
                    _browser.OpenWebLinkInBackground(_tab,address);
            }));
            return true;
        } catch(InvalidOperationException){return false;}
    }

    private async Task ProbeMiddleAsync(Point local,long stamp)
    {
        try {
            bool Current()=>!_disposed && stamp==_middleAt && !_middleNativeClaimed && _tab.Window==_window &&
                _browser.CanShowWebContextMenu(_tab) && PrecisionHistoryPageCheck.CommittedUrl(_tab.Page)==_middlePageAddress;
            if(!Current() || _tab.Host.Width<1 || _tab.Host.Height<1)return;
            var url=await WebLinkHit.Probe(_tab.Page,local.X/(double)_tab.Host.Width,local.Y/(double)_tab.Host.Height);
            await Task.Delay(160); // Let WebKit's own middle-click auxiliary callback take precedence.
            if(!Current() || !WebLinkHit.SafeAddress(url,out var target))return;
            _middleOpened=target;
            if(!_browser.OpenWebLinkInBackground(_tab,target))_middleOpened=null;
        } catch { /* A changed or unsupported document retains ordinary native input. */ }
    }
    private void OnHostVisibilityChanged(object? sender,EventArgs args)
    {
        if(_tab.Host.Visible)return;
        ++_generation;
        _requestedAt=null;
        _middleDown=null;_middleAt=-1000;_hit?.Clear();
        ClosePopup();
    }

    private void ClosePopup()
    {
        var menu=_popup;
        _popup=null;
        if(menu is {IsDisposed:false,Disposing:false,Visible:true})menu.Close();
    }

    public void Dispose()
    {
        if(_disposed)return;
        _disposed=true;++_generation;
        _tab.Host.VisibleChanged-=OnHostVisibilityChanged;
        _hit?.Dispose();_hit=null;
        RemoveWindowSubclass(_window,_subclass,1);
        ClosePopup();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MenuItemInfo
    {
        internal uint Size,Mask,Type,State,Id;
        internal nint Submenu,CheckedBitmap,UncheckedBitmap;
        internal nuint ItemData;
        internal nint Text;
        internal uint TextLength;
        internal nint Bitmap;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MenuInfo
    {
        internal uint Size,Mask,Style,MaxHeight;
        internal nint Brush;
        internal uint HelpId;
        internal nuint Data;
    }
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint Subclass(nint hwnd,uint message,nuint wparam,nint lparam,nuint id,nuint reference);
    [DllImport("comctl32.dll",ExactSpelling=true)] private static extern bool SetWindowSubclass(nint hwnd,Subclass proc,nuint id,nuint reference);
    [DllImport("comctl32.dll",ExactSpelling=true)] private static extern bool RemoveWindowSubclass(nint hwnd,Subclass proc,nuint id);
    [DllImport("comctl32.dll",ExactSpelling=true)] private static extern nint DefSubclassProc(nint hwnd,uint message,nuint wparam,nint lparam);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern bool EndMenu();
    [DllImport("user32.dll",ExactSpelling=true)] private static extern bool IsMenu(nint menu);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern bool GetMenuInfo(nint menu,ref MenuInfo info);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll",EntryPoint="GetMenuItemInfoW",ExactSpelling=true)] private static extern bool GetMenuItemInfo(nint menu,uint index,bool byPosition,ref MenuItemInfo item);
    [DllImport("user32.dll",EntryPoint="GetMenuStringW",CharSet=CharSet.Unicode,ExactSpelling=true)] private static extern int GetMenuString(nint menu,uint index,StringBuilder buffer,int capacity,uint flags);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern bool ClientToScreen(nint hwnd,ref Point point);
    [DllImport("user32.dll",EntryPoint="SendMessageW",ExactSpelling=true)] private static extern nint SendMessage(nint hwnd,uint message,nuint wparam,nint lparam);
}

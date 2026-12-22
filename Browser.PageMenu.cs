using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    [DllImport("WebKit2.dll")] private static extern double WKPageGetPageZoomFactor(nint page);
    [DllImport("WebKit2.dll")] private static extern void WKPageSetPageZoomFactor(nint page,double factor);
    private static readonly int[] ZoomLevels=[50,67,75,80,90,100,110,125,150,175,200,250,300];
    private bool CanZoom(Tab tab)=>_active==tab && !tab.ShowsSharedStart && tab.Page!=0 && !tab.RendererStopped && ActiveVideo is null;
    private static int PagePercent(Tab tab)=>(int)Math.Round(WKPageGetPageZoomFactor(tab.Page)*100);
    private void SaveReadingTab(Tab tab)
    {
        if(!_items.Contains(tab) || HasPrivateTab(tab) || SessionAddress(DisplayedAddress(tab)) is not {} address)return;
        _sidebar.AddReadingEntry(new Sidechick.Entry(tab,tab.Label.Text,address,tab==_active));
    }
    private bool HandlePageKey(Keys key)
    {
        if(key==(Keys.Control|Keys.Shift|Keys.L)){ToggleSidebar();return true;}
        if(_active is not {} tab)return false;
        if(key==(Keys.Control|Keys.Shift|Keys.D)){SaveReadingTab(tab);return true;}
        int step=key switch {
            (Keys.Control|Keys.Add) or (Keys.Control|Keys.Oemplus) or (Keys.Control|Keys.Shift|Keys.Oemplus)=>1,
            (Keys.Control|Keys.Subtract) or (Keys.Control|Keys.OemMinus)=>-1,
            (Keys.Control|Keys.D0) or (Keys.Control|Keys.NumPad0)=>0,
            _=>99
        };
        if(step==99 || !CanZoom(tab))return false;
        int current=PagePercent(tab);
        int next=step>0 ? ZoomLevels.FirstOrDefault(x=>x>current,ZoomLevels[^1]) :
            step<0 ? ZoomLevels.LastOrDefault(x=>x<current,ZoomLevels[0]) : 100;
        WKPageSetPageZoomFactor(tab.Page,next/100d);
        return true;
    }
    private ScarfariContextMenu CreatePageMenu(Tab tab)
    {
        var menu=new ScarfariContextMenu(()=>_toolbar.Palette,PaintContextBackdrop,addressStyle:true,
            popupScene:CaptureStartPopupScene){AccessibleName="Page Menu",PageStyle=true};
        bool web=SessionAddress(DisplayedAddress(tab)) is not null;
        void Command(string title,Keys keys,bool enabled=true)
        {
            var item=new ToolStripMenuItem(title,null,(_,_)=>{if(tab==_active)HandleBrowserKey(keys);});
            item.Enabled=enabled;
            menu.Items.Add(item);
        }
        Command(ReaderViewIsOpen?"Hide Reader":"Show Reader",Keys.Alt|Keys.R,web && CanZoom(tab));
        menu.Items.Add(new ToolStripSeparator());
        int percent=CanZoom(tab)?PagePercent(tab):100;
        var zoom=new ToolStripMenuItem($"Zoom    {percent}%"){Enabled=CanZoom(tab)};
        foreach(int level in ZoomLevels) {
            zoom.DropDownItems.Add(new ToolStripMenuItem($"{level}%",null,(_,_)=>{
                if(CanZoom(tab)) WKPageSetPageZoomFactor(tab.Page,level/100d);
            }){Checked=level==percent});
        }
        menu.Items.Add(zoom);
        Command("Find on Page…",Keys.Control|Keys.F,web);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Add to Favorites",null,(_,_)=>AddPageToStartFavorites(tab)).Enabled=web && !HasPrivateTab(tab);
        Command("Add Bookmark",Keys.Control|Keys.D,web && !HasPrivateTab(tab));
        Command("Add to Reading List",Keys.Control|Keys.Shift|Keys.D,web && !HasPrivateTab(tab));
        menu.Items.Add("Copy Link",null,(_,_)=>{if(tab==_active)CopyPageLink();}).Enabled=web;
        return menu;
    }
    private bool _pageControlsChecked;
    private bool CheckPageControls(Tab tab)
    {
        using var menu=CreatePageMenu(tab);
        menu.Show(_toolbar,new Point(_toolbar.AddressBounds.Left,_toolbar.AddressBounds.Bottom+8));
        bool shape=menu.Visible && (SystemInformation.HighContrast || menu.Width>=menu.LogicalToDeviceUnits(280)) && menu.Items.Count==9 && menu.Items[0].Enabled &&
            menu.Items[2] is ToolStripMenuItem zoom && zoom.DropDownItems.Count==ZoomLevels.Length;
        using(var shot=new Bitmap(menu.Width,menu.Height)){
            menu.DrawToBitmap(shot,menu.ClientRectangle);
            shot.Save(Path.ChangeExtension(_smoke!,".page.png"));
        }
        menu.Close();
        return shape && HandlePageKey(Keys.Control|Keys.Oemplus) && PagePercent(tab)==110 &&
            HandlePageKey(Keys.Control|Keys.OemMinus) && PagePercent(tab)==100 &&
            HandlePageKey(Keys.Control|Keys.D0) && PagePercent(tab)==100;
    }
    private void ShowPageMenu()
    {
        if(_active is not {} tab)return;
        _suggestions.Dismiss();
        var menu=CreatePageMenu(tab);
        menu.Closed+=(_,_)=>DisposeMenuAfterClose(menu);
        var field=_toolbar.AddressBounds;
        menu.Show(_toolbar,new Point(Math.Max(0,field.Left-LogicalToDeviceUnits(122)),field.Bottom+LogicalToDeviceUnits(8)));
    }
}

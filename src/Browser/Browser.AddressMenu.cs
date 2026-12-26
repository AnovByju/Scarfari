using System.Runtime.InteropServices;

// This is browser chrome, never part of WebKit's page menu. WM_CONTEXTMENU covers mouse,
// Shift+F10, and the Menu key using the same keyboard-navigable ToolStrip menu.
internal sealed class AddressField : TextBox
{
    private bool _undoCommand,_redo;
    private nint _blueCaretBitmap;
    private Color _blueCaretBackground;
    [StructLayout(LayoutKind.Sequential)] private struct CaretInfo {
        internal uint Size,Flags;
        internal nint Active,Focus,Capture,MenuOwner,MoveSize,Caret;
        internal int Left,Top,Right,Bottom;
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread,ref CaretInfo info);
    [DllImport("user32.dll")] private static extern bool CreateCaret(nint window,nint bitmap,int width,int height);
    [DllImport("user32.dll")] private static extern bool SetCaretPos(int x,int y);
    [DllImport("user32.dll")] private static extern bool ShowCaret(nint window);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint bitmap);
    // The edit control owns caret position and blinking. A color bitmap is
    // XOR-composited by Win32, so mask against the actual flat editor face.
    // This changes only the insertion caret, never the Windows mouse pointer.
    private static Color CaretMask(Color background,Color desired)=>Color.FromArgb(background.R^desired.R,background.G^desired.G,background.B^desired.B);
    internal static bool CheckCaretColorForFixture(){
        foreach(var b in new[]{Color.FromArgb(34,40,52),Color.FromArgb(241,243,249)}){
            var desired=LiquidMaterial.Accent(b.GetBrightness()>.5f);
            var mask=CaretMask(b,desired);
            if((b.R^mask.R)!=desired.R || (b.G^mask.G)!=desired.G || (b.B^mask.B)!=desired.B)return false;
        }
        return true;
    }
    private void ReleaseBlueCaretBitmap(){
        if(_blueCaretBitmap!=0){DeleteObject(_blueCaretBitmap);_blueCaretBitmap=0;}
    }
    private void ApplyBlueCaret(){
        if(!IsHandleCreated || IsDisposed || !Focused || SystemInformation.HighContrast || SelectionLength!=0 ||
            (_blueCaretBitmap!=0 && _blueCaretBackground==BackColor))return;
        var info=new CaretInfo{Size=(uint)Marshal.SizeOf<CaretInfo>()};
        if(!GetGUIThreadInfo(0,ref info) || info.Focus!=Handle || info.Caret!=Handle || info.Bottom<=info.Top)return;
        var desired=LiquidMaterial.Accent(BackColor.GetBrightness()>.5f);
        using var bitmap=new Bitmap(Math.Max(1,info.Right-info.Left),Math.Max(1,info.Bottom-info.Top),System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(bitmap))g.Clear(CaretMask(BackColor,desired));
        nint handle=bitmap.GetHbitmap();
        if(!CreateCaret(Handle,handle,0,0)){DeleteObject(handle);return;}
        ReleaseBlueCaretBitmap();_blueCaretBitmap=handle;_blueCaretBackground=BackColor;
        SetCaretPos(info.Left,info.Top);ShowCaret(Handle);
    }
    protected override void OnHandleDestroyed(EventArgs e){base.OnHandleDestroyed(e);ReleaseBlueCaretBitmap();}
    protected override void OnBackColorChanged(EventArgs e){base.OnBackColorChanged(e);if(Focused && IsHandleCreated)BeginInvoke((Action)ApplyBlueCaret);}
    internal bool CanRedoEdit=>_redo && CanUndo;
    internal bool CanUndoEdit=>!_redo && CanUndo;
    internal void UndoEdit(bool redo)
    {
        if(redo ? !CanRedoEdit : !CanUndoEdit) return;
        _undoCommand=true;
        try { Undo(); _redo=!redo; }
        finally { _undoCommand=false; }
    }
    // Native edit stays live throughout the slide, including the caret, IME,
    // selection, clipboard and keyboard. Keep the cue visible while focused.
    [DllImport("user32.dll",EntryPoint="SendMessageW",CharSet=CharSet.Unicode)]
    private static extern nint SetCueBanner(nint handle,uint message,nint wParam,string text);
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        SetCueBanner(Handle,0x1501,1,PlaceholderText);
        BeginInvoke((Action)ApplyBlueCaret);
    }
    protected override void OnTextChanged(EventArgs e)
    {
        if(!_undoCommand)_redo=false;
        base.OnTextChanged(e);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(keyData is (Keys.Control|Keys.Z) or (Keys.Control|Keys.Y) or (Keys.Control|Keys.Shift|Keys.Z)){
            UndoEdit(keyData!=(Keys.Control|Keys.Z));
            return true;
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x007B && ContextMenuStrip is {} menu) {
            if(!Focused) Focus();
            menu.Close();
            var loc=m.LParam==-1 ? new Point(Math.Clamp(GetPositionFromCharIndex(SelectionStart).X,0,Width),Height)
                : PointToClient(new Point(unchecked((short)(m.LParam.ToInt64()&0xffff)),unchecked((short)(m.LParam.ToInt64()>>16))));
            menu.Show(this,loc);
            m.Result=0;
            return;
        }
        base.WndProc(ref m);
        if(m.Msg==0x0008) ReleaseBlueCaretBitmap(); // WM_KILLFOCUS: native edit removed its caret.
        else if(m.Msg is 0x0007 or 0x0101 or 0x0102 or 0x0202 or 0x00B1) ApplyBlueCaret();
    }
    internal void OpenMenuForFixture()=>SendMessage(Handle,0x007B,Handle,-1);

    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    private static extern nint SendMessage(nint handle,uint message,nint wParam,nint lParam);
}

internal sealed partial class Browser
{
    private ScarfariContextMenu? _addressMenu;

    private void AttachAddressMenu()
    {
        var menu=new ScarfariContextMenu(()=>_toolbar.Palette,PaintContextBackdrop,addressStyle:true,popupScene:CaptureStartPopupScene) {
            AccessibleName="Address bar actions"
        };
        _addressMenu=menu;
        _address.ContextMenuStrip=menu;
        _address.Disposed+=(_,_)=>menu.Dispose();

        var undo=menu.Items.Add("Undo",null,(_,_)=>_address.UndoEdit(redo:false));
        var redo=menu.Items.Add("Redo",null,(_,_)=>_address.UndoEdit(redo:true));
        menu.Items.Add(new ToolStripSeparator());
        var cut=menu.Items.Add("Cut",null,(_,_)=>ClipboardAction(_address.Cut));
        var copy=menu.Items.Add("Copy",null,(_,_)=>ClipboardAction(_address.Copy));
        var paste=menu.Items.Add("Paste",null,(_,_)=>ClipboardAction(_address.Paste));
        var go=menu.Items.Add("Paste and Go",null,(_,_)=>ClipboardAction(()=>{
            string input=Clipboard.GetText(TextDataFormat.UnicodeText).Trim();
            if(!TryAddressMenuTarget(input,out var url) || _active is not {} tab) return;
            _suggestions.Dismiss();
            NavigateTab(tab,url);
            FocusPage();
        }));
        var remove=menu.Items.Add("Delete",null,(_,_)=>_address.SelectedText="");
        var select=menu.Items.Add("Select All",null,(_,_)=>_address.SelectAll());
        menu.Items.Add(new ToolStripSeparator());
        var copyPage=menu.Items.Add("Copy Page Link",null,(_,_)=>{
            if(_active is {} tab && SessionAddress(DisplayedAddress(tab)) is {} url)CopyContextLink(url);
        });
        menu.Opening+=(_,_)=>{
            _suggestions.Dismiss();
            bool hasText=false;
            ClipboardAction(()=>{hasText=Clipboard.ContainsText(TextDataFormat.UnicodeText);});
            undo.Enabled=_address.CanUndoEdit;
            redo.Enabled=_address.CanRedoEdit;
            cut.Enabled=copy.Enabled=remove.Enabled=_address.SelectionLength>0;
            paste.Enabled=hasText;
            go.Enabled=hasText && _active is not null;
            select.Enabled=_address.TextLength>0;
            copyPage.Visible=_active is {} tab && SessionAddress(DisplayedAddress(tab)) is not null;
            menu.Items[^2].Visible=copyPage.Available;
        };
    }

    private bool TryAddressMenuTarget(string input,out string url)
    {
        url="";
        if(input.Length is 0 or >8192 || input.Any(char.IsControl)) return false;
        if(Uri.TryCreate(input,UriKind.Absolute,out var explicitUri) &&
            (input.Contains("://") || explicitUri.Scheme is "javascript" or "data" or "file" or "about") &&
            (explicitUri.Scheme is not ("http" or "https") || explicitUri.UserInfo.Length!=0)) return false;
        url=ResolveInput(input,_preferences.SearchEngine);
        return Uri.TryCreate(url,UriKind.Absolute,out var clean) &&
            clean.Scheme is ("http" or "https") && clean.UserInfo.Length==0;
    }

    private static void ClipboardAction(Action action)
    {
        try{action();}catch(ExternalException){/* The clipboard is temporarily owned by another process. */}
    }

    private bool CheckAddressMenu()
    {
        if(_addressMenu is not {} menu || _active is not {} tab) return false;
        bool expectedAnimation=GlassMotion.Enabled;
        bool CheckOne(bool onWebsite)
        {
            _address.Focus();
            _address.Text="scarfari fixture words";
            _address.SelectAll();
            int selected=_address.SelectionLength;
            _address.OpenMenuForFixture();
            if(!menu.Visible || menu.SourceControl!=_address || !ReferenceEquals(tab,_active) ||
                !menu.HasGlassShapeForCheck() || menu.AddressAnimationForFixture!=expectedAnimation) return false;
            var delete=menu.Items.OfType<ToolStripMenuItem>().Single(x=>x.Text=="Delete");
            bool enabled=delete.Enabled && selected>0;
            bool pageAction=menu.Items.OfType<ToolStripMenuItem>().Single(x=>x.Text=="Copy Page Link").Available;
            menu.Close();
            if(menu.Visible || menu.AddressAnimationForFixture || _address.SelectionLength!=selected ||
                !enabled || pageAction!=onWebsite) return false;
            delete.PerformClick();
            return _address.TextLength==0;
        }
        if(!CheckOne(onWebsite:false))return false;
        tab.BeginVisitFromStart("https://example.com/");
        bool first=CheckOne(onWebsite:true);
        tab.BeginVisitFromStart("https://www.apple.com/");
        bool second=CheckOne(onWebsite:true);
        tab.ShowStart();
        UpdatePagePresentation();
        RefreshAddress();
        FocusPage();
        return first && second && TryAddressMenuTarget("https://example.com/path",out var address) &&
            address=="https://example.com/path" && TryAddressMenuTarget("some search words",out _) &&
            !TryAddressMenuTarget("javascript:alert(1)",out _) && !TryAddressMenuTarget("https://user:secret@example.com",out _);
    }
}
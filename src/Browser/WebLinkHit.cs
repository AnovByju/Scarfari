using System.Runtime.InteropServices;
using System.Globalization;

internal sealed class WebLinkHit : IDisposable
{
    private const string Dll="WebKit2.dll";
    private readonly nint _page;
    private GCHandle _self;
    private string? _address;
    private long _at;
    private WebLinkHit(nint page) => _page=page;

    [StructLayout(LayoutKind.Sequential)]
    private struct Client { internal int Version; internal nint Info,Legacy,Custom,Dismissed,Proposed; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Proposed(nint page,nint proposed,out nint newMenu,nint hit,nint userData,nint info);
    private static readonly Proposed Observe=(nint page,nint proposed,out nint newMenu,nint hit,nint userData,nint info)=>{
        // WebKit adopts this reference. Preserve every proposed native item unchanged.
        newMenu=LoginWindowClient.Retain(proposed);
        try {
            var state=(WebLinkHit)GCHandle.FromIntPtr(info).Target!;
            state.Clear();
            if(state._page!=page || hit==0)return;
            var url=WKHitTestResultCopyAbsoluteLinkURL(hit);
            try {
                if(url!=0 && SafeAddress(Kit.ConsumeString(Kit.WKURLCopyString(url)),out var address)){
                    state._address=address;state._at=Environment.TickCount64;
                }
            } finally {Kit.Release(url);}
        } catch { }
    };
    internal static WebLinkHit? Attach(nint page)
    {
        if(page==0)return null;
        var state=new WebLinkHit(page);
        state._self=GCHandle.Alloc(state);
        try {
            var client=new Client{Version=2,Info=GCHandle.ToIntPtr(state._self),Proposed=Marshal.GetFunctionPointerForDelegate(Observe)};
            WKPageSetPageContextMenuClient(page,ref client);return state;
        } catch(Exception) { state._self.Free();return null; }
    }
    internal void Clear()=>_address=null;
    internal string? TakeAddress() {var value=Environment.TickCount64-_at<1500?_address:null;Clear();return value;}
    public void Dispose(){if(!_self.IsAllocated)return;ClearNative(_page,0);_self.Free();}

    internal static bool SafeAddress(string? source,out string address)
    {
        address="";
        if(source is null || source.Length>8192 || !Uri.TryCreate(source,UriKind.Absolute,out var url) ||
            url.Scheme is not ("http" or "https") || url.UserInfo.Length!=0 || url.Host.Length==0)return false;
        address=url.AbsoluteUri;return true;
    }

    private static readonly Dictionary<nint,TaskCompletionSource<string?>> Pending=[];
    private static nint _serial;
    private static readonly Kit.ScriptResult Complete=(value,error,info)=>{
        if(!Pending.Remove(info,out var completion))return;
        try {
            string? reply=error==0 && value!=0 && WKGetTypeID(value)==WKStringGetTypeID()?Kit.ReadString(value,8192):null;
            completion.TrySetResult(SafeAddress(reply,out var address)?address:null);
        } catch{completion.TrySetResult(null);}
    };
    internal static async Task<string?> Probe(nint page,double x,double y)
    {
        if(page==0 || !double.IsFinite(x+y) || x is <0 or >=1 || y is <0 or >=1)return null;
        string js=ProbeScript.Replace("__X__",x.ToString("R",CultureInfo.InvariantCulture))
            .Replace("__Y__",y.ToString("R",CultureInfo.InvariantCulture));
        nint script=Kit.WKStringCreateWithUTF8CString(js),token=++_serial;
        if(script==0)return null;
        var result=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);Pending.Add(token,result);
        try{Kit.CallScriptWithoutUserGesture(page,script,token,Complete);}
        catch{Pending.Remove(token);return null;}
        finally{Kit.Release(script);}
        try{return await result.Task.WaitAsync(TimeSpan.FromMilliseconds(500));}
        catch(TimeoutException){return null;}finally{Pending.Remove(token);}
    }

    private const string ProbeScript="""
        if (document.visibilityState !== "visible") return "";
        let doc=document,x=innerWidth*__X__,y=innerHeight*__Y__;
        for(let frames=0;frames<8;frames++){
            let node=doc.elementFromPoint(x,y);
            if(!node)return "";
            for(let i=0;i<8 && node.shadowRoot;i++){
                let next=node.shadowRoot.elementFromPoint(x,y);if(!next||next===node)break;node=next;
            }
            if(node.matches("iframe,frame")){
                try{
                    const r=node.getBoundingClientRect(),next=node.contentDocument;
                    if(!next)return "";
                    x-=r.left+node.clientLeft;y-=r.top+node.clientTop;doc=next;continue;
                }catch{return "";}
            }
            for(let i=0;i<128 && node;i++,node=node.parentElement||node.getRootNode().host){
                if(node.isContentEditable || node.matches("input,textarea,select,button"))return "";
                if(node.matches("a[href],area[href]")){
                    if(node.hasAttribute("download"))return "";
                    try{return new URL(node.getAttribute("href"),node.ownerDocument.baseURI).href;}catch{return "";}
                }
            }
            return "";
        }
        return "";
        """;

    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern void WKPageSetPageContextMenuClient(nint page,ref Client client);
    [DllImport(Dll,EntryPoint="WKPageSetPageContextMenuClient",CallingConvention=CallingConvention.Cdecl)] private static extern void ClearNative(nint page,nint client);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern nint WKHitTestResultCopyAbsoluteLinkURL(nint hit);
    [DllImport(Dll)] private static extern nuint WKGetTypeID(nint value);
    [DllImport(Dll)] private static extern nuint WKStringGetTypeID();
}

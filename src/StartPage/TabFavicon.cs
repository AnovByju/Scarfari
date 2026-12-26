using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class TabFavicon
{
    private const int Side=24;
    private const string Dll="WebKit2.dll";
    [DllImport(Dll)] private static extern nuint WKGetTypeID(nint value);
    [DllImport(Dll)] private static extern nuint WKStringGetTypeID();

    internal static string? Origin(string address)=>
        Uri.TryCreate(address,UriKind.Absolute,out var uri) && uri.Scheme is "http" or "https" &&
            uri.Host.Length!=0 && uri.UserInfo.Length==0 ? uri.GetLeftPart(UriPartial.Authority) : null;

    internal static bool IsYouTube(string? origin)=>
        Uri.TryCreate(origin,UriKind.Absolute,out var page) &&
        page.IdnHost is "www.youtube.com" or "youtube.com" or "m.youtube.com";

    // Use WebKit's own network stack and image decoder. Only same-origin
    // public icon bytes enter this request; omit credentials and referrers.
    private const string Script="""
        const origin=location.origin;
        if (!/^https?:$/.test(location.protocol)) return "";
        const candidates=[];
        for(const link of Array.from(document.querySelectorAll('link[rel~="icon" i]')).slice(0,12)){
            try{
                const url=new URL(link.href,document.baseURI);
                if(url.origin===origin && !url.username && !url.password && !candidates.includes(url.href))
                    candidates.push(url.href);
            }catch{}
        }
        const fallback=new URL('/favicon.ico',origin).href;
        if(!candidates.includes(fallback))candidates.push(fallback);
        for(const url of candidates.slice(0,3)){
            const controller=new AbortController();
            const timeout=setTimeout(()=>controller.abort(),1100);
            let objectUrl="", image=null;
            try{
                const res=await fetch(url,{mode:'same-origin',credentials:'omit',redirect:'error',
                    referrerPolicy:'no-referrer',signal:controller.signal});
                if(!res.ok || !res.body || Number(res.headers.get('content-length'))>65536)continue;
                const reader=res.body.getReader();
                let total=0;const chunks=[];
                while(true){
                    const part=await reader.read();
                    if(part.done)break;
                    total+=part.value.byteLength;
                    if(total>65536){controller.abort();break;}
                    chunks.push(part.value);
                }
                if(total<8 || total>65536)continue;
                const bytes=new Uint8Array(total);let at=0;
                for(const part of chunks){bytes.set(part,at);at+=part.byteLength;}
                const isPng=bytes[0]===137 && bytes[1]===80 && bytes[2]===78 && bytes[3]===71;
                const isIco=bytes[0]===0 && bytes[1]===0 && bytes[2]===1 && bytes[3]===0;
                if(!isPng && !isIco)continue;
                if(isPng){
                    if(total<24)continue;
                    const v=new DataView(bytes.buffer);
                    if(v.getUint32(16)<1 || v.getUint32(16)>256 || v.getUint32(20)<1 || v.getUint32(20)>256)continue;
                }else if(bytes[5]!==0 || bytes[4]>32)continue;
                const blob=new Blob([bytes],{type:isPng?'image/png':'image/x-icon'});
                try{image=await createImageBitmap(blob);}catch{
                    objectUrl=URL.createObjectURL(blob);
                    const element=new Image();
                    await new Promise((resolve,reject)=>{
                        element.onload=resolve;element.onerror=reject;
                        controller.signal.addEventListener('abort',reject,{once:true});
                        if(controller.signal.aborted){reject();return;}
                        element.src=objectUrl;
                    });
                    image=element;
                }
                const width=image.naturalWidth||image.width,height=image.naturalHeight||image.height;
                if(location.origin!==origin || width<1 || height<1 || width>256 || height>256)continue;
                const canvas=document.createElement('canvas');canvas.width=canvas.height=24;
                const ctx=canvas.getContext('2d');
                const scale=24/Math.max(width,height);
                ctx.drawImage(image,(24-width*scale)/2,(24-height*scale)/2,width*scale,height*scale);
                let out='';for(const b of ctx.getImageData(0,0,24,24).data)out+=String.fromCharCode(b);
                return btoa(out);
            }catch{}finally{
                clearTimeout(timeout);
                if(image && image.close)image.close();
                if(objectUrl)URL.revokeObjectURL(objectUrl);
            }
        }
        return "";
        """;

    private static readonly Dictionary<nint,(long Issue,Action<Bitmap?> Ready)> Pending=[];
    private static nint _next;
    private static readonly Kit.ScriptResult Callback=(value,error,id)=>{
        if(!Pending.Remove(id,out var request))return;
        Bitmap? result=null;
        try{
            if(error==0 && value!=0 && WKGetTypeID(value)==WKStringGetTypeID())
                result=DecodePixels(Kit.ReadString(value,9500));
            request.Ready(result);
        }catch { result?.Dispose(); }
    };

    internal static Bitmap? DecodePixels(string base64)
    {
        if(base64.Length!=Side*Side*4/3*4)return null;
        var bytes=new byte[Side*Side*4];
        if(!Convert.TryFromBase64String(base64,bytes,out int count) || count!=bytes.Length)return null;
        for(int i=0;i<bytes.Length;i+=4)(bytes[i],bytes[i+2])=(bytes[i+2],bytes[i]);
        var image=new Bitmap(Side,Side,PixelFormat.Format32bppArgb);
        try{
            var map=image.LockBits(new Rectangle(0,0,Side,Side),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try{for(int y=0;y<Side;y++)Marshal.Copy(bytes,y*Side*4,map.Scan0+y*map.Stride,Side*4);}
            finally{image.UnlockBits(map);}
            return image;
        }catch{image.Dispose();throw;}
    }

    internal static void Request(nint page,Action<Bitmap?> ready)
    {
        long now=Environment.TickCount64;
        foreach(var stale in Pending.Where(kv=>now-kv.Value.Issue>7000).Select(kv=>kv.Key).ToArray())Pending.Remove(stale);
        if(Pending.Count>=16)return;
        nint id=++_next;
        nint script=Kit.WKStringCreateWithUTF8CString(Script);
        Pending.Add(id,(now,ready));
        try{Kit.CallScriptWithoutUserGesture(page,script,id,Callback);}
        catch{Pending.Remove(id);}
        finally{Kit.Release(script);}
    }

    internal static bool Check()
    {
        var pixel=new byte[Side*Side*4];
        for(int i=0;i<pixel.Length;i+=4){pixel[i]=60;pixel[i+1]=172;pixel[i+2]=212;pixel[i+3]=255;}
        using var image=DecodePixels(Convert.ToBase64String(pixel));
        return image?.GetPixel(12,12).ToArgb()==Color.FromArgb(60,172,212).ToArgb() &&
            Origin("https://www.youtube.com/watch?v=x")=="https://www.youtube.com" &&
            Origin("https://a:b@example.org/")==null && Origin("file:///example")==null && DecodePixels("bad")==null &&
            IsYouTube(Origin("https://www.youtube.com/")) && !IsYouTube(Origin("https://www.youtube.com.example/"));
    }
}

internal sealed partial class Tab
{
    internal string? FaviconOrigin;
    internal int FaviconGeneration=-1;
}

internal sealed partial class Browser
{
    private long _faviconFixtureBegan;
    private void RefreshTabFavicon(Tab tab,string address,bool fixture=false)
    {
        var origin=TabFavicon.Origin(address);
        if(tab.Strip is null || tab.Strip.IsDisposed)return;
        bool brand=!tab.ShowsSharedStart && !tab.RendererStopped && !HasPrivateTab(tab) && TabFavicon.IsYouTube(origin);
        tab.Strip.SetYouTubeMark(brand);
        if(brand){
            if(tab.FaviconOrigin!=origin){
                tab.FaviconOrigin=origin;tab.FaviconGeneration=tab.ViewGeneration;tab.Strip.SetFavicon(null);
            }
            return;
        }
        if((tab.ShowsSharedStart || origin is null || tab.RendererStopped) && tab.FaviconOrigin is not null){
            tab.FaviconOrigin=null;tab.FaviconGeneration=-1;tab.Strip.SetFavicon(null);
        }
        if(tab.ShowsSharedStart || origin is null || tab.Page==0 || tab.RendererStopped ||
            !_preferences.JavaScriptEnabled || HasPrivateTab(tab) ||
            (!fixture && SystemInformation.HighContrast) || WKProgress(tab.Page)<.9)return;
        if(tab.FaviconOrigin==origin && tab.FaviconGeneration==tab.ViewGeneration)return;
        if(tab.FaviconOrigin!=origin)tab.Strip.SetFavicon(null);
        tab.FaviconOrigin=origin;tab.FaviconGeneration=tab.ViewGeneration;
        var page=tab.Page;var generation=tab.ViewGeneration;
        TabFavicon.Request(page,bitmap=>{
            if(bitmap is null)return;
            if(_closing || IsDisposed || !_items.Contains(tab) || tab.Page!=page || tab.ViewGeneration!=generation ||
                tab.FaviconOrigin!=origin || TabFavicon.Origin(Kit.ReadUrl(page))!=origin || HasPrivateTab(tab)){
                bitmap.Dispose();return;
            }
            if(_home.RememberSuggestionIcon(origin,bitmap)){
                _overviewHomePreview?.Dispose();_overviewHomePreview=null;
            }
            tab.Strip.SetFavicon(bitmap);
        });
    }
    private static double WKProgress(nint page)=>Kit.WKPageGetEstimatedProgress(page);

    private void CheckFaviconFixture(NavigationVisualCheck navigation,Tab tab)
    {
        string site=Environment.GetEnvironmentVariable("SCARFARI_QA_FAVICONS")??"1";
        string target=site switch {
            "youtube"=>"https://www.youtube.com/",
            "wikipedia"=>"https://en.wikipedia.org/wiki/Main_Page",
            _=>navigation.FaviconFixtureAddress
        };
        if(_faviconFixtureBegan==0){
            _faviconFixtureBegan=Environment.TickCount64;
            NavigateTab(tab,target);
            return;
        }
        string address=DisplayedAddress(tab);
        bool onSite=TabFavicon.Origin(address)==TabFavicon.Origin(target);
        if(onSite)RefreshTabFavicon(tab,address,fixture:true);
        bool shown=site=="youtube"
            ? tab.Strip.ShowsYouTubeMark && tab.Page!=0 && WKProgress(tab.Page)>=.9
            : tab.Strip.FaviconCenterForFixture is {} pixel &&
              (site!="1" || pixel.ToArgb()==Color.FromArgb(31,151,224).ToArgb());
        if(onSite && shown && TabFavicon.Check()){
            FinishSmoke(site=="1"?"PASS: WebKit decoded the same-site PNG into the actual tab icon; origin and pixel bounds verified.":
                site=="youtube"?"PASS: The public YouTube page shows its play badge in an isolated Scarfari tab.":
                $"PASS: The public {site} page supplied a favicon to its Scarfari tab in an isolated browser session.",0);
            return;
        }
        if(Environment.TickCount64-_faviconFixtureBegan>(site=="1"?9000:18000))
            FinishSmoke($"FAIL: {site} did not supply a same-site favicon to the tab.",1);
    }
}

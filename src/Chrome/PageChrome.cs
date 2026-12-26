using System.Globalization;
using System.Runtime.InteropServices;

internal readonly record struct ChromePalette(Color Frame, Color Face, Color Ink, Color Muted, bool Light)
{
    internal static ChromePalette Default => From(null);
    internal static ChromePalette Home => From(Color.FromArgb(203,221,214));
    internal static ChromePalette From(Color? page)
    {
        if (SystemInformation.HighContrast)
            return new(SystemColors.Window,SystemColors.Window,SystemColors.WindowText,SystemColors.GrayText,false);
        if (page is not { } color)
            return new(Color.FromArgb(24,25,27),Color.FromArgb(52,54,56),Color.FromArgb(238,243,251),Color.FromArgb(136,147,163),false);
        bool bright = .2126*color.R + .7152*color.G + .0722*color.B > 152;
        bool light = bright;
        var frame = Mix(light ? Color.FromArgb(218,223,229) : Color.FromArgb(25,29,35),color,light ? .66f : bright ? .19f : .62f);
        // Bias the control surfaces towards a contrast-safe color, even on saturated sites.
        var face = Mix(frame, light ? Color.White : Color.FromArgb(68,75,88),light ? .49f : .52f);
        return new(frame, face, light ? Color.FromArgb(25,34,45) : Color.FromArgb(245,248,252),
            light ? Color.FromArgb(71,81,96) : Color.FromArgb(171,184,203),light);
    }
    internal static ChromePalette Window(Color? sample, bool website, bool matchEdge, string appearance, int tint)
    {
        if (SystemInformation.HighContrast) return Default;
        var natural = (website || matchEdge) && sample is { } edge ? Matching(edge) : From(sample);
        var neutralLight = new ChromePalette(Color.FromArgb(232,235,240),Color.FromArgb(250,251,253),
            Color.FromArgb(25,34,45),Color.FromArgb(71,81,96),true);
        var mode = appearance == "Light" ? true : appearance == "Dark" ? false : natural.Light;
        var neutral = mode ? neutralLight : Default;
        if (mode != natural.Light) {
            // Borrow hue, not the opposite theme's luminance.
            var hue = sample ?? neutral.Frame;
            natural = neutral with { Frame=Mix(neutral.Frame,hue,mode ? .18f : .12f),
                Face=Mix(neutral.Face,hue,mode ? .14f : .12f) };
        }
        float strength=Math.Clamp(tint,0,100)/100f;
        return natural with { Frame=Mix(neutral.Frame,natural.Frame,strength),
            Face=Mix(neutral.Face,natural.Face,strength) };
    }

    internal static ChromePalette Matching(Color color)
    {
        // An edge sample is used without the normal neutral mix at 100% tint.
        // Compare actual relative luminance rather than assuming mid-gray
        // always works with white icons and tab labels.
        static double Linear(byte channel) {
            double c=channel/255.0;
            return c<=.04045 ? c/12.92 : Math.Pow((c+.055)/1.055,2.4);
        }
        double luminance=.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
        var contrast=From(luminance >= .179 ? Color.White : Color.Black);
        if (luminance is > .13 and < .26 && !SystemInformation.HighContrast) {
            var ink=contrast.Light ? Color.Black : Color.White;
            contrast=contrast with { Ink=ink,Muted=ink };
        }
        return SystemInformation.HighContrast ? contrast : contrast with { Frame=color,
            Face=Mix(color,contrast.Light ? Color.White : Color.FromArgb(68,75,88),.43f) };
    }
    internal static Color Mix(Color a, Color b,float t) => Color.FromArgb(
        (int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
}

internal static class PageChrome
{
    [DllImport("WebKit2.dll")] private static extern nuint WKGetTypeID(IntPtr value);
    [DllImport("WebKit2.dll")] private static extern nuint WKStringGetTypeID();
    private static readonly Dictionary<nint,Action<string>> Pending = [];
    private static nint _serial;
    private static readonly Kit.ScriptResult Completed = (value, error, info) => {
        if (!Pending.Remove(info, out var callback)) return;
        try {
            callback(error == IntPtr.Zero && value != IntPtr.Zero && WKGetTypeID(value) == WKStringGetTypeID()
                ? Kit.ReadString(value, 16384) : "");
        } catch (Exception) {
            // Never allow a stale or malformed page result to cross the native callback.
        }
    };
    internal static nint Sample(IntPtr page, Action<string> callback) => Read(page,SampleScript,callback);
    internal static nint ReadFullscreenCursor(IntPtr page,bool hidden,Action<string> callback) => Read(page,$$"""
        const f=document.fullscreenElement||document.webkitFullscreenElement;
        if(!f || !document.hasFocus())return '0';
        const attr='data-scarfari-fullscreen-cursor-idle';
        const state=()=>document.hasFocus() && f.hasAttribute(attr) ? '1' : '0';
        if(state()!=='{{(hidden ? "1" : "0")}}')return state();
        // Wait for a transition instead of polling the renderer during playback.
        return await new Promise(resolve=>{
            function done(){observer.disconnect();clearTimeout(timeout);resolve(state());}
            const observer=new MutationObserver(done);
            observer.observe(f,{attributes:true,attributeFilter:[attr]});
            const timeout=setTimeout(done,5000);
        });
        """,callback);
    private static nint Read(IntPtr page,string script,Action<string> callback)
    {
        nint id = ++_serial;
        Pending.Add(id, callback);
        try { Evaluate(page, script, id, Completed); }
        catch { Pending.Remove(id); throw; }
        return id;
    }
    internal static void ReadPopupViewport(IntPtr page,Action<string> callback)
    {
        nint id=++_serial;
        Pending.Add(id,callback);
        try { Evaluate(page,PopupViewportScript,id,Completed); }
        catch { Pending.Remove(id); callback(""); }
    }
    private const string PopupViewportScript = """
        if(document.hidden || innerWidth<32 || innerHeight<32 || !document.body) return "";
        const vv=window.visualViewport;
        const data=[location.href,innerWidth,innerHeight,scrollX,scrollY,devicePixelRatio,
                    vv?.pageLeft,vv?.pageTop,vv?.width,vv?.height,vv?.scale];
        const frames=[...document.querySelectorAll('iframe,frame')];
        if(frames.length>16 || frames.some(frame=>{
            const r=frame.getBoundingClientRect();
            return Math.min(r.right,innerWidth)-Math.max(r.left,0)>=32 &&
                   Math.min(r.bottom,innerHeight)-Math.max(r.top,0)>=32;
        })) return "";
        for(const y of [.08,.25,.5,.75,.92]) for(const x of [.07,.28,.5,.72,.93]) {
            let n=document.elementFromPoint(innerWidth*x,innerHeight*y), seen=0;
            for(;n && seen<8;n=n.parentElement,seen++){
                if(n.clientHeight>0 && n.clientWidth>0 &&
                    (n.scrollHeight>n.clientHeight+1 || n.scrollWidth>n.clientWidth+1))
                    data.push(seen,n.scrollLeft,n.scrollTop);
            }
            data.push('|');
        }
        return JSON.stringify(data);
        """;
    internal static void Cancel(nint id) => Pending.Remove(id);
    internal static void SetWallpaperOffset(IntPtr page, int cssPixels) =>
        Evaluate(page, $"if (document.getElementById('wallpaper-style')) document.documentElement.style.setProperty('--underlay-top','{cssPixels}px');", 0, null);
    private static void Evaluate(IntPtr page, string script, nint id, Kit.ScriptResult? callback)
    {
        var handle = Kit.WKStringCreateWithUTF8CString(script);
        try { Kit.CallScriptWithoutUserGesture(page,handle,id,callback); }
        finally { Kit.Release(handle); }
    }

    private const string SwatchMarker = "\ncols:";
    private const string EdgeMarker = "\ntop:";

    internal static Color? ParseTopEdge(string value,string address)
    {
        int at=value.LastIndexOf(EdgeMarker,StringComparison.Ordinal);
        int start=at+EdgeMarker.Length;
        if(at<0 || value.Length<start+6 || (value.Length>start+6 && value[start+6]!='\n') ||
            Parse(value,address) is null ||
            !int.TryParse(value.AsSpan(start,6),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int rgb))return null;
        return Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);
    }
    internal static Color[]? ParsePageSwatches(string value,string address)
    {
        int at=value.LastIndexOf(SwatchMarker,StringComparison.Ordinal);
        if(at<0 || value.Length-at-SwatchMarker.Length!=90 || Parse(value,address) is null) return null;
        var samples=new Color[15];
        for(int i=0;i<samples.Length;i++){
            if(!int.TryParse(value.AsSpan(at+SwatchMarker.Length+i*6,6),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int rgb))return null;
            samples[i]=Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);
        }
        return samples;
    }
    internal static Color? Parse(string value, string address)
    {
        int swatches=value.LastIndexOf(SwatchMarker,StringComparison.Ordinal);
        if(swatches>=0)value=value[..swatches];
        int top=value.LastIndexOf(EdgeMarker,StringComparison.Ordinal);
        if(top>=0)value=value[..top];
        int split = value.LastIndexOf('\n');
        if (split < 0 || value.Length-split != 7 ||
            !Uri.TryCreate(address,UriKind.Absolute,out var expected) ||
            !Uri.TryCreate(value[..split],UriKind.Absolute,out var actual) || expected.AbsoluteUri != actual.AbsoluteUri ||
            !int.TryParse(value.AsSpan(split+1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,out int rgb)) return null;
        return Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);
    }
    private const string SampleScript = """
        if (!document.documentElement || !document.body) return "";
        const named = {black:'000000',white:'ffffff',red:'ff0000',blue:'0000ff',green:'008000',
            navy:'000080',silver:'c0c0c0',gray:'808080',grey:'808080',rebeccapurple:'663399'};
        const rgb = (c, minAlpha=.82) => {
            if (typeof c !== 'string' || c.length > 128) return null;
            c = c.trim().toLowerCase();
            if (Object.hasOwn(named,c)) return named[c];
            const hex = c.match(/^#([0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$/)?.[1];
            if (hex) {
                const expanded = hex.length <= 4 ? Array.from(hex,x=>x+x).join('') : hex;
                return expanded.length === 6 || parseInt(expanded.slice(6),16)/255>=minAlpha ? expanded.slice(0,6) : null;
            }
            const m = c.match(/^rgba?\(\s*(\d+(?:\.\d+)?%?)[,\s]+(\d+(?:\.\d+)?%?)[,\s]+(\d+(?:\.\d+)?%?)(?:\s*(?:,|\/)\s*(\d*\.?\d+%?))?\s*\)$/);
            if (!m || (m[4] && parseFloat(m[4])/(m[4].endsWith('%')?100:1) < minAlpha)) return null;
            return m.slice(1,4).map(x=>Math.round(Math.min(255,parseFloat(x)*(x.endsWith('%')?255/100:1))).toString(16).padStart(2,'0')).join('');
        };
        // Cache a small, color-only map. No screen pixels or page content.
        const authoredBody = rgb(getComputedStyle(document.body).backgroundColor) ||
                             rgb(getComputedStyle(document.documentElement).backgroundColor);
        const body = authoredBody || "ffffff";
        const pack = (tint,top=authoredBody) => {
            const head=location.href+'\n'+tint+(top ? '\ntop:'+top : '');
            if (innerWidth<20 || innerHeight<20) return head;
            let colors='';
            for (const y of [.04,.30,.68]) for (const x of [.08,.29,.5,.71,.92]) {
                let node=document.elementFromPoint(innerWidth*x,innerHeight*y), shade=null;
                for(let depth=0;node && depth<5 && !shade;depth++,node=node.parentElement)
                    shade=rgb(getComputedStyle(node).backgroundColor);
                colors+=shade || body;
            }
            return head+'\ncols:'+colors;
        };
        const viewportWidth = innerWidth;
        // Some sites paint the navigation material on a full-size pseudo layer.
        const bandColor = node => {
            const style=getComputedStyle(node);
            if (style.visibility!=="visible" || Number(style.opacity)<.75) return null;
            for (const pseudo of ["::after","::before"]) {
                const layer=getComputedStyle(node,pseudo);
                if (layer.content!=="none" && layer.content!=="normal" &&
                    (layer.position==="absolute" || layer.position==="fixed") &&
                    parseFloat(layer.width)>=viewportWidth*.70 && parseFloat(layer.height)>=19 &&
                    Math.abs(parseFloat(layer.top)||0)<=5 && Number(layer.opacity)>=.55) {
                    const color=rgb(layer.backgroundColor,.55);
                    if (color) return color;
                }
            }
            return rgb(style.backgroundColor,.55);
        };
        // Prefer a repeated visible color near the very top. A fixed, mostly
        // opaque navigation layer is useful even when its CSS alpha is .8.
        if (viewportWidth >= 100 && innerHeight >= 28) {
            const top = [];
            for (const x of [.08,.29,.5,.71,.92]) {
                let node = document.elementFromPoint(viewportWidth*x,9);
                for (let depth=0; node && depth<6 && node!==document.body && node!==document.documentElement;
                     depth++,node=node.parentElement) {
                    const r=node.getBoundingClientRect();
                    const color=r.top>=-4 && r.top<=9 && r.width>=viewportWidth*.70 && r.height>=19 &&
                                r.height<=160 && bandColor(node);
                    if (color) { top.push(color); break; }
                }
            }
            const common=top.find(color=>top.filter(item=>item===color).length>=3);
            if (common) return pack(common,common);
        }
        const nodes = [...document.querySelectorAll('header,nav,[role="banner"],[role="navigation"]')].slice(0,20);
        const wideHeader = nodes.find(n => {
            const r = n.getBoundingClientRect();
            return r.top >= -3 && r.top <= 12 && r.width >= viewportWidth*.70 && r.height >= 20 && r.height <= 160 && bandColor(n);
        });
        if (wideHeader) {const edge=bandColor(wideHeader);return pack(edge,edge);}
        for (const tag of document.querySelectorAll('meta[name="theme-color" i]')) {
            try {
                if (tag.media && !matchMedia(tag.media).matches) continue;
                const pick = rgb(tag.content);
                if (pick) return pack(pick);
            } catch {}
        }
        return pack(body);
        """;
}

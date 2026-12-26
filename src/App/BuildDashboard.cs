using System.Drawing.Drawing2D;
using System.Text.Json;

internal sealed partial class Browser
{
    private static readonly HttpClient DashboardClient = new(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false, CheckCertificateRevocationList=true })
    {
        Timeout=TimeSpan.FromSeconds(2), MaxResponseContentBufferSize=65536
    };

    internal void EnableBuildDashboard(Uri dashboard)
    {
        Text="Scarfari · Build Progress";
        var endpoint=new Uri(dashboard,"api/progress");
        var display=new DashboardProgressSurface { Dock=DockStyle.Fill };
        var timer=new System.Windows.Forms.Timer { Interval=1000 };
        bool reading=false, first=true;
        Shown+=(_,_)=>{
            _area.Controls.Add(display);
            display.BringToFront();
            timer.Start();
        };
        timer.Tick+=async (_,_)=>{
            if(reading || IsDisposed || Disposing || WindowState==FormWindowState.Minimized)return;
            if(DisplayedTab is not { } tab || tab.Page==IntPtr.Zero) return;
            string address=Kit.ReadUrl(tab.Page);
            if(address.Length!=0 && !string.Equals(address,dashboard.AbsoluteUri,StringComparison.Ordinal)){
                timer.Stop(); display.Dispose(); tab.SetPresented(true); return;
            }
            // Keep the native dashboard on top of the web child in this one dedicated preview.
            if(first){tab.SetPresented(false);first=false;}
            display.BringToFront();
            reading=true;
            try {
                using var response=await DashboardClient.GetAsync(endpoint);
                response.EnsureSuccessStatusCode();
                using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if(!IsDisposed && !Disposing && !display.IsDisposed) {
                    display.UpdateSnapshot(doc.RootElement);
                    Text="Scarfari · Build Progress | Read "+DateTime.Now.ToString("HH:mm:ss");
                }
            } catch(Exception e) when(e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) {
                if(!display.IsDisposed) display.MarkOffline();
            } finally {reading=false;}
        };
        FormClosed+=(_,_)=>timer.Dispose();
    }

    internal static Uri? DashboardAddress(string[] args)
    {
        if(args.Length!=2 || args[0]!="--build-dashboard" ||
           !Uri.TryCreate(args[1],UriKind.Absolute,out var uri) || uri.Scheme!="http" ||
           uri.Host!="127.0.0.1" || uri.IsDefaultPort || uri.AbsolutePath!="/" ||
           uri.Query.Length!=0 || uri.Fragment.Length!=0 || uri.UserInfo.Length!=0) return null;
        return uri;
    }
}

internal sealed class DashboardProgressSurface : Control
{
    private sealed record Status(string Label,string Detail,int? Percent);
    private readonly Queue<(DateTime Time,string Label,string Detail)> _events=new();
    private readonly Queue<(DateTime Time,int Percent)> _samples=new();
    private Status[] _status=[new("Checking","Waiting for local logs.",null),new("Checking","Waiting for local logs.",null),new("Pending","Waiting for the engine build.",null)];
    private readonly double[] _painted=[0,0,0];
    private string[] _log=[];
    private DateTime? _lastRead;
    private bool _offline;
    private static readonly string[] Sections=["DEPENDENCIES","WEBKIT ENGINE","PLAYBACK TESTS"];

    internal DashboardProgressSurface()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        AccessibleName="Scarfari build terminal";
        var animator=new System.Windows.Forms.Timer { Interval=90 };
        animator.Tick+=(_,_)=>{
            if(!Visible||!SystemInformation.IsMenuAnimationEnabled)return;
            for(int i=0;i<3;i++) {
                double goal=_status[i].Percent??0;
                _painted[i]=Math.Abs(goal-_painted[i])<0.15?goal:_painted[i]+(goal-_painted[i])*.25;
            }
            Invalidate();
        };
        animator.Start();
        Disposed+=(_,_)=>animator.Dispose();
    }
    private static Status Read(JsonElement row) => new(row.GetProperty("label").GetString()??"",
        row.GetProperty("detail").GetString()??"",
        row.TryGetProperty("percent",out var n)&&n.TryGetInt32(out int p)?Math.Clamp(p,0,100):null);
    internal void UpdateSnapshot(JsonElement root)
    {
        var next=new[]{Read(root.GetProperty("deps")),Read(root.GetProperty("engine")),Read(root.GetProperty("tests"))};
        var now=DateTime.Now;
        _log=root.TryGetProperty("log",out var logs) && logs.ValueKind==JsonValueKind.Array ? logs.EnumerateArray().Where(x=>x.ValueKind==JsonValueKind.String).Select(x=>x.GetString()??"").TakeLast(5).ToArray() : [];
        for(int i=0;i<3;i++) if(_lastRead is null||_status[i]!=next[i]){
            _events.Enqueue((now,Sections[i],next[i].Label));
            while(_events.Count>12)_events.Dequeue();
        }
        if(next[1].Percent is int p && p>0 && p<100 && next[1].Label.Contains('/')){

            if(_samples.Count>0&&p<_samples.Last().Percent)_samples.Clear();
            if(_samples.Count==0||_samples.Last().Percent!=p)_samples.Enqueue((now,p));
            while(_samples.Count>6)_samples.Dequeue();
        }else if(next[1].Percent is null or 0 or 100)_samples.Clear();
        _status=next;_lastRead=now;_offline=false;
        AccessibleDescription=string.Join(". ",next.Select((s,i)=>Sections[i]+": "+s.Label))+". "+Eta();
        Invalidate();
    }
    internal void MarkOffline(){if(_offline)return;_offline=true;Invalidate();}
    private string Eta()
    {
        var engine=_status[1];
        if(_offline)return "ETA paused while reconnecting.";
        if(engine.Percent==100)return "Engine complete.";
        if(engine.Percent==0)return "ETA unavailable · engine compilation not started.";
        if(_samples.Count<3)return "ETA pending · waiting for more completed build steps.";
        var (start,a)=_samples.Peek();var (end,b)=_samples.Last();
        double observed=(end-start).TotalSeconds;
        if(b<=a||observed<3||(DateTime.Now-end).TotalSeconds>Math.Max(30,2*observed))
            return "ETA pending · build rate is not stable.";
        double minutes=Math.Ceiling((100-b)*observed/(b-a)/60);
        return minutes>=60?$"ETA ~{minutes/60:0.0} h · estimate from recent build steps.":$"ETA ~{Math.Max(1,minutes):0} min · estimate from recent build steps.";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(SystemInformation.HighContrast?SystemColors.Window:Color.FromArgb(14,20,23));
        float scale=DeviceDpi/96f;g.ScaleTransform(scale,scale);
        var w=ClientSize.Width/scale;var h=ClientSize.Height/scale;
        if(w<70||h<55)return;
        bool hc=SystemInformation.HighContrast;
        var fg=hc?SystemColors.WindowText:Color.FromArgb(232,243,239);
        var dim=hc?SystemColors.WindowText:Color.FromArgb(159,181,177);
        var green=hc?SystemColors.Highlight:Color.FromArgb(117,235,173);
        var muted=hc?SystemColors.ControlDark:Color.FromArgb(44,58,61);
        var gold=hc?SystemColors.WindowText:Color.FromArgb(255,202,128);
        using var font=new Font("Consolas",w<480?9f:10.5f,FontStyle.Regular);
        using var bold=new Font(font,FontStyle.Bold);
        using var txt=new SolidBrush(fg);using var subtle=new SolidBrush(dim);
        using var success=new SolidBrush(green);using var warn=new SolidBrush(gold);
        using var faint=new SolidBrush(muted);
        using var clip=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
        const float x=23;float width=w-2*x,y=20;
        void Line(string t, Brush brush,Font? f=null) {
            if(y+16>h)return;
            g.DrawString(t,f??font,brush,new RectangleF(x,y,width,22),clip);y+=22;
        }
        Line("scarfari@windows:~$ watch native-webkit",success,bold);
        Line(_offline?"[offline] Retrying local build service…":_lastRead is null?"[connecting] Local build logs":"[live] Local build logs  /  1 second",_offline?warn:subtle);
        y+=7;
        for(int i=0;i<3;i++){
            var state=_status[i];
            Line($"{Sections[i],-14} {state.Label}",state.Percent==100?success:txt,bold);
            if(state.Percent.HasValue && y+7<h){
                float track=Math.Min(440,width);
                g.FillRectangle(faint,x+2,y+2,track,6);
                double p=SystemInformation.IsMenuAnimationEnabled?_painted[i]:state.Percent.Value;
                if(p>0)g.FillRectangle(success,x+2,y+2,(float)(track*p/100),6);y+=13;
            }
            Line(state.Detail,subtle);y+=8;
        }
        var spin=SystemInformation.IsMenuAnimationEnabled?"|/-\\"[(DateTime.UtcNow.Millisecond/125)%4].ToString():">";
        Line(spin+"  "+Eta(),warn);
        if(h-y>98){
            Line("BUILD LOG · latest lines",success,bold);
            int count=Math.Clamp((int)(h-y-35)/22,0,5);
            if(count>0 && _log.Length>0)foreach(var row in _log.TakeLast(count))Line(row,subtle);
            else if(count>0)foreach(var item in _events.TakeLast(count))
                Line($"[{item.Time:HH:mm:ss}] {item.Label,-14} {item.Detail}",subtle);
        }
        if(h-y>26){
            var stamp=_lastRead?.ToString("HH:mm:ss")??"--:--:--";
            bool cursor=!SystemInformation.IsMenuAnimationEnabled||DateTime.UtcNow.Millisecond<530;
            Line($"Last read {stamp}  {(cursor?"▌":" ")}",subtle);
        }
    }
}

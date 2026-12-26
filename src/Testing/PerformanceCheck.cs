using System.Diagnostics;
using System.Runtime.InteropServices;

internal sealed class PerformanceCheck
{
    private int _phase, _cycle;
    internal bool AllowStartPageSleep => _phase >= 6;
    private DateTime _at = DateTime.UtcNow.AddSeconds(1);
    private readonly List<string> _log = [];
    private static readonly DateTime Deadline = DateTime.UtcNow.AddSeconds(55);
    private const string MediaProbe = """
        <!doctype html><title>probe starting</title><script>
        const video = document.createElement('video');
        const types = [
          'video/mp4; codecs="avc1.640028"',
          'video/webm; codecs="vp09.00.10.08"',
          'video/mp4; codecs="av01.0.05M.08"'
        ];
        document.title = 'media|' + typeof MediaSource + '|' +
            types.map(t => video.canPlayType(t) || 'no').join(',') + '|' +
            types.map(t => typeof MediaSource === 'function' && MediaSource.isTypeSupported(t)).join(',');
        </script>
        """;
    internal (string Text, int Code)? Tick(Tab tab, Action reset, Action grow, Action trim, Action addEmpty, Func<int> dormant, Action wake)
    {
        if (DateTime.UtcNow > Deadline) return (string.Join("\n",_log) + "\nFAIL: probe timed out",1);
        if (DateTime.UtcNow < _at) return null;
        switch(_phase) {
            case 0: tab.LoadHtml(MediaProbe); _phase++; break;
            case 1:
                var title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
                if (!title.StartsWith("media|")) break;
                _log.Add(title);
                reset();
                _at=DateTime.UtcNow.AddMilliseconds(700); _phase++;
                break;
            case 2:
                _log.Add("idle " + Memory());
                grow();
                _at=DateTime.UtcNow.AddMilliseconds(2100); _phase++;
                break;
            case 3:
                _log.Add("open " + Memory());
                trim();
                _at=DateTime.UtcNow.AddMilliseconds(2800); _phase++;
                break;
            case 4:
                _log.Add("closed " + Memory());
                if (++_cycle < 3) { _phase=2; break; }
                addEmpty();
                _at=DateTime.UtcNow.AddMilliseconds(3700);
                _phase=5;
                break;
            case 5:
                _log.Add("empty tabs before sleep: " + Memory());
                _phase=6;
                _at=DateTime.UtcNow.AddMilliseconds(4000);
                break;
            case 6:
                int count=dormant();
                _log.Add($"empty tabs after sleep: {Memory()}; {count} dormant");
                if (count != 6) return (string.Join("\n",_log),1);
                wake();
                _phase=7;
                _at=DateTime.UtcNow.AddMilliseconds(500);
                break;
            case 7:
                if (tab.Page == IntPtr.Zero || Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page)) != "Start Page") break;
                _log.Add("Dormant Start Page reopened successfully.");
                return (string.Join("\n",_log),0);
        }
        return null;
    }

    internal const string TabProbe = """
        <!doctype html><meta charset=utf-8><title>Allocation fixture</title><script>
        globalThis.fixture = new Uint8Array(16*1024*1024);
        globalThis.fixture.fill(42);
        </script>
        """;
    internal static double LastSampleMiB { get; private set; }
    [DllImport("psapi.dll")]
    private static extern bool GetProcessMemoryInfo(IntPtr process,[Out] long[] data,int size);
    [DllImport("kernel32.dll")]
    static extern nuint VirtualQueryEx(IntPtr process,nuint address,[Out] ulong[] info,nuint size);
    static string Regions(Process proc){
        var info=new ulong[6];var sizes=new Dictionary<ulong,ulong>();
        nuint cursor=0;
        while(VirtualQueryEx(proc.Handle,cursor,info,48)!=0 && info[3]>0){
            cursor=(nuint)(info[0]+info[3]);
            if((uint)info[4]==4096 && (uint)info[5]==0x20000)
                sizes[info[1]]=sizes.GetValueOrDefault(info[1])+info[3];
        }
        return string.Join(",",sizes.Values.OrderDescending().Take(16).Select(v=>(v/1048576d).ToString("F2")));
    }
    internal static string Memory()
    {
        var entries=new List<(uint Id,uint Parent)>();
        var snapshot=CreateToolhelp32Snapshot(2,0);
        if(snapshot!=new IntPtr(-1)) {
            try {
                var entry=new Entry { Size=(uint)Marshal.SizeOf<Entry>() };
                if(Process32FirstW(snapshot,ref entry))
                    do { entries.Add((entry.Id,entry.Parent)); } while(Process32NextW(snapshot,ref entry));
            } finally { CloseHandle(snapshot); }
        }
        var ours=new HashSet<uint>{(uint)Environment.ProcessId};
        while(entries.Where(e=>ours.Contains(e.Parent)).Select(e=>e.Id).ToArray().Count(ours.Add)>0) { }
        long memory=0;
        var detail=new List<string>();
        long rss=0,priv=0;
        foreach(uint id in ours)
            try { using var proc=Process.GetProcessById((int)id); if(proc.ProcessName is not ("Scarfari" or "WebKitWebProcess" or "WebKitNetworkProcess" or "WebKitGPUProcess"))continue;
                                if(proc.StartTime<Process.GetCurrentProcess().StartTime)continue;
                // Limit the counters to the tested executable directory as
                // well as ancestry, excluding other browser instances and console hosts.
                var binary=proc.MainModule?.FileName;
                if(binary is null || !string.Equals(Path.GetDirectoryName(binary),AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase))continue;
                var data=new long[12];
                if(!GetProcessMemoryInfo(proc.Handle,data,96) || data[9]<=0) throw new Exception("Memory counters unavailable");
                memory+=data[9];rss+=data[2];priv+=data[10];
                detail.Add($"{proc.ProcessName} {id} private={data[9]/1048576d:F2} resident={data[2]/1048576d:F2} privateResident={data[10]/1048576d:F2} threads={proc.Threads.Count} {(proc.ProcessName=="WebKitWebProcess" && ours.Count<10?Regions(proc):"")}");
             } catch(ArgumentException) { } catch(InvalidOperationException) { } catch(System.ComponentModel.Win32Exception) { }
        LastSampleMiB = memory / (1024.0*1024);
        return $"{LastSampleMiB:F1} MiB private; {detail.Count} processes; resident={rss/1048576d:F2} privateResident={priv/1048576d:F2} MiB"+Environment.NewLine+string.Join(Environment.NewLine,detail);
    }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    private struct Entry {
        public uint Size, Usage, Id; public UIntPtr Heap; public uint Module, Threads, Parent; public int Priority; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string Name;
    }
    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint process);
    [DllImport("kernel32.dll")] private static extern bool Process32FirstW(IntPtr snapshot,ref Entry entry);
    [DllImport("kernel32.dll")] private static extern bool Process32NextW(IntPtr snapshot,ref Entry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}

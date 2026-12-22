using System.Diagnostics;
using System.Globalization;
using System.Reflection;

internal static class CrashDiagnostics
{
    internal enum Area { Startup, Browser, Runtime, VideoRenderer, WebContent }
    private const int KeepReports = 10;
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private static readonly object Gate = new();
    private static readonly Assembly AppAssembly = typeof(CrashDiagnostics).Assembly;
    private static string _folder = "";
    internal static bool Enabled { get; set; }

    internal static void Initialize(bool enabled, string? fixtureFolder = null)
    {
        _folder = fixtureFolder ?? Path.Combine(BrowserPreferences.DataFolder, "Crash Reports");
        Enabled = enabled;
        lock (Gate) Try(() => { Prune(); });
    }

    internal static void Record(Area area, Exception? error = null, int? rendererKind = null)
    {
        lock (Gate) {
            if (!Enabled) return;
            Try(() => {
                var version = AppAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? AppAssembly.GetName().Version?.ToString() ?? "unknown";
                var lines = new List<string> {
                    "Scarfari crash report (local only)",
                    "UTC: " + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    "Build: " + version,
                    "Component: " + area
                };
                if (rendererKind.HasValue)
                    lines.Add("Renderer failure kind: " + rendererKind.Value.ToString(CultureInfo.InvariantCulture));
                if (error is not null) {
                    // Do not serialize exceptions, messages, Data, object names, or file/line information.
                    lines.Add("Exception: " + ExceptionCategory(error));
                    lines.Add("Code: 0x" + error.HResult.ToString("X8", CultureInfo.InvariantCulture));
                    foreach (var frame in new StackTrace(error, false).GetFrames()) {
                        var method = frame.GetMethod();
                        if (method?.DeclaringType is not { } owner || owner.Assembly != AppAssembly) continue;
                        lines.Add("    at " + owner.Name + "." + method.Name);
                        if (lines.Count >= 24) break;
                    }
                }
                Directory.CreateDirectory(_folder);
                // Unique files avoid truncation when separate Scarfari instances report at once.
                var report = Path.Combine(_folder, "crash-" + Guid.NewGuid().ToString("N") + ".txt");
                using (var stream = new FileStream(report, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(stream)) {
                    foreach (var line in lines) writer.WriteLine(line);
                    writer.Flush();
                    stream.Flush(flushToDisk: true);
                }
                Prune();
            });
        }
    }

    private static string ExceptionCategory(Exception error) => error switch {
        ObjectDisposedException => nameof(ObjectDisposedException),
        InvalidOperationException => nameof(InvalidOperationException),
        NullReferenceException => nameof(NullReferenceException),
        ArgumentException => nameof(ArgumentException),
        OutOfMemoryException => nameof(OutOfMemoryException),
        DllNotFoundException => nameof(DllNotFoundException),
        EntryPointNotFoundException => nameof(EntryPointNotFoundException),
        System.Runtime.InteropServices.COMException => "COMException",
        System.Runtime.InteropServices.SEHException => "SEHException",
        UnauthorizedAccessException => nameof(UnauthorizedAccessException),
        IOException => nameof(IOException),
        _ => "Other managed exception"
    };

    private static FileInfo[] Reports() => Directory.Exists(_folder)
        ? new DirectoryInfo(_folder).GetFiles("crash-*.txt").Where(file =>
            file.Name.Length == 42 && Guid.TryParseExact(file.Name[6..38], "N", out _) &&
            (file.Attributes & FileAttributes.ReparsePoint) == 0)
          .OrderByDescending(file => file.LastWriteTimeUtc).ToArray()
        : [];

    private static void Prune()
    {
        DateTime earliest = DateTime.UtcNow - Retention;
        int retained = 0;
        foreach (var file in Reports())
            if (file.LastWriteTimeUtc < earliest || ++retained > KeepReports) Try(file.Delete);
    }

    internal static string? Latest()
    {
        string? report = null;
        lock (Gate) Try(() => {
            Prune();
            var first = Reports().FirstOrDefault();
            if (first is { Length: > 0 and <= 16384 })
                report = File.ReadAllText(first.FullName);
        });
        return report;
    }

    internal static bool Clear()
    {
        lock (Gate) {
            bool cleared = false;
            Try(() => {
                foreach (var report in Reports()) Try(report.Delete);
                cleared = Reports().Length == 0;
            });
            return cleared;
        }
    }

    // A failed diagnostic write must never interrupt browsing or mask the original error.
    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception) { }
    }
}

internal static class CrashDiagnosticsFixture
{
    internal static void Run(string result)
    {
        string folder=result + ".reports";
        CrashDiagnostics.Initialize(true,folder);
        if(!CrashDiagnostics.Clear()) throw new Exception("Cannot reset test report folder.");
        CrashDiagnostics.Enabled=false;
        CrashDiagnostics.Record(CrashDiagnostics.Area.Browser,new InvalidOperationException());
        if(CrashDiagnostics.Latest() is not null) throw new Exception("Disabled diagnostics wrote a report.");
        CrashDiagnostics.Enabled=true;
        try { ThrowPrivateFixture(); }
        catch(ObjectDisposedException ex) { CrashDiagnostics.Record(CrashDiagnostics.Area.Browser,ex); }
        string first=CrashDiagnostics.Latest() ?? throw new Exception("Managed report missing.");
        if(!first.Contains("ObjectDisposedException") || !first.Contains(nameof(ThrowPrivateFixture)) ||
            first.Contains("fixture-secret") || first.Contains("https://") || first.Contains(@"C:\Users") ||
            first.Contains("password") || first.Contains("CrashDiagnosticsFixture.cs"))
            throw new Exception("Incorrect crash log or sensitive data leaked.");
        var old=Directory.GetFiles(folder).Single();
        File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-8));
        for(int i=0;i<13;i++) CrashDiagnostics.Record(CrashDiagnostics.Area.VideoRenderer,rendererKind:i);
        if(File.Exists(old) || Directory.GetFiles(folder).Length != 10 ||
            !CrashDiagnostics.Latest()!.Contains("Renderer failure kind:"))
            throw new Exception("Retention or renderer report failed.");
        if(!CrashDiagnostics.Clear() || CrashDiagnostics.Latest() is not null) throw new Exception("Clear failed.");
        File.WriteAllText(result,"PASS: opt-out, redaction, build and app-only stack, renderer failure, 7-day/10-report retention, and clearing.");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ThrowPrivateFixture()
    {
        var ex = new ObjectDisposedException(@"C:\Users\fixture-secret", "https://example.test/private?password=fixture-secret");
        ex.Data["private"]="fixture-secret";
        throw ex;
    }
}

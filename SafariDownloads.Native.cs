using System.Runtime.InteropServices;

internal sealed partial class SafariDownloads
{
    private const string Dll = "WebKit2.dll";
    private IntPtr _context;
    private nint _callbackId;
    private static long s_nextCallback;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, WeakReference<SafariDownloads>> s_models = new();
    private readonly Dictionary<IntPtr, DownloadRow> _active = new();
    private bool _promptOpen;
    private long _lastPaint;

    private void Bind(IntPtr context)
    {
        if (context == IntPtr.Zero) return;
        _callbackId = (nint)Interlocked.Increment(ref s_nextCallback);
        s_models[_callbackId] = new WeakReference<SafariDownloads>(this);
        var client = new DownloadClient {
            Info = _callbackId,
            Response = Pointer(s_response), Data = Pointer(s_data), Destination = Pointer(s_destination),
            Finish = Pointer(s_finish), Fail = Pointer(s_fail), Cancel = Pointer(s_cancel), Crash = Pointer(s_crash)
        };
        try { WKContextSetDownloadClient(context, ref client); _context = context; }
        catch (EntryPointNotFoundException) { s_models.TryRemove(_callbackId, out _); }
    }

    private void Unbind()
    {
        if (_context != IntPtr.Zero) {
            // Replace the pool client and leave its retained per-download clients alive
            // as needed; the callback ID is removed after cancellation.
            WKContextClearDownloadClient(_context, IntPtr.Zero);
            foreach (var item in _active.Keys.ToArray()) {
                try { WKDownloadCancel(item); }
                catch (Exception ex) { DebugDownload(ex); }
            }
            _context = IntPtr.Zero;
        }
        s_models.TryRemove(_callbackId, out _);
        foreach (var row in _active.Values) DeleteStage(row);
        _active.Clear();
    }

    private DownloadRow Row(IntPtr download)
    {
        if (_active.TryGetValue(download, out var row)) return row;
        _active[download] = row = new DownloadRow();
        return row;
    }

    private IntPtr ChooseDestination(IntPtr download, IntPtr suggested)
    {
        var row = Row(download);
        if (_disposed || _promptOpen || _owner.IsDisposed) return IntPtr.Zero;
        var name = SanitizeFileName(Kit.ReadString(suggested, 8192));
        _promptOpen = true;
        try
        {
            var palette = _palette?.Invoke() ?? GlassControlPaint.Palette(_owner);
            using var dialog = new SaveDownloadSheet(name, SaveDownloadSheet.DownloadFolder(), palette);
            _popup?.Close();
            if (dialog.ShowDialog(_owner) != DialogResult.OK || dialog.Target is not { } target || _disposed)
                return IntPtr.Zero;

            var path = Path.GetFullPath(target);
            if (path.Length < 4 || path[1] != ':' || path.AsSpan(2).Contains(':') ||
                Path.GetDirectoryName(path) is not { } directory)
                return IntPtr.Zero;

            row.Name = Path.GetFileName(path);
            row.Target = path;
            row.Staging = Path.Combine(directory, $".scarfari-{Guid.NewGuid():N}.download");
            row.Overwrite = dialog.ReplaceExisting;
            var destination = Kit.WKStringCreateWithUTF8CString(row.Staging);
            if (destination == IntPtr.Zero) return IntPtr.Zero;
            row.WasApproved = true;
            _rows.Add(row);
            while (_rows.Count > 100 && _rows[0].Result is not null) _rows.RemoveAt(0);
            Changed();
            return destination; // Native adopts/releases the returned WKString.
        }
        finally { _promptOpen = false; }
    }

    internal static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => char.IsControl(c) || invalid.Contains(c) || c is '/' or '\\' ||
            c is '\u202A' or '\u202B' or '\u202C' or '\u202D' or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u2069' ? '_' : c)
            .Take(160).ToArray()).Trim(' ', '.');
        if (clean.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(clean,
            @"^(?:con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return "Download";
        return clean;
    }

    private void End(IntPtr download, string? failure)
    {
        if (!_active.Remove(download, out var row)) return;
        if (failure is null && row.WasApproved && row.Staging is { } staged && row.Target is { } target) {
            try {
                if ((File.GetAttributes(staged) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    throw new IOException("Staged file is not a regular file.");
                row.Bytes = new FileInfo(staged).Length;
                // Keep Windows attachment warnings on NTFS and fail closed if a
                // standard Internet origin label cannot be written.
                File.WriteAllText(staged + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
                File.Move(staged, target, row.Overwrite);
                row.Result = "Saved";
                row.Saved = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) {
                DebugDownload(e);
                row.Result = "Could not save safely";
            }
        } else {
            row.Result = failure ?? "Canceled";
        }
        DeleteStage(row);
        if (row.WasApproved && !_disposed) Changed();
    }

    private static void DeleteStage(DownloadRow row)
    {
        if (row.Staging is null) return;
        try { File.Delete(row.Staging); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void DebugDownload(Exception e) => System.Diagnostics.Debug.WriteLine("Download: " + e.GetType().Name);
    private static SafariDownloads? Model(IntPtr info)
    {
        if (info == IntPtr.Zero) return null;
        return s_models.TryGetValue(info, out var model) && model.TryGetTarget(out var target) ? target : null;
    }

    private static IntPtr Pointer(Delegate value) => Marshal.GetFunctionPointerForDelegate(value);
    private static readonly ResponseCallback s_response = (_, download, response, info) => {
        try { if (Model(info) is { _disposed: false } m) m.Row(download).Expected = WKURLResponseGetExpectedContentLength(response); }
        catch (Exception e) { DebugDownload(e); }
    };
    private static readonly DataCallback s_data = (_, download, size, info) => {
        try {
            if (Model(info) is not { _disposed: false } m || !m._active.TryGetValue(download, out var row)) return;
            row.Bytes += (long)Math.Min(size, (ulong)(long.MaxValue - row.Bytes));
            if (Environment.TickCount64 - m._lastPaint >= 300) {
                m._lastPaint = Environment.TickCount64;
                m.Changed();
            }
        } catch (Exception e) { DebugDownload(e); }
    };
    private static readonly DestinationCallback s_destination = (_, download, name, overwrite, info) => {
        try {
            if (overwrite != IntPtr.Zero) Marshal.WriteByte(overwrite, 0);
            return Model(info)?.ChooseDestination(download, name) ?? IntPtr.Zero;
        } catch (Exception e) { DebugDownload(e); return IntPtr.Zero; }
    };
    private static void Finish(IntPtr download, IntPtr info, string? failure)
    {
        try { Model(info)?.End(download, failure); }
        catch (Exception e) { DebugDownload(e); }
    }
    private static readonly EndCallback s_finish = (_, download, info) => Finish(download, info, null);
    private static readonly FailCallback s_fail = (_, download, _, info) => Finish(download, info, "Download failed");
    private static readonly EndCallback s_cancel = (_, download, info) => Finish(download, info, "Canceled");
    private static readonly EndCallback s_crash = (_, download, info) => Finish(download, info, "Download interrupted");

    [StructLayout(LayoutKind.Sequential)]
    private struct DownloadClient
    {
        internal int Version;
        internal IntPtr Info, Start, Auth, Response, Data, Decode, Destination, Created, Finish, Fail, Cancel, Crash;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void ResponseCallback(IntPtr context, IntPtr download, IntPtr response, IntPtr info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DataCallback(IntPtr context, IntPtr download, ulong bytes, IntPtr info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr DestinationCallback(IntPtr context, IntPtr download, IntPtr name, IntPtr overwrite, IntPtr info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void EndCallback(IntPtr context, IntPtr download, IntPtr info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void FailCallback(IntPtr context, IntPtr download, IntPtr error, IntPtr info);
    [DllImport(Dll)] private static extern void WKContextSetDownloadClient(IntPtr context, ref DownloadClient client);
    [DllImport(Dll, EntryPoint = "WKContextSetDownloadClient")] private static extern void WKContextClearDownloadClient(IntPtr context, IntPtr client);
    [DllImport(Dll)] private static extern void WKDownloadCancel(IntPtr download);
    [DllImport(Dll)] private static extern uint WKURLResponseGetExpectedContentLength(IntPtr response);
}

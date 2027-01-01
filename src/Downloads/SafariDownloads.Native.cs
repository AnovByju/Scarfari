using System.Runtime.InteropServices;

internal sealed partial class SafariDownloads
{
    private const string Dll = "WebKit2.dll";
    [DllImport(Dll,ExactSpelling=true,CallingConvention=CallingConvention.StdCall)]
    private static extern int ScarfariRegisterDownload(Microsoft.Win32.SafeHandles.SafeFileHandle file, in Guid token);
    [DllImport(Dll,ExactSpelling=true,CallingConvention=CallingConvention.StdCall)]
    private static extern void ScarfariRevokeDownload(in Guid token);
    private IntPtr _context;
    private nint _callbackId;
    private static long s_nextCallback;
    private sealed class DownloadPool(nint context,nint callback,SafariDownloads owner) {
        internal readonly nint Context=LoginWindowClient.Retain(context), Callback=callback;
        internal readonly WeakReference<SafariDownloads> Owner=new(owner);
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<nint,WeakReference<SafariDownloads>> Pages=new();
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<nint,WeakReference<SafariDownloads>> Transfers=new();
        internal bool OwnerClosed;
    }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, DownloadPool> s_pools = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, DownloadPool> s_contexts = new();
    private readonly Dictionary<IntPtr, DownloadRow> _active = new();
    private bool _promptOpen;
    internal bool PromptOpenForFixture=>_promptOpen;
    private long _lastPaint;

    private void Bind(IntPtr context)
    {
        if (context == IntPtr.Zero) return;
        _callbackId = (nint)Interlocked.Increment(ref s_nextCallback);
        var pool=new DownloadPool(context,_callbackId,this);
        s_pools[_callbackId]=pool;
        s_contexts[context]=pool;
        var client = new DownloadClient {
            Info = _callbackId,
            Response = Pointer(s_response), Data = Pointer(s_data), Destination = Pointer(s_destination),
            Finish = Pointer(s_finish), Fail = Pointer(s_fail), Cancel = Pointer(s_cancel), Crash = Pointer(s_crash)
        };
        try { WKContextSetDownloadClient(context, ref client); _context = context; }
        catch (EntryPointNotFoundException) {
            s_contexts.TryRemove(context,out _);s_pools.TryRemove(_callbackId,out _);Kit.Release(pool.Context);
        }
    }

    private void Unbind()
    {
        var own=s_pools.GetValueOrDefault(_callbackId);
        if(own!=null)own.OwnerClosed=true;
        foreach(var item in _active.Keys.ToArray()){
            try{WKDownloadCancel(item,IntPtr.Zero,null);}
            catch(Exception ex){DebugDownload(ex);}
        }
        _context=IntPtr.Zero;
        foreach(var pool in s_pools.Values){
            foreach(var entry in pool.Transfers)
                if(entry.Value.TryGetTarget(out var model) && model==this)
                    pool.Transfers.TryRemove(entry.Key,out _);
            TryRetirePool(pool);
        }
        foreach (var item in _active){
            if(item.Value.CancelToken!=0)s_cancelRequests.TryRemove(item.Value.CancelToken,out _);
            DeleteStage(item.Value);
            Kit.Release(item.Key);
        }
        _active.Clear();
    }

    private DownloadRow Row(IntPtr download)
    {
        if (_active.TryGetValue(download, out var row)) return row;
        // Own the API handle for as long as this model may cancel it.
        // Some native cancellation paths don't send a terminal callback.
        LoginWindowClient.Retain(download);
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
            string target; bool replace=false; string[] tags=[];
            // The automated loopback transfer fixture alone can choose its own
            // unique synthetic destination. Normal browsing always prompts.
            if(Program.IsAutomatedFixture && _owner is Browser fixture && fixture.DownloadFixtureTarget(name) is {} fixtureTarget)
                target=fixtureTarget;
            else{
                var palette = _palette?.Invoke() ?? GlassControlPaint.Palette(_owner);
                using var dialog = new SaveDownloadSheet(name, SaveDownloadSheet.DownloadFolder(), palette);
                _popup?.Close();
                if (dialog.ShowDialog(_owner) != DialogResult.OK || dialog.Target is not { } selected || _disposed)
                    return IntPtr.Zero;
                target=selected;replace=dialog.ReplaceExisting;tags=dialog.Tags.ToArray();
            }

            var path = Path.GetFullPath(target);
            if (path.Length < 4 || path[1] != ':' || path.AsSpan(2).Contains(':') ||
                Path.GetDirectoryName(path) is not { } directory)
                return IntPtr.Zero;

            row.Name = Path.GetFileName(path);
            row.Target = path;
            row.DownloadToken = Guid.NewGuid();
            var stagedFile = Path.Combine(directory, $".scarfari-{row.DownloadToken:D}.download");
            try {
                using(var handle = File.OpenHandle(stagedFile,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    row.Staging = stagedFile;
                    if(ScarfariRegisterDownload(handle,in row.DownloadToken)!=1)
                        throw new IOException("Could not authorize the destination.");
                }
            } catch(Exception error) when(error is IOException or UnauthorizedAccessException) {
                DeleteStage(row);
                return IntPtr.Zero;
            }
            row.Overwrite = replace;
            row.Tags = tags;
            var destination = Kit.WKStringCreateWithUTF8CString(row.Staging);
            if (destination == IntPtr.Zero) { DeleteStage(row); return IntPtr.Zero; }
            row.WasApproved = true;
            _rows.Add(row);
            while (_rows.Count > 100 && _rows[0].Result is not null) _rows.RemoveAt(0);
            Changed();
            PresentDownloadFeedback(saved:false);
            return destination; // Native adopts/releases the returned WKString.
        }
        finally { _promptOpen = false; }
    }

    internal static string SanitizeFileName(string name)=>DownloadFileNamePolicy.Sanitize(name);

    private static long s_cancelSerial;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<nint,(WeakReference<SafariDownloads> Owner,nint Handle)> s_cancelRequests=new();
    private static readonly CancelCallback s_cancelDone = (resumeData,context) => {
        try {
            if(!s_cancelRequests.TryRemove(context,out var entry) || !entry.Owner.TryGetTarget(out var owner))return;
            if(!owner._disposed)owner.End(entry.Handle,"Canceled");
            foreach(var pool in s_pools.Values){
                if(pool.Transfers.TryGetValue(entry.Handle,out var model)&&model.TryGetTarget(out var target)&&target==owner)
                    pool.Transfers.TryRemove(entry.Handle,out _);
                TryRetirePool(pool);
            }
        }catch(Exception e){DebugDownload(e);}
    };
    private void CancelDownload(DownloadRow row)
    {
        if(_disposed || row.Result is not null || row.CancelRequested || !row.WasApproved)return;
        nint handle=_active.FirstOrDefault(pair=>ReferenceEquals(pair.Value,row)).Key;
        if(handle==0)return;
        nint token=(nint)Interlocked.Increment(ref s_cancelSerial);
        row.CancelRequested=true;row.CancelToken=token;
        s_cancelRequests[token]=(new(this),handle);
        Changed();
        try{WKDownloadCancel(handle,token,s_cancelDone);}
        catch(Exception e)when(e is EntryPointNotFoundException or InvalidOperationException){
            s_cancelRequests.TryRemove(token,out _);row.CancelToken=0;row.CancelRequested=false;DebugDownload(e);Changed();
        }
    }
    private void End(IntPtr download, string? failure)
    {
        if (!_active.Remove(download, out var row)) return;
        if(row.CancelToken!=0)s_cancelRequests.TryRemove(row.CancelToken,out _);
        Kit.Release(download);
        FinalizeDownload(row, row.CancelRequested?"Canceled":failure);
    }

    private void FinalizeDownload(DownloadRow row, string? failure)
    {
        if(row.CancelRequested)failure="Canceled";
        if (failure is null && row.WasApproved && row.Staging is { } staged && row.Target is { } target) {
            try {
                if ((File.GetAttributes(staged) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    throw new IOException("Staged file is not a regular file.");
                row.Bytes = new FileInfo(staged).Length;
                // Keep Windows attachment warnings on NTFS and fail closed if a
                // standard Internet origin label cannot be written.
                File.WriteAllText(staged + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
                if(row.Overwrite) {
                    // A target can change between the confirmation sheet and completion.
                    // Never replace a folder or reparse point that appeared meanwhile.
                    try {
                        if((File.GetAttributes(target)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
                            throw new IOException("The approved destination changed.");
                    }catch(FileNotFoundException) { }
                }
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
        if (row.Saved) PresentDownloadFeedback(saved:true,savedRow:row);
    }

    private static void DeleteStage(DownloadRow row)
    {
        if (row.DownloadToken!=Guid.Empty) {
            ScarfariRevokeDownload(in row.DownloadToken);
            row.DownloadToken=Guid.Empty;
        }
        if (row.Staging is null) return;
        try { File.Delete(row.Staging); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void DebugDownload(Exception e) => System.Diagnostics.Debug.WriteLine("Download: " + e.GetType().Name);
    internal static void RouteDetachedPage(nint context,nint page,SafariDownloads? owner)
    {
        if(page==0 || !s_contexts.TryGetValue(context,out var pool))return;
        if(owner==null){pool.Pages.TryRemove(page,out _);TryRetirePool(pool);}
        else pool.Pages[page]=new(owner);
    }
    internal static bool CheckDetachedRouteForFixture(nint context,nint page,SafariDownloads owner,bool originalClosed)=>
        s_contexts.TryGetValue(context,out var pool) && pool.OwnerClosed==originalClosed &&
        pool.Pages.TryGetValue(page,out var entry) && entry.TryGetTarget(out var model) && model==owner;
    private static void TryRetirePool(DownloadPool pool)
    {
        if(!pool.OwnerClosed || !pool.Pages.IsEmpty || !pool.Transfers.IsEmpty ||
            !s_pools.TryRemove(pool.Callback,out _))return;
        s_contexts.TryRemove(pool.Context,out _);
        WKContextClearDownloadClient(pool.Context,IntPtr.Zero);
        Kit.Release(pool.Context);
    }
    private static SafariDownloads? Model(IntPtr info,IntPtr download)
    {
        if(!s_pools.TryGetValue(info,out var pool))return null;
        if(!pool.Transfers.TryGetValue(download,out var model)){
            if(!pool.Pages.IsEmpty){
                try{pool.Pages.TryGetValue(WKDownloadGetOriginatingPage(download),out model);}
                catch(EntryPointNotFoundException){ }
            }
            if(model==null && !pool.OwnerClosed)model=pool.Owner;
            if(model!=null)pool.Transfers[download]=model;
        }
        return model!=null && model.TryGetTarget(out var target) && !target._disposed ? target : null;
    }

    private static IntPtr Pointer(Delegate value) => Marshal.GetFunctionPointerForDelegate(value);
    private static readonly ResponseCallback s_response = (_, download, response, info) => {
        try { if (Model(info, download) is { _disposed: false } m) m.Row(download).Expected = WKURLResponseGetExpectedContentLength(response); }
        catch (Exception e) { DebugDownload(e); }
    };
    private static readonly DataCallback s_data = (_, download, size, info) => {
        try {
            if (Model(info, download) is not { _disposed: false } m || !m._active.TryGetValue(download, out var row)) return;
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
            var model=Model(info,download);
            var chosen=model?.ChooseDestination(download,name)??IntPtr.Zero;
            // Returning null is itself the cancellation. Don't keep this
            // pointer in the active list waiting for an optional callback.
            if(chosen==IntPtr.Zero)Finish(download,info,"Canceled");
            return chosen;
        } catch (Exception e) {
            DebugDownload(e);Finish(download,info,"Canceled");return IntPtr.Zero;
        }
    };
    private static void Finish(IntPtr download, IntPtr info, string? failure)
    {
        try { Model(info, download)?.End(download, failure); }
        catch (Exception e) { DebugDownload(e); }
        finally {
            if(s_pools.TryGetValue(info,out var pool)){
                pool.Transfers.TryRemove(download,out _);
                TryRetirePool(pool);
            }
        }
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
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void CancelCallback(nint resumeData,nint functionContext);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern void WKDownloadCancel(IntPtr download,IntPtr functionContext,CancelCallback? callback);
    [DllImport(Dll)] private static extern nint WKDownloadGetOriginatingPage(nint download);
    [DllImport(Dll)] private static extern uint WKURLResponseGetExpectedContentLength(IntPtr response);
}

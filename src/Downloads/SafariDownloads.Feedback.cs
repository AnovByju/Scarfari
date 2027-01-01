
internal sealed partial class Browser
{
    internal Rectangle DownloadFeedbackAnchor => _toolbar.DownloadAnchor;
    internal bool CanShowCompletionDownloads => !_closing && !IsDisposed && IsHandleCreated &&
        Visible && WindowState!=FormWindowState.Minimized && !_fullscreen && _toolbar.Visible &&
        Enabled && (ContainsFocus || Form.ActiveForm==this ||
            Program.IsAutomatedFixture && Environment.GetEnvironmentVariable("SCARFARI_QA_DOWNLOAD_TRANSFER")=="1");
    internal void UpdateDownloadIcon(DownloadIconState progress){if(!_closing&&!_toolbar.IsDisposed)_toolbar.SetDownloadIconProgress(progress);}
    internal void AnimateDownloadIcon(bool saved){if(!_closing&&!_toolbar.IsDisposed)_toolbar.AnimateDownloadIcon(saved);}
    internal void UpdateDownloadUnread(int count){if(!_closing&&!_toolbar.IsDisposed)_toolbar.SetDownloadUnread(count);}
}

internal sealed partial class SafariDownloads
{
    private DownloadFeedback? _downloadFeedback;
    private int _unseenSaved;
    private readonly List<DownloadRow> _pendingCompletionRows=[];
    private bool _completionQueued;
    private void MarkDownloadsSeen()
    {
        _pendingCompletionRows.Clear();
        if(_unseenSaved==0)return;
        _unseenSaved=0;
        if(_owner is Browser browser)browser.UpdateDownloadUnread(0);
    }
    internal event Action<bool>? DownloadFeedbackPresented;

    private void PresentDownloadFeedback(bool saved,DownloadRow? savedRow=null)
    {
        if (_disposed) return;
        // Presentation must not change the fate of a transfer, especially
        // when called from a WebKit destination callback on the UI thread.
        try {
            if(saved && (_popup is not {Visible:true} || _popup.CompletionOnly))_unseenSaved=Math.Min(_unseenSaved+1,9999);
            DownloadFeedbackPresented?.Invoke(saved);
            if (_owner is not Browser browser) return;
            browser.UpdateDownloadUnread(_unseenSaved);
            browser.AnimateDownloadIcon(saved);
            // A completed transfer is already safely finalized. Post the
            // compact list instead of opening a form within WebKit's callback.
            if(saved){
                _downloadFeedback?.Dispose();_downloadFeedback=null;
                if(savedRow is { Saved:true } && _rows.Contains(savedRow)){
                    _pendingCompletionRows.Add(savedRow);
                    QueueCompletionPopup();
                }
                return;
            }
            _downloadFeedback ??= new DownloadFeedback(_owner,
                () => browser.DownloadFeedbackAnchor, () => _palette?.Invoke() ?? ChromePalette.Default);
            _downloadFeedback.ShowApproved();
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        { DebugDownload(error); }
    }

    private void OwnerActivated(object? sender,EventArgs e)=>QueueCompletionPopup();

    private void QueueCompletionPopup()
    {
        if(_disposed || _completionQueued || _pendingCompletionRows.Count==0 ||
            _owner is not Browser || !_owner.IsHandleCreated || _owner.IsDisposed)return;
        _completionQueued=true;
        try{
            _owner.BeginInvoke((Action)(()=>{
                _completionQueued=false;
                try{ShowPendingCompletionPopup();}
                catch(Exception e) when(e is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
                {DebugDownload(e);}
            }));
        }catch(InvalidOperationException){_completionQueued=false;}
    }

    private void ShowPendingCompletionPopup()
    {
        if(_disposed || _owner is not Browser browser || _owner.IsDisposed || _owner.Disposing)return;
        _pendingCompletionRows.RemoveAll(row=>!row.Saved || !_rows.Contains(row));
        if(_pendingCompletionRows.Count==0)return;
        if(_popup is {Visible:true} open){
            if(!open.CompletionOnly){_pendingCompletionRows.Clear();return;}
            if(open.AddCompletedRows(_pendingCompletionRows))_pendingCompletionRows.Clear();
            return;
        }
        // Never put a download window above another app or fullscreen video.
        // Activation and the existing unread badge handle deferred completions.
        if(!browser.CanShowCompletionDownloads)return;
        var recent=_pendingCompletionRows.ToArray();
        _pendingCompletionRows.Clear();
        OpenPopup(browser.DownloadFeedbackAnchor,true,recent);
    }

    internal static bool CheckFeedbackForFixture(string report)
    {
        string scratch = Path.Combine(Path.GetDirectoryName(report)!, "feedback-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try {
            using var owner = new Form();
            using var downloads = new SafariDownloads(owner, IntPtr.Zero);
            var shown = new List<bool>();
            downloads.DownloadFeedbackPresented += shown.Add;
            DownloadRow Transfer(string name, bool approved = true) => new() {
                Name = name, Target = Path.Combine(scratch,name), Staging = Path.Combine(scratch,name+".stage"), WasApproved = approved
            };
            if(!PopupMaterial.CheckTintForFixture())return Fail("popup tint and preserved Start Page Edit veil");
            if(PopupMaterial.SeamlessFrostFailureForFixture() is {} frostFailure)return Fail(frostFailure);
            if(!DownloadFileIcons.CheckForFixture())return Fail("Scarfari file artwork, extension lookup or bounded cache");
            if(!DownloadIconMotion.CheckForFixture())return Fail("download icon animation rendering or timing");
            var probe=Transfer("progress.txt");probe.Bytes=25;probe.Expected=100;downloads._rows.Add(probe);
            if(downloads.ToolbarProgress()!=new DownloadIconState(1,.25f))return Fail("determinate progress");
            var other=Transfer("other.txt");other.Expected=300;other.Bytes=175;downloads._rows.Add(other);
            if(downloads.ToolbarProgress()!=new DownloadIconState(2,.5f))return Fail("combined byte progress");
            other.Expected=uint.MaxValue;
            if(downloads.ToolbarProgress()!=new DownloadIconState(2,null))return Fail("unknown length progress");
            probe.Result="Canceled";other.Result="Saved";
            if(downloads.ToolbarProgress()!=DownloadIconState.Idle)return Fail("completed/canceled clears active progress");
            downloads._rows.Clear();
            var good = Transfer("good.txt");
            File.WriteAllText(good.Staging!, "complete");
            downloads.PresentDownloadFeedback(false);
            if (!shown.SequenceEqual(new[] {false}) || File.Exists(good.Target)) return Fail("arrival before saved");
            downloads.FinalizeDownload(good,null);
            if (!shown.SequenceEqual(new[] {false,true}) || !good.Saved ||
                File.ReadAllText(good.Target!) != "complete" || File.Exists(good.Staging)) return Fail("finished download");
            if(downloads._unseenSaved!=1)return Fail("unread count after first save");
            var second=Transfer("second.pdf");File.WriteAllText(second.Staging!,"second");downloads.FinalizeDownload(second,null);
            if(downloads._unseenSaved!=2||shown.Count!=3)return Fail("multiple saved count");
            downloads.MarkDownloadsSeen();
            if(downloads._unseenSaved!=0)return Fail("opening clears completion highlight");
            var older=Transfer("older.txt");older.Result="Saved";older.Saved=true;
            downloads._rows.AddRange([older,good,second]);
            using(var compact=new DownloadsPopup(downloads,new Rectangle(600,80,30,24),false,[good])){
                var one=compact.CompletionLayoutForFixture();
                if(!compact.CompletionOnly || one.Count!=1 || one.First!=good.Name ||
                   !compact.AddCompletedRows([second]))return Fail("filtered completion batch");
                var two=compact.CompletionLayoutForFixture();
                if(two.Count!=2 || two.First!=second.Name || two.Height<=one.Height)return Fail("completion popup did not grow");
            }
            using(var manual=new DownloadsPopup(downloads,new Rectangle(600,80,30,24),false)){
                if(manual.CompletionOnly || manual.CompletionLayoutForFixture().Count!=3)return Fail("manual full history view");
            }
            downloads._rows.Clear();
            if(!TryFileDrop(good,out var drop)||drop is null || !drop.TryGetData<string[]>(DataFormats.FileDrop,false,out var paths) || paths is null ||
                paths.Length!=1 || paths[0]!=good.Target)return Fail("native FileDrop payload");
            var unfinished=Transfer("unfinished.txt");File.WriteAllText(unfinished.Staging!,"partial");
            if(TryFileDrop(unfinished,out _))return Fail("partial file drag");
            var cancelled=Transfer("cancel.txt");File.WriteAllText(cancelled.Staging!,"partial");cancelled.CancelRequested=true;
            downloads.FinalizeDownload(cancelled,null);
            if(cancelled.Saved||File.Exists(cancelled.Target)||File.Exists(cancelled.Staging)||downloads._unseenSaved!=0)return Fail("user cancellation race");
            var existing = Transfer("raced.txt");
            File.WriteAllText(existing.Staging!, "new");
            File.WriteAllText(existing.Target!, "previous");
            downloads.FinalizeDownload(existing,null);
            if(existing.Saved || File.ReadAllText(existing.Target!) != "previous" || File.Exists(existing.Staging))
                return Fail("save race");
            foreach (string failure in new[] {"Canceled", "Download failed", "Download interrupted"})
            {
                var failed = Transfer(failure+".txt");
                File.WriteAllText(failed.Staging!, "partial");
                downloads.FinalizeDownload(failed,failure);
                if (failed.Saved || File.Exists(failed.Target) || File.Exists(failed.Staging)) return Fail(failure);
            }
            downloads.FinalizeDownload(Transfer("declined.txt",false),null);
            if(shown.Count!=3||downloads._unseenSaved!=0)return Fail("notice for unsuccessful download");

            var area = new Rectangle(-1600, 0, 1600, 900);
            var top = new Rectangle(-35, 15, 30, 22);
            var bottom = new Rectangle(-1596, 875, 30, 22);
            var underneath=DownloadFeedbackMotion.Position(top,area,new Size(170,35),7,0);
            var above=DownloadFeedbackMotion.Position(bottom,area,new Size(170,35),7,0);
            if (!area.Contains(underneath) || !area.Contains(above) || underneath.Top <= top.Bottom || above.Bottom >= bottom.Top ||
                DownloadFeedbackMotion.Arrival(0) != (-40f,0f) || DownloadFeedbackMotion.Arrival(1) != (0f,0f) ||
                DownloadFeedbackMotion.Arrival(.5f).Alpha!=1 || DownloadFeedbackMotion.SavedOffset(0)!=0 ||
                DownloadFeedbackMotion.SavedOffset(1)!=0 || DownloadFeedbackMotion.SavedOffset(.25f)>=0 ||
                DownloadFeedbackMotion.SavedOffset(.75f)<=0)
                return Fail("timing or placement");
            if(!DownloadFeedback.CheckWindowForFixture()) return Fail("nonactivating arrival feedback");
            File.WriteAllText(report,"PASS: stronger popup tint, unchanged Edit veil and single glass rim; all 93 Meridian file icon resources; aliases, compound suffixes, unknown-file fallback and bounded DPI-scaled rendering; animated toolbar icon pixels, including tiny progress arcs and rapid badge frames, at 100/150/200% DPI in dark and light; real aggregate and unknown-length progress; transfer arrival; only successful saves increase blue unread count; popup clears it; compact completion-only rows grow while manual popup retains full history; real FileDrop payload for saved files only; cancellation, network failure and existing-target race are silent; nonactivating arrival cue.");
            return true;
        } catch (Exception error) {
            return Fail(error.ToString());
        } finally {
            // This directory is always newly created below the caller's output folder.
            try {
                foreach (var file in Directory.EnumerateFiles(scratch)) File.Delete(file);
                Directory.Delete(scratch);
            }
            catch (IOException) { }
        }

        bool Fail(string reason) { File.WriteAllText(report,"FAIL: "+reason); return false; }
    }
}

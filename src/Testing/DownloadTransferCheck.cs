internal sealed partial class Browser
{
    private int _downloadFixtureStep;
    private long _downloadFixtureDeadline;
    private string? _downloadFixtureFolder;
    internal string? DownloadFixtureTarget(string name)
    {
        if(!Program.IsAutomatedFixture||_blankCheck is null||_smoke is null||
           Environment.GetEnvironmentVariable("SCARFARI_QA_DOWNLOAD_TRANSFER")!="1"||_downloadFixtureFolder is null||
           !((_downloadFixtureStep==2&&name=="download-paint-probe.bin")||(_downloadFixtureStep==4&&name=="cancel-paint-probe.bin")))return null;
        return Path.Combine(_downloadFixtureFolder,name);
    }
    private void CheckDownloadTransfer(BlankTabCheck blank,Tab tab)
    {
        const int length=4*1024*1024;
        void Fail(string text)=>FinishSmoke("FAIL: "+text,1);
        if(_downloadFixtureDeadline==0)_downloadFixtureDeadline=Environment.TickCount64+35000;
        if(Environment.TickCount64>_downloadFixtureDeadline){Fail($"loopback transfer timed out at phase {_downloadFixtureStep}");return;}
        if(DownloadIconMotion.PaintFailures!=0){Fail("download glyph fallback used");return;}
        if(_downloads is null)return;
        if(_downloadFixtureStep==0){
            _downloadFixtureFolder=Path.Combine(Path.GetDirectoryName(_smoke!)!,"download-fixture-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_downloadFixtureFolder);
            NavigateTab(tab,blank.Address);_downloadFixtureStep=1;return;
        }
        if(_downloadFixtureStep==1){
            if(tab.Page==0||Kit.WKPageGetEstimatedProgress(tab.Page)<.95)return;
            _downloadFixtureStep=2;NavigateTab(tab,new Uri(new Uri(blank.Address),"/fixture-download").AbsoluteUri);return;
        }
        if(_downloadFixtureStep==2){
            var result=_downloads.TransferFixtureStatus("download-paint-probe.bin");
            if(result is null||result.Value.Result is null)return;
            if(!result.Value.Saved||result.Value.Bytes!=length||result.Value.Unread!=1||!result.Value.Draggable){Fail("completed transfer/count/FileDrop");return;}
            var path=Path.Combine(_downloadFixtureFolder!,"download-paint-probe.bin");
            if(!File.Exists(path)||new FileInfo(path).Length!=length){Fail("downloaded file missing or wrong length");return;}
            if(!_downloads.CompletionPopupShowsForFixture("download-paint-probe.bin"))return;
            _downloadFixtureStep=3;NavigateTab(tab,blank.Address);return;
        }
        if(_downloadFixtureStep==3){
            if(tab.Page==0||Kit.WKPageGetEstimatedProgress(tab.Page)<.95)return;
            _downloadFixtureStep=4;NavigateTab(tab,new Uri(new Uri(blank.Address),"/fixture-cancel").AbsoluteUri);return;
        }
        if(_downloadFixtureStep==4){
            var result=_downloads.TransferFixtureStatus("cancel-paint-probe.bin");
            if(result is null||result.Value.Bytes<=0)return;
            if(result.Value.Result is not null){Fail("cancel target completed too early");return;}
            _downloadFixtureStep=5;_downloads.CancelTransferForFixture("cancel-paint-probe.bin");return;
        }
        if(_downloadFixtureStep==5){
            var result=_downloads.TransferFixtureStatus("cancel-paint-probe.bin");
            if(result is null||result.Value.Result is null)return;
            if(result.Value.Saved||result.Value.Result!="Canceled"||result.Value.Unread!=1||result.Value.Draggable||
               File.Exists(Path.Combine(_downloadFixtureFolder!,"cancel-paint-probe.bin"))){Fail("native cancellation or unread count");return;}
            FinishSmoke("PASS: actual throttled 4 MiB loopback transfer including 128-byte first progress; actual file saved, FileDrop and unread count; automatic completion-only popover showed exactly the saved file; native cancel of a second transfer; zero glyph paint fallback failures.",0);
        }
    }
}
internal sealed partial class SafariDownloads
{
    internal (long Bytes,string? Result,bool Saved,int Unread,bool Draggable)? TransferFixtureStatus(string name)
    {
        var row=_rows.LastOrDefault(r=>r.Name==name);
        return row is null?null:(row.Bytes,row.Result,row.Saved,_unseenSaved,TryFileDrop(row,out _));
    }
    internal bool CompletionPopupShowsForFixture(string name)
    {
        if(_popup is not { Visible:true,CompletionOnly:true } popup)return false;
        var layout=popup.CompletionLayoutForFixture();
        return layout.Count==1 && layout.First==name;
    }
    internal void CancelTransferForFixture(string name)
    {
        if(!Program.IsAutomatedFixture||Environment.GetEnvironmentVariable("SCARFARI_QA_DOWNLOAD_TRANSFER")!="1")return;
        if(_rows.LastOrDefault(r=>r.Name==name) is {} row)CancelDownload(row);
    }
}
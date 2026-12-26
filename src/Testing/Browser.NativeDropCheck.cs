using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private int _nativeDropFixturePhase;
    private long _nativeDropFixtureDeadline,_nativeDropFixtureWait;
    private string? _nativeDropFixtureFile,_nativeDropMismatchFile;
    private NativeDropFixtureServer? _nativeDropFixtureServer;
    private DataObject? _nativeDropFixtureData;
    private nint _nativeDropFixtureTarget,_nativeDropFixtureWindow;
    [DllImport("user32.dll",EntryPoint="GetPropW",CharSet=CharSet.Unicode)] private static extern nint NativeDropProperty(nint hwnd,string name);
    [DllImport("user32.dll",EntryPoint="ClientToScreen")] private static extern bool NativeDropPoint(nint hwnd,ref Point point);
    [DllImport("user32.dll",EntryPoint="GetDpiForWindow")] private static extern uint NativeDropDpi(nint hwnd);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OleDragEnter(nint self,nint data,uint key,Point point,ref uint effect);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OleDragOver(nint self,uint key,Point point,ref uint effect);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OleDragLeave(nint self);

    private void CheckNativeDropFixture(Tab tab)
    {
        const string html="""
        <!doctype html><meta charset=utf-8><title>drop-loading</title>
        <style>body { margin:0; } input,#zone { position:absolute;left:20px;width:250px;height:50px; }
        #pick { top:20px; } #disabled { top:100px; } #zone { top:180px;background:#ddd;color:black; } </style>
        <input type=file id=pick><input type=file id=disabled disabled>
        <div id=zone>Explicit drop area</div>
        <script>
        let selected=0,dropped=0,hoverLeak=0,trust=0,hover=0,adversarial=0,checks=0;
        let status=()=>document.title=['drop',selected,dropped,hoverLeak,trust,hover,adversarial,checks].join('|');
        for(let name of ['dragenter','dragover']) document.addEventListener(name,e=>{
            hover++;
            if(e.dataTransfer.files.length || e.dataTransfer.getData('text/uri-list')) hoverLeak++;
            for(let i=0;i<e.dataTransfer.items.length;++i){const item=e.dataTransfer.items[i];if(item.kind==='file'&&item.getAsFile())hoverLeak++;}
            status();
        },true);
        async function sent(file) {
            const data=new FormData();data.append('file',file);
            const result=await fetch('/upload',{method:'POST',body:data});
            return result.ok && await result.text()==='ok';
        }
        pick.addEventListener('change',async e=>{
            selected=pick.files.length; if(e.isTrusted) trust++;
            if(selected===1&&pick.files[0].name==='Scarfari-drop-fixture.txt'&&await pick.files[0].text()==='controlled drop payload'&&await sent(pick.files[0])) checks++;
            status();
        });
        zone.addEventListener('dragover',e=>{if(Array.from(e.dataTransfer.types).includes('Files'))e.preventDefault();});
        zone.addEventListener('drop',async e=>{
            e.preventDefault(); dropped=e.dataTransfer.files.length;if(e.isTrusted)trust++;const file=e.dataTransfer.files[0];
            if(dropped===1&&file.name==='Scarfari-drop-fixture.txt'&&await file.text()==='controlled drop payload'&&await sent(file)) checks++;
            status();
        });
        // A page-written URI and synthetic clipboard/drag events must never
        // become a filesystem grant. The URI targets only our disposable file.
        try {
            const unapproved=__LOCAL_OWNED_FIXTURE_URI__;
            const fake=new DataTransfer();fake.setData('text/uri-list',unapproved);
            if(fake.files.length||Array.from(fake.types).includes('Files')||!fake.getData('text/uri-list').includes(unapproved))adversarial++;
            let sawPaste=false,sawDrop=false;
            document.addEventListener('paste',e=>{sawPaste=true;if(!e.clipboardData||e.clipboardData.files.length||e.isTrusted)adversarial++;},{once:true});
            document.dispatchEvent(new ClipboardEvent('paste',{clipboardData:fake}));
            document.addEventListener('drop',e=>{sawDrop=true;if(!e.dataTransfer||e.dataTransfer.files.length||e.isTrusted)adversarial++;},{once:true});
            document.dispatchEvent(new DragEvent('drop',{dataTransfer:fake}));
            if(!sawPaste||!sawDrop)adversarial++;
        }catch(e){adversarial++;}
        status();
        </script>
        """;
        bool restricted=Environment.GetEnvironmentVariable("SCARFARI_QA_NATIVE_DROP_RESTRICTED")=="1";
        int expectedUploads=restricted?1:2;
        try{
            if(_nativeDropFixturePhase==0) {
                _nativeDropFixtureDeadline=Environment.TickCount64+45000;
                var folder=Path.Combine(Path.GetTempPath(),"ScarfariDropFixture-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                _nativeDropFixtureFile=Path.Combine(folder,"Scarfari-drop-fixture.txt");
                File.WriteAllText(_nativeDropFixtureFile,"controlled drop payload");
                _nativeDropMismatchFile=Path.Combine(folder,"different-fixture.txt");File.WriteAllText(_nativeDropMismatchFile,"different controlled payload");
                _nativeDropFixtureData=new DataObject();
                _nativeDropFixtureData.SetData(DataFormats.FileDrop,false,new[]{_nativeDropFixtureFile});
                _nativeDropFixtureServer=new NativeDropFixtureServer(html.Replace("__LOCAL_OWNED_FIXTURE_URI__",System.Text.Json.JsonSerializer.Serialize(new Uri(_nativeDropFixtureFile).AbsoluteUri)));NavigateTab(tab,_nativeDropFixtureServer.Address);
                _nativeDropFixturePhase=1;return;
            }
            string title=tab.Page==0?"":Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
            if(title.StartsWith("drop|") && (title.Split('|').Length!=8 || title.Split('|')[6]!="0"))throw new InvalidOperationException("page-written URI/clipboard grant guard failed: "+title);
            if(Environment.TickCount64>_nativeDropFixtureDeadline)throw new InvalidOperationException("phase="+_nativeDropFixturePhase+" title="+title);
            if(_nativeDropFixturePhase==1 && title.StartsWith("drop|0|0|0|0|")) {
                _nativeDropFixtureWindow=tab.Window;
                _nativeDropFixtureTarget=NativeDropProperty(tab.Window,"ScarfariNativeDropTarget");
                if(_nativeDropFixtureTarget==0)throw new InvalidOperationException("native OLE target not registered");
                Enter(45);_nativeDropFixturePhase=2;return;
            }
            if(_nativeDropFixtureTarget!=0 && (tab.Window!=_nativeDropFixtureWindow || NativeDropProperty(tab.Window,"ScarfariNativeDropTarget")!=_nativeDropFixtureTarget))
                throw new InvalidOperationException("native view changed during test");
            if(_nativeDropFixturePhase==2) {
                if(Over(45)!=1)return;
                if(Drop(45)!=1)throw new InvalidOperationException("file input drop refused");
                _nativeDropFixturePhase=3;return;
            }
            if(_nativeDropFixturePhase==3 && title.StartsWith("drop|1|0|0|1|")&&title.EndsWith("|1")) {
                Enter(125);_nativeDropFixtureWait=Environment.TickCount64+1000;_nativeDropFixturePhase=4;return;
            }
            if(_nativeDropFixturePhase==4 && Environment.TickCount64>=_nativeDropFixtureWait) {
                if(Over(125)!=0 || Drop(125)!=0)throw new InvalidOperationException("disabled file input accepted");
                if(restricted){Enter(205);_nativeDropFixtureWait=Environment.TickCount64+1000;_nativeDropFixturePhase=5;return;}
                Enter(205);_nativeDropFixturePhase=5;return;
            }
            if(_nativeDropFixturePhase==5 && restricted) {
                if(Environment.TickCount64<_nativeDropFixtureWait)return;
                if(Over(205)!=0 || Drop(205)!=0)throw new InvalidOperationException("restricted candidate accepted a custom drop area");
                Enter(285);_nativeDropFixtureWait=Environment.TickCount64+1000;_nativeDropFixturePhase=7;return;
            }
            if(_nativeDropFixturePhase==5) {
                if(Over(205)!=1)return;
                if(Drop(205)!=1)throw new InvalidOperationException("explicit JS drop area refused");
                _nativeDropFixturePhase=6;return;
            }
            if(_nativeDropFixturePhase==6 && title.StartsWith("drop|1|1|0|2|") && title.EndsWith("|2")) {
                Enter(285);_nativeDropFixtureWait=Environment.TickCount64+1000;_nativeDropFixturePhase=7;return;
            }
            if(_nativeDropFixturePhase==7 && Environment.TickCount64>=_nativeDropFixtureWait) {
                if(Over(285)!=0 || Drop(285)!=0)throw new InvalidOperationException("plain page accepted file");
                if(_nativeDropFixtureServer?.Uploads!=expectedUploads)throw new InvalidOperationException("unexpected multipart upload count");
                Enter(45);_nativeDropFixturePhase=11;return;
            }
            if(_nativeDropFixturePhase==11) {
                if(Over(45)!=1)return;
                var original=_nativeDropFixtureData;
                var other=new DataObject();
                other.SetData(DataFormats.FileDrop,false,new[]{_nativeDropMismatchFile!});
                _nativeDropFixtureData=other;
                uint mismatched=Drop(45);
                _nativeDropFixtureData=original;
                if(mismatched!=0)throw new InvalidOperationException("changed native paths accepted");
                Enter(45);_nativeDropFixturePhase=8;return;
            }
            if(_nativeDropFixturePhase==8) {
                if(Over(45)!=1)return;
                int hr=Native<OleDragLeave>(5)(_nativeDropFixtureTarget);
                if(hr<0)Marshal.ThrowExceptionForHR(hr);
                if(Drop(45)!=0)throw new InvalidOperationException("Drop after DragLeave accepted");
                Enter(45);_nativeDropFixturePhase=9;return;
            }
            if(_nativeDropFixturePhase==9) {
                if(Over(45)!=1)return;
                NavigateTab(tab,_nativeDropFixtureServer!.Address);
                _nativeDropFixturePhase=10;return;
            }
            if(_nativeDropFixturePhase==10 && title.StartsWith("drop|0|0|0|0|")) {
                if(Drop(45)!=0)throw new InvalidOperationException("Stale Drop after same-URL reload accepted");
                if(_nativeDropFixtureServer?.Uploads!=expectedUploads)throw new InvalidOperationException("unexpected extra multipart upload");
                nint window=_nativeDropFixtureWindow;
                CloseTab(tab);
                if(NativeDropProperty(window,"ScarfariNativeDropTarget")!=0 || Kit.IsWindow(window))
                    throw new InvalidOperationException("Destroyed native view retained OLE target or window");
                CleanupDropFixture();
                FinishSmoke($"PASS: registered native WebKit OLE target delivered trusted file input change{(restricted?"":" AND explicit DHTML drop")}, exact controlled bytes sent via real loopback multipart upload. No hover file leak; page-written URI and synthetic clipboard/drag cannot grant a file; disabled input, plain page, changed native paths, Drop after DragLeave and stale Drop after same-URL reload all rejected; closing tab revoked OLE target and destroyed HWND. {expectedUploads} uploads only.",0);
            }
        }catch(Exception e) {CleanupDropFixture();FinishSmoke("FAIL: native drop "+e,1);}

        T Native<T>(int slot) where T:Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(_nativeDropFixtureTarget),slot*IntPtr.Size));
        Point Position(int y){
            double scale=NativeDropDpi(tab.Window)/96.0;
            var p=new Point((int)(70*scale),(int)(y*scale));
            if(!NativeDropPoint(tab.Window,ref p))throw new InvalidOperationException("fixture position unavailable");
            return p;
        }
        uint Payload(int slot,int y){
            uint effect=1;
            nint data=Marshal.GetComInterfaceForObject(_nativeDropFixtureData!,typeof(System.Runtime.InteropServices.ComTypes.IDataObject));
            try{
                int hr=Native<OleDragEnter>(slot)(_nativeDropFixtureTarget,data,1,Position(y),ref effect);
                if(hr<0)Marshal.ThrowExceptionForHR(hr);
                return effect;
            }finally{Marshal.Release(data);}
        }
        void Enter(int y)=>Payload(3,y);
        uint Drop(int y)=>Payload(6,y);
        uint Over(int y){uint effect=1;int hr=Native<OleDragOver>(4)(_nativeDropFixtureTarget,1,Position(y),ref effect);if(hr<0)Marshal.ThrowExceptionForHR(hr);return effect;}
    }

    private void CleanupDropFixture(){
        // No user file touched; remove only our newly created fixture file.
        try{if(_nativeDropMismatchFile is {} m)File.Delete(m);if(_nativeDropFixtureFile is {} f){File.Delete(f);Directory.Delete(Path.GetDirectoryName(f)!);}}catch(IOException){}
        _nativeDropFixtureFile=null;_nativeDropMismatchFile=null;_nativeDropFixtureData=null;
        _nativeDropFixtureServer?.Dispose();_nativeDropFixtureServer=null;
    }
}

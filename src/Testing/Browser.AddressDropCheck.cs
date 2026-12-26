using System.Reflection;
using System.Text;

internal sealed partial class Browser
{
    private int _addressDropFixturePhase;
    private long _addressDropFixtureDeadline;
    private void CheckAddressDropFixture(NavigationVisualCheck navigation,Tab tab)
    {
        if(Environment.GetEnvironmentVariable("SCARFARI_QA_NATIVE_DROP")=="1"){CheckNativeDropFixture(tab);return;}
        string red=new Uri(new Uri(navigation.FaviconFixtureAddress),"/red").AbsoluteUri;
        string blue=new Uri(new Uri(red),"/blue").AbsoluteUri;
        if(_addressDropFixturePhase==0) {
            _addressDropFixtureDeadline=Environment.TickCount64+15000;
            try{
                var field=_address.Parent??throw new InvalidOperationException("Address capsule unavailable");
                if(!field.AllowDrop || !_address.AllowDrop)throw new InvalidOperationException("Drop target not registered");
                var file=new DataObject();
                file.SetData(DataFormats.FileDrop,false,new[]{"C:\fixture.txt"});
                file.SetData(DataFormats.UnicodeText,false,red);
                foreach(var bad in new[]{file,new DataObject(DataFormats.UnicodeText,"javascript:alert(1)"),
                    new DataObject(DataFormats.UnicodeText,"file:///C:/fixture.txt"),
                    new DataObject(DataFormats.UnicodeText,"https://name:secret@example.test/"),
                    new DataObject(DataFormats.UnicodeText,red+"\n"+blue)}) {
                    if(Drag(field,bad,DragDropEffects.Copy)!=DragDropEffects.None)
                        throw new InvalidOperationException("Unapproved drop accepted");
                }
                if(Drag(field,new DataObject(DataFormats.UnicodeText,red),DragDropEffects.Move)!=DragDropEffects.None)
                    throw new InvalidOperationException("Move-only drag accepted");
                var link=new DataObject();
                link.SetData("UniformResourceLocatorW",false,new MemoryStream(Encoding.Unicode.GetBytes(red+"\0")));
                if(Drag(field,link,DragDropEffects.Copy)!=DragDropEffects.Copy)throw new InvalidOperationException("URL format rejected");
                _addressDropFixturePhase=1;
            }catch(Exception e){FinishSmoke("FAIL: address drop setup "+e,1);}
            return;
        }
        if(Environment.TickCount64>_addressDropFixtureDeadline) {FinishSmoke("FAIL: address navigation timeout phase="+_addressDropFixturePhase+" url="+DisplayedAddress(tab),1);return;}
        if(tab.Page==0)return;
        if(_addressDropFixturePhase==1 && DisplayedAddress(tab)==red && Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page))=="Navigation fixture red") {
            try{
                if(Drag(_address,new DataObject(DataFormats.UnicodeText,blue),DragDropEffects.Copy)!=DragDropEffects.Copy)
                    throw new InvalidOperationException("Address textbox refused URL");
                _addressDropFixturePhase=2;
            }catch(Exception e){FinishSmoke("FAIL: address textbox "+e,1);}
        }
        if(_addressDropFixturePhase==2 && DisplayedAddress(tab)==blue && Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page))=="Navigation fixture blue") {
            FinishSmoke("PASS: both registered address controls process URL and Unicode text copy-drop handlers; each visited real local WebKit page. FileDrop, credentials, file/javascript schemes, multiline and move-only rejected. No cursor or global input used; fixture invokes protected WinForms OLE event entry points.",0);
        }

        static DragDropEffects Drag(Control target,DataObject payload,DragDropEffects allowed) {
            var e=new DragEventArgs(payload,0,0,0,allowed,DragDropEffects.None);
            foreach(string phase in new[]{"OnDragEnter","OnDragOver","OnDragDrop"}) {
                typeof(Control).GetMethod(phase,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(target,new object[]{e});
            }
            return e.Effect;
        }
    }
}

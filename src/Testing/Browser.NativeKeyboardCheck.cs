using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private int _keyboardFixturePhase;
    private long _keyboardFixtureDeadline;
    [DllImport("user32.dll",EntryPoint="PostMessageW")] private static extern bool PostKeyboardFixture(nint hwnd,uint message,nint key,nint state);
    [DllImport("user32.dll",EntryPoint="MapVirtualKeyW")] private static extern uint KeyboardScan(uint code,uint mode);
    private void QueueFixtureKey(Tab tab,Keys key,bool up=false)
    {
        uint scan=KeyboardScan((uint)key,0);
        uint state=1|(scan<<16)|(up?0xc0000000u:0);
        PostKeyboardFixture(tab.Window,up?0x101u:0x100u,(nint)(uint)key,(nint)unchecked((int)state));
    }
    private void CheckNativePageKeyboard(Tab tab)
    {
        const string html="""
            <!doctype html><meta charset=utf-8><title>keyboard-loading</title>
            <form id="form"><input id="search" autofocus><button>Search</button></form>
            <div tabindex="0" id="player">Local shortcut target</div>
            <script>
            let submitted=0,shortcuts=0,enterDown=0,keyup=0;
            const result=()=>document.title=['keyboard',search.value,submitted,shortcuts,enterDown,keyup].join('|');
            document.addEventListener('keydown',e=>{if(e.key==='Enter')enterDown++;if(e.key.toLowerCase()==='f'&&e.code==='KeyF'&&e.isTrusted&&document.activeElement===player)shortcuts++;result();});
            document.addEventListener('keyup',e=>{keyup++;result()});
            search.addEventListener('input',result);
            form.addEventListener('submit',e=>{e.preventDefault();submitted++;player.focus();result()});
            search.focus();result();
            </script>
            """;
        string title=tab.Page==0?"":Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        if(_keyboardFixturePhase==0){
            _keyboardFixtureDeadline=Environment.TickCount64+12000;
            tab.BeginVisitFromStart("about:blank");tab.LoadHtml(html);UpdatePagePresentation();
            _keyboardFixturePhase=1;return;
        }
        if(Environment.TickCount64>_keyboardFixtureDeadline){FinishSmoke($"FAIL: native keyboard fixture phase={_keyboardFixturePhase}, title={title}, focus={(Kit.GetFocus()==tab.Window)}",1);return;}
        if(_keyboardFixturePhase==1 && title=="keyboard||0|0|0|0"){
            Kit.SetFocus(tab.Window);QueueFixtureKey(tab,Keys.A);_keyboardFixturePhase=2;return;
        }
        if(_keyboardFixturePhase==2){QueueFixtureKey(tab,Keys.A,true);_keyboardFixturePhase=3;return;}
        if(_keyboardFixturePhase==3 && title.StartsWith("keyboard|a|0|0|0|",StringComparison.OrdinalIgnoreCase)){
            QueueFixtureKey(tab,Keys.Enter);_keyboardFixturePhase=4;return;
        }
        if(_keyboardFixturePhase==4){QueueFixtureKey(tab,Keys.Enter,true);_keyboardFixturePhase=5;return;}
        if(_keyboardFixturePhase==5 && title.StartsWith("keyboard|a|1|0|1|",StringComparison.OrdinalIgnoreCase)){
            _toolbar.FocusAddress(selectAll:true);FocusPage();
            QueueFixtureKey(tab,Keys.F);_keyboardFixturePhase=6;return;
        }
        if(_keyboardFixturePhase==6){QueueFixtureKey(tab,Keys.F,true);_keyboardFixturePhase=7;return;}
        if(_keyboardFixturePhase==7 && title.StartsWith("keyboard|a|1|1|1|3",StringComparison.OrdinalIgnoreCase)){
            FinishSmoke("PASS: native queued keyboard messages typed text, Enter submitted the search form, F reached the focused page shortcut, and all three keyups arrived.",0);
        }
    }
}

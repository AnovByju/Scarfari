internal sealed partial class Browser
{
    private bool RunWebLinkFixture()
    {
        void Done(bool pass,string detail){
            WebContextMenuBridge.ChooseForFixture=null;_popupFixture?.Dispose();FinishSmoke((pass?"PASS: ":"FAIL: ")+detail,pass?0:1);
        }
        if(_popupFixture is null){_popupFixture=new PopupFixtureServer();_popupFixtureStart=Environment.TickCount64;}
        if(Environment.TickCount64-_popupFixtureStart>45000){
            Done(false,$"link fixture stage {_popupFixtureState}, mode {_popupFixtureMode}, tabs {_items.Count}, opener={FixtureTitle(_popupFixtureOpener)}");return true;
        }
        string mode=_popupFixtureMode==0?"regular":"private";
        string context=_popupFixture.Origin+"/link-context-"+mode,middle=_popupFixture.Origin+"/link-middle-"+mode;
        void Mouse(Tab t,uint down,uint up,nint flag,int y){
            int scale=t.Host.DeviceDpi;
            var pt=(nint)(35*scale/96 | (y*scale/96)<<16);
            PostLoginFixtureMessage(t.Window,0x0200,0,pt);
            PostLoginFixtureMessage(t.Window,down,flag,pt);
            PostLoginFixtureMessage(t.Window,up,0,pt);
        }
        Tab? Found(string address)=>_items.FirstOrDefault(t=>t!=_popupFixtureOpener && t.Page!=0 && Kit.ReadUrl(t.Page)==address);
        bool Session(Tab t)=>HasPrivateTab(t)==(_popupFixtureMode!=0) &&
            (_popupFixtureMode==0 || _privateTabs[t]==_privateTabs[_popupFixtureOpener!]);
        switch(_popupFixtureState){
            case 0:
                if(_popupFixtureMode!=0)AddTab(false,privateTab:true);
                _popupFixtureOpener=_active;
                if(_popupFixtureOpener is not {} opener)break;
                _popupFixtureTabs=_items.Count;NavigateTab(opener,_popupFixture.Origin+"/links-"+mode);_popupFixtureState=1;break;
            case 1:
                if(FixtureTitle(_popupFixtureOpener)!="links-ready")break;
                WebContextMenuBridge.ChooseForFixture=items=>Array.IndexOf(items,"Open Link in New Tab");
                Mouse(_popupFixtureOpener!,0x0204,0x0205,2,25);
                _popupFixtureState=2;break;
            case 2:
                if(Found(context) is not {} ctx)break;
                WebContextMenuBridge.ChooseForFixture=null;
                if(_active!=_popupFixtureOpener || !Session(ctx) || _items.Count!=_popupFixtureTabs+1){Done(false,"context opened wrong session/focus/count");break;}
                Mouse(_popupFixtureOpener!,0x0207,0x0208,16,80);_popupFixtureState=3;break;
            case 3:
                if(Found(middle) is not {} mid)break;
                if(_active!=_popupFixtureOpener || !Session(mid) || _items.Count!=_popupFixtureTabs+2){Done(false,"middle opened wrong session/focus/count");break;}
                Mouse(_popupFixtureOpener!,0x0207,0x0208,16,140);_popupFixtureWait=Environment.TickCount64+1100;_popupFixtureState=4;break;
            case 4:
                if(Environment.TickCount64<_popupFixtureWait)break;
                if(_items.Count!=_popupFixtureTabs+2 || _active!=_popupFixtureOpener){Done(false,"non-link middle click opened tab or duplicate");break;}
                // Make each destination visible briefly to finish WebKit load when the port
                // defers an offscreen page; verify inherited session cookies server-side.
                if(Found(context) is not {} c){Done(false,"lost context tab");break;}SelectTab(c);_popupFixtureState=5;break;
            case 5:
                if(FixtureTitle(_active)!="link-loaded")break;
                if(Found(middle) is not {} m){Done(false,"lost middle tab");break;}SelectTab(m);_popupFixtureState=6;break;
            case 6:
                if(FixtureTitle(_active)!="link-loaded")break;
                if(Found(context) is {} c2)CloseTab(c2);if(Found(middle) is {} m2)CloseTab(m2);
                SelectTab(_popupFixtureOpener!);
                if(_popupFixtureMode++==0){_popupFixtureState=0;break;}
                Done(true,"real WebKit context-link + middle-click opened background tabs, normal and private cookies stayed in their originating session; non-link did not open a tab.");break;
        }
        return true;
    }
}

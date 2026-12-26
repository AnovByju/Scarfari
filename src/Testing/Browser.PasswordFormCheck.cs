internal sealed partial class Browser
{
    private bool RunPasswordFormFixture()
    {
        void Done(bool pass,string result) {
            _popupFixture?.Dispose();
            FinishSmoke((pass?"PASS: ":"FAIL: ")+result,pass?0:1);
        }
        if(_popupFixture is null){_popupFixture=new PopupFixtureServer();_popupFixtureStart=Environment.TickCount64;}
        if(Environment.TickCount64-_popupFixtureStart>22000){
            Done(false,$"password form stage {_popupFixtureState}; renderer stopped={_popupFixtureOpener?.RendererStopped}; title={FixtureTitle(_popupFixtureOpener)}");return true;
        }
        switch(_popupFixtureState) {
            case 0:
                if(_active is not {} tab)break;
                _popupFixtureOpener=tab;NavigateTab(tab,_popupFixture.Origin+(Environment.GetEnvironmentVariable("SCARFARI_QA_PASSWORD_NO_BUTTON")=="1"?"/password-form-no-button":Environment.GetEnvironmentVariable("SCARFARI_QA_PASSWORD_MUTATION")=="1"?"/password-form-mutate":"/password-form"));_popupFixtureState=1;break;
            case 1:
                if(_popupFixtureOpener?.RendererStopped==true){Done(false,"local password form renderer stopped before Enter");break;}
                if(FixtureTitle(_popupFixtureOpener)!="password-ready")break;
                Kit.SetFocus(_popupFixtureOpener!.Window);
                if(Environment.GetEnvironmentVariable("SCARFARI_QA_PASSWORD_CLICK")=="1"){FixtureClick(_popupFixtureOpener,35,100);_popupFixtureState=3;break;}
                QueueFixtureKey(_popupFixtureOpener,Keys.Enter);_popupFixtureState=2;break;
            case 2:
                if(_popupFixtureOpener?.RendererStopped==true){Done(false,"renderer stopped after Enter keydown");break;}
                QueueFixtureKey(_popupFixtureOpener!,Keys.Enter,true);_popupFixtureState=3;break;
            case 3:
                if(_popupFixtureOpener?.RendererStopped==true){Done(false,"renderer stopped during POST submission");break;}
                if(FixtureTitle(_popupFixtureOpener)=="bad-post"){Done(false,"POST data mismatched");break;}
                if(FixtureTitle(_popupFixtureOpener)=="password-posted")
                    Done(true,$"native {(Environment.GetEnvironmentVariable("SCARFARI_QA_PASSWORD_CLICK")=="1"?"click":"Enter")} on local password form sent the exact synthetic password+CSRF POST, followed HTTP 303 and received the session cookie; renderer stayed alive.");
                break;
        }
        return true;
    }
}

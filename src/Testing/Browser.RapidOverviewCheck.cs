internal sealed partial class Browser
{
    private int _rapidPinchStage;
    private long _rapidPinchDeadline;
    private Rectangle _rapidOverviewViewport;
    private void CheckRapidOverviewPinch()
    {
        static TouchpadPinchFrame Frame(TouchpadOverviewMode mode,float p,long seq,bool finished=false,bool commit=false)=>new(mode,p,finished,commit,seq);
        void Send(TouchpadOverviewMode mode,float p,long seq,bool finished=false,bool commit=false,bool raw=true)=>
            ApplyOverviewGesture(Frame(mode,p,seq,finished,commit),raw);
        bool Near(float a,float b)=>Math.Abs(a-b)<.012f;
        void Fail(string why)=>FinishSmoke("FAIL: rapid pinch "+why,1);
        var open=TouchpadOverviewMode.Open;var close=TouchpadOverviewMode.Close;
        if(_rapidPinchStage==0){
            _rapidPinchDeadline=Environment.TickCount64+12000;
            _overview.MotionOverrideForFixture=true;for(int i=0;i<6;i++)AddUserTab();
            Send(open,.42f,1);
            if(!_showOverview || !_overview.Visible || !_overview.MotionSurfaceIsolatedForFixture || !Near(_overview.CurrentPhaseForFixture,.42f)){Fail("initial interactive phase");return;}
            _rapidOverviewViewport=_area.Bounds;
            Send(open,.78f,1);
            // Competing duplicate pointer route must not steal the active pinch.
            Send(open,.99f,1,raw:false);
            if(!Near(_overview.CurrentPhaseForFixture,.78f)){Fail("duplicate source jumped phase");return;}
            Send(open,.95f,1);Send(open,.95f,1,true,true);
            float prior=_overview.CurrentPhaseForFixture;
            Send(close,.12f,2);
            if(!Near(_overview.CurrentPhaseForFixture,prior*.88f) || _area.Bounds!=_rapidOverviewViewport){
                Fail("close interrupted opening with a phase/viewport jump");return;
            }
            // First release settles closed, immediately begin the next opening.
            Send(close,.96f,2);Send(close,.96f,2,true,true);
            prior=_overview.CurrentPhaseForFixture;
            if(!_overviewClosing || _area.Bounds!=_rapidOverviewViewport){Fail("dismissal changed viewport early");return;}
            Send(open,.18f,3);
            if(!_showOverview || _overviewClosing || !Near(_overview.CurrentPhaseForFixture,prior+(1-prior)*.18f) ||
                _area.Bounds!=_rapidOverviewViewport){Fail("reopening during dismissal did not preserve phase and canvas");return;}
            Send(close,.99f,2,true,true); // stale old terminal must be ignored
            if(!_showOverview){Fail("stale close removed reopened overview");return;}
            Send(open,.97f,3);Send(open,.97f,3,true,true);
            _rapidPinchStage=1;return;
        }
        if(Environment.TickCount64>_rapidPinchDeadline){Fail("settle timeout");return;}
        if(_rapidPinchStage==1 && !_overview.MotionRunningForFixture){
            if(!_showOverview || !_overview.Visible || !_overview.GridRestoredForFixture || _overview.EntryCount!=_items.Count || !Near(_overview.CurrentPhaseForFixture,1)){
                Fail("reopened grid failed to settle");return;}
            Send(close,.99f,4);Send(close,.99f,4,true,true);_rapidPinchStage=2;
        }else if(_rapidPinchStage==2 && !_overview.MotionRunningForFixture){
            if(_showOverview||_overview.Visible||_overviewClosing||!_home.Visible||_overview.EntryCount!=0){
                Fail("final close left stale preview or canvas");return;}
            FinishSmoke("PASS: seven-tab rapid open/close/reopen retained one opaque motion surface and viewport; duplicate source and stale release ignored; final native home restored.",0);
        }
    }
}

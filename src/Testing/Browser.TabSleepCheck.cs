internal sealed partial class Browser
{
    private bool _scrollChecked;
    private int _memoryStep=-1;
    private long _memoryReady, _memoryLimit;
    private readonly List<string> _memoryLog=new();
    private void CheckTabMemory(BlankTabCheck server,Tab current)
    {
        const int count=2;
        long now=Environment.TickCount64;
        string Url(int n)=>server.Address+"?memory="+n;
        bool Ready(Tab t,int n)=>t.Page!=0 && Kit.ReadUrl(t.Page)==Url(n) &&
            Kit.WKPageGetEstimatedProgress(t.Page)>=.999 &&
            Kit.ConsumeString(Kit.WKPageCopyTitle(t.Page))=="Favorite fixture";
        void Done(string result,int code)=>FinishSmoke(string.Join(Environment.NewLine,_memoryLog.Append(result)),code);
        void Sample(string name)=>_memoryLog.Add(name+" "+PerformanceCheck.Memory());
        if(_memoryLimit==0)_memoryLimit=now+90000;
        if(now>_memoryLimit){Done($"FAIL timeout step {_memoryStep}",1);return;}
        if(now<_memoryReady)return;
        switch(_memoryStep){
        case -1:
            _memoryReady=now+3000;
            break;
        case 0:
            Sample("native Start");
            NavigateTab(current,Url(0));
            break;
        case 1:
            if(!Ready(current,0))return;
            _memoryReady=now+3000;
            break;
        case 2:
            Sample("one live");
            for(int i=1;i<=count;i++)AddTab(false,Url(i));
            break;
        case 3:
            if(!_items.Select((t,i)=>Ready(t,i)).All(ok=>ok))return;
            PageMediaPresentation.RunDetached(_items[1].Page,"scrollTo(0,550);");
            SelectTab(_items[0]);
            _memoryReady=now+3500;
            break;
        case 4:
            Sample("seven live");
            if(current!=_items[0] || SleepBackgroundTab(current,Url(0))){Done("FAIL active guard",1);return;}
            CaptureAndSleep(_items[1],Url(1),false);
            for(int i=2;i<=count;i++){
                var t=_items[i];
                if(!SleepBackgroundTab(t,Url(i)) || t.View!=0 || t.Page!=0 || t.Window!=0 ||
                    DisplayedAddress(t)!=Url(i)){Done($"FAIL sleep {i} address={DisplayedAddress(t)}",1);return;}
            }
            _memoryReady=now+5000;
            break;
        case 5:
            if(_items[1].Page!=0 || _items[1].SleepPosition?.Y!=550){Done($"FAIL scroll capture {_items[1].SleepPosition}",1);return;}
            Sample("one live plus two sleeping");
            if(!Ready(current,0)){Done("FAIL active page",1);return;}
            SelectTab(_items[1]);
            break;
        default:
            int index=_memoryStep-5;
            if(!Ready(current,index))return;
            if(index==1 && !_scrollChecked){
                current.RestoreSleepPosition();
                PageMediaPresentation.Run(current.Page,"return String(scrollY);",v=>_scrollChecked=v=="550");
                _memoryReady=now+300;
                return;
            }
            if(index==count){
                Done("PASS active protected, two views released, 550px scroll restored, two distinct pages reloaded",0);
                return;
            }
            SelectTab(_items[index+1]);
            break;
        }
        _memoryStep++;
    }
}

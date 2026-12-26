internal sealed partial class SafariTabOverview
{
    internal bool CheckVisualForFixture(string output,bool expectedDark,int cardCount)
    {
        if(HighContrast)return true;
        if(Dark!=expectedDark || _tiles.Count!=cardCount || RenderedColumnCount!=cardCount) return false;
        if(_tiles.Any(tile=>tile.Width<Pi(240) || tile.Height<Pi(178)))return false;
        foreach(var row in _tiles.GroupBy(tile=>tile.Top))
            if(Math.Abs(row.First().Left-_heading.Left-_grid.AutoScrollPosition.X)>Pi(1))return false;
        using var scene=new Bitmap(Width,Height);
        DrawToBitmap(scene,ClientRectangle);
        scene.Save(output,System.Drawing.Imaging.ImageFormat.Png);
        using var bare=new Bitmap(Width,Height);
        using(var g=Graphics.FromImage(bare))DrawBackdrop(g);
        foreach(var card in _tiles){
            int x=card.Left+_grid.Left,y=card.Top+_grid.Top;
            static bool SameBackdrop(Color a,Color b)=>Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)<=3;
            if(!SameBackdrop(scene.GetPixel(x,y),bare.GetPixel(x,y)) ||
                !SameBackdrop(scene.GetPixel(x+card.Width-1,y+card.Height-1),bare.GetPixel(x+card.Width-1,y+card.Height-1)))return false;
            if(card.Entry is null) continue;
            if(card.CloseControl is not { } close || close.Left>Pi(18) || close.Bottom>Pi(34))return false;
            if(card.Entry.Preview is null)continue;
            var title=scene.GetPixel(x+Pi(38),y+Pi(13));
            var preview=scene.GetPixel(x+Pi(38),y+Pi(66));
            int separation=Math.Abs(title.R-preview.R)+Math.Abs(title.G-preview.G)+Math.Abs(title.B-preview.B);
            if(separation<9){File.WriteAllText(output+".detail.txt",$"title separation={separation}; title={title} preview={preview}");return false;}
        }
        return true;
    }
}

internal sealed partial class Browser
{
    private bool OverviewMotionFixtureEnabled=>_overviewStyleCheck && (Environment.GetEnvironmentVariable("SCARFARI_QA_OVERVIEW_MOTION")=="1" || RapidOverviewFixtureEnabled);
    private bool RapidOverviewFixtureEnabled=>_overviewStyleCheck && Environment.GetEnvironmentVariable("SCARFARI_QA_RAPID_PINCH")=="1";
    private int _overviewMotionStage;
    private long _overviewMotionDeadline;
    private readonly List<float> _overviewMotionFrames=[];
    private bool _overviewReversalQueued;
    private int _overviewOpenFrames,_overviewCloseFrames,_overviewReturnFrames;
    private readonly List<long> _overviewPaintTimes=[];
    private string _overviewOpenTiming="",_overviewCloseTiming="";

    private void CheckOverviewMotion()
    {
        int Intermediate()=>_overviewMotionFrames.Count(p=>p>.01F && p<.99F);
        void Click() => _toolbar.ClickOverviewForSmoke();
        string Timing()
        {
            if(_overviewPaintTimes.Count<2)return "no cadence samples";
            var gaps=_overviewPaintTimes.Zip(_overviewPaintTimes.Skip(1),
                (from,to)=>System.Diagnostics.Stopwatch.GetElapsedTime(from,to).TotalMilliseconds).OrderBy(x=>x).ToArray();
            var total=System.Diagnostics.Stopwatch.GetElapsedTime(_overviewPaintTimes[0],_overviewPaintTimes[^1]).TotalMilliseconds;
            return $"{total:F0}ms first-to-last paint; median gap {gaps[gaps.Length/2]:F1}ms; max gap {gaps[^1]:F1}ms";
        }
        if (_overviewMotionStage==0) {
            if (SystemInformation.HighContrast) { FinishSmoke("UNVERIFIED: High Contrast deliberately disables motion.",2); return; }
            _overviewMotionDeadline=Environment.TickCount64+12000;
            _overview.MotionOverrideForFixture=true;
            _overview.MotionFrameForFixture=phase=>{
                _overviewMotionFrames.Add(phase);
                _overviewPaintTimes.Add(System.Diagnostics.Stopwatch.GetTimestamp());
                if (_overviewMotionStage!=2 || _overviewReversalQueued || phase>=.78F || phase<=.25F) return;
                _overviewReversalQueued=true;
                BeginInvoke((Action)(()=>{
                    float from=_overview.CurrentPhaseForFixture;
                    _overviewCloseFrames=Intermediate();
                    _overviewMotionFrames.Clear(); _overviewPaintTimes.Clear();
                    _overviewMotionStage=3;
                    Click();
                    if (!_showOverview || !_overview.Visible || Math.Abs(_overview.CurrentPhaseForFixture-from)>.01F)
                        FinishSmoke("FAIL: clicking during close jumped or removed All Tabs",1);
                }));
            };
            AddUserTab();
            _overviewMotionStage=1;
            Click();
            if(!_showOverview || !_overview.Visible || !_overview.MotionRunningForFixture || !_overview.MotionCoversViewportForFixture)
                FinishSmoke("FAIL: reveal canvas did not cover the live viewport and header",1);
            return;
        }
        if(Environment.TickCount64>_overviewMotionDeadline) { FinishSmoke($"FAIL: overview motion timed out in stage {_overviewMotionStage}",1); return; }
        if(_overviewMotionStage==1 && !_overview.MotionRunningForFixture) {
            _overviewOpenFrames=Intermediate();
            _overviewOpenTiming=Timing();
            if(!_showOverview || !_overview.Visible || _overviewOpenFrames<2) {
                FinishSmoke("FAIL: no visible intermediate opening paints",1); return;
            }
            _overviewMotionFrames.Clear(); _overviewPaintTimes.Clear();
            _overviewMotionStage=2;
            Click();
            if (!_overviewClosing || !_overview.MotionRunningForFixture) FinishSmoke("FAIL: toolbar click didn't start dismissal",1);
        } else if (_overviewMotionStage==3 && !_overview.MotionRunningForFixture) {
            if(!_showOverview || !_overview.Visible || Intermediate()<1) {
                FinishSmoke("FAIL: interrupted dismissal removed the reopened grid",1); return;
            }
            _overviewMotionFrames.Clear(); _overviewPaintTimes.Clear();
            _overviewMotionStage=4;
            Click();
        } else if (_overviewMotionStage==4 && !_overview.MotionRunningForFixture) {
            _overviewReturnFrames=Intermediate();
            _overviewCloseTiming=Timing();
            if(_showOverview || _overview.Visible || !_home.Visible || _overviewCloseFrames<1 || _overviewReturnFrames<2) {
                FinishSmoke("FAIL: closing did not produce intermediate paints or restore Start Page",1); return;
            }
            _overview.MotionOverrideForFixture=false;
            _overviewMotionFrames.Clear(); _overviewPaintTimes.Clear();
            Click();
            bool snapOpen=_showOverview && _overview.Visible && !_overview.MotionRunningForFixture;
            Click();
            bool snapClose=!_showOverview && !_overview.Visible && !_overview.MotionRunningForFixture && _home.Visible;
            bool ok=snapOpen && snapClose && _overviewMotionFrames.Count==0;
            FinishSmoke($"{(ok?"PASS":"FAIL")}: Real toolbar clicks produced {_overviewOpenFrames} intermediate opening WM_PAINTs, {_overviewCloseFrames} before reversal, {_overviewReturnFrames} during full dismissal; no stale close; reduced-motion opening and closing snapped: {ok}. Open: {_overviewOpenTiming}. Dismiss: {_overviewCloseTiming}.",ok?0:1);
        }
    }

    private void CheckOverviewStyle()
    {
        if(!PrecisionGestureFixture.Verify()){FinishSmoke("FAIL: live pinch 93% release threshold or reversal.",1);return;}
        if(!SafariTabOverview.CheckMotionForFixture()){FinishSmoke("FAIL: All Tabs spring checkpoints or reversal.",1);return;}
        if(RapidOverviewFixtureEnabled){CheckRapidOverviewPinch();return;}
        if(OverviewMotionFixtureEnabled){CheckOverviewMotion();return;}
        if(OverviewPreviewFixtureEnabled){CheckOverviewPreview();return;}
        if(!_home.Visible){FinishSmoke("FAIL: Start Page not shown.",1);return;}
        var import=_smoke!+".source.png";
        var copy=_smoke+".copy.png";
        try {
            using(var picture=new Bitmap(900,560)) {
                using(var g=Graphics.FromImage(picture)){
                    using var color=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,900,560),
                        Color.FromArgb(15,26,53),Color.FromArgb(78,106,147),95);
                    g.FillRectangle(color,0,0,900,560);
                    using var light=new SolidBrush(Color.FromArgb(123,146,181));
                    g.FillPolygon(light,new Point[]{new Point(0,395),new Point(327,170),new Point(900,320),new Point(900,480),new Point(0,475)});
                }
                picture.Save(import,System.Drawing.Imaging.ImageFormat.Png);
            }
            if(!StartWallpaper.ImportCustom(import,copy))throw new InvalidOperationException("fixture wallpaper");
            _home.SetAppearance(HomeAppearance.Custom);
            SetOverview(true,focusSearch:false);
            if(!_overview.CheckVisualForFixture(_smoke+".dark.png",true,2))
                throw new InvalidOperationException("dark backdrop, card corners, title strip or left-aligned row");
            SetOverview(false);
            _home.SetAppearance(HomeAppearance.Pastel);
            AddUserTab();
            SetOverview(true,focusSearch:false);
            if(!_overview.CheckVisualForFixture(_smoke+".light.png",false,3))
                throw new InvalidOperationException("light backdrop, title strip or three-column row");
            FinishSmoke("PASS: dark and light All Tabs render with matching card corners, left-aligned rows, top title strips, top-left close targets, and continuous interrupted motion.",0);
        } catch(Exception ex){FinishSmoke("FAIL: "+ex.Message,1);}
        finally{File.Delete(import);File.Delete(copy);}
    }
}

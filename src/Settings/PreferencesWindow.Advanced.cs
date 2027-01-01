internal sealed partial class PreferencesWindow
{
    internal const string CreatorGitHub = "https://github.com/AnovByju";
    internal const string CreatorSupport = "https://buymeacoffee.com/anov";
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string>? OpenAboutLink { get; set; }

    private void ConfigureAdvancedFrame()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(510));
        _body.Padding=new Padding(0,Px(17),0,0);
        _rows.ColumnStyles[0].Width=Px(321);
        _rows.ColumnStyles[1].Width=Px(475);
    }

    private void AddAdvancedRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        void Option(string title,string caption,bool current,Action<bool> update,int top=0)
        {
            var check=new CheckBox {Text=caption,AccessibleName=caption,Checked=current,Width=Px(420),AutoSize=false};
            check.CheckedChanged+=(_,_)=>{update(check.Checked);Apply();};
            SearchRow(title,check,24,top);
        }
        void Detail(string caption,int height=22)
        {
            var detail=new Label {Text=caption,Width=Px(430),Padding=new Padding(Px(19),0,0,0),
                Font=_status.Font,ForeColor=Subtle,TextAlign=ContentAlignment.TopLeft,Tag="AdvancedDetail"};
            SearchRow("",detail,height);
        }

        Option("Smart Search field:","Show full website address",_prefs.FullAddress,b=>_prefs.FullAddress=b);
        Option("Tabs:","Always show the tab bar, even with one tab",_prefs.AlwaysShowTabs,b=>_prefs.AlwaysShowTabs=b,5);
        Option("Sidekick:","Show Sidekick when Scarfari opens",_prefs.SidebarOnLaunch,b=>_prefs.SidebarOnLaunch=b,5);
        Option("","Animate opening and closing Sidekick",_prefs.AnimateSidebar,b=>_prefs.AnimateSidebar=b);
        Option("Trackpad:","Pinch to open or close All Tabs",_prefs.PrecisionPinchOverview,b=>_prefs.PrecisionPinchOverview=b,10);
        Option("","Swipe with two fingers to go back or forward",_prefs.PrecisionHistorySwipe,b=>_prefs.PrecisionHistorySwipe=b);
        Detail("Touchpad gestures use Windows Precision Touchpad input.");
        Option("Diagnostics:","Keep local crash reports",_prefs.LocalCrashReports,b=>{
            _prefs.LocalCrashReports=b;
            CrashDiagnostics.Enabled=b;
        },10);
        Detail("Reports stay on this PC and expire after 7 days. Nothing is sent automatically.",36);

        var actions=new FlowLayoutPanel {Width=Px(438),Margin=Padding.Empty,WrapContents=false};
        var view=ActionButton("View Latest Crash Report",ReviewCrashReport);
        var clear=ActionButton("Clear Crash Reports",()=>{
            _status.Text=CrashDiagnostics.Clear() ? "Local crash reports cleared." : "Couldn't clear every report.";
        });
        view.Size=new Size(Px(212),Px(27));
        clear.Size=new Size(Px(150),Px(27));
        view.Margin=new Padding(0,0,Px(8),0);
        clear.Margin=Padding.Empty;
        actions.Controls.AddRange([view,clear]);
        SearchRow("",actions,29);

        var credit=new Label {Text="Created by Anov Byju, with the help of Robot.",
            AccessibleName="Created by Anov Byju, with the help of Robot.",
            Width=Px(460),TextAlign=ContentAlignment.MiddleLeft};
        SearchRow("About:",credit,26,14);
        var github=ActionButton("github.com/AnovByju",()=>OpenAboutLink?.Invoke(CreatorGitHub));
        github.Size=new Size(Px(205),Px(26));
        github.Margin=new Padding(0,0,Px(8),0);
        github.AccessibleName="Open Anov Byju's GitHub profile";
        github.Tag="CreatorLink";
        var coffee=ActionButton("Buy Me a Coffee",()=>OpenAboutLink?.Invoke(CreatorSupport));
        coffee.Size=new Size(Px(184),Px(26));
        coffee.Margin=Padding.Empty;
        coffee.AccessibleName="Support Anov Byju on Buy Me a Coffee";
        coffee.Tag="SupportLink";
        var links=new FlowLayoutPanel {Width=Px(438),Height=Px(27),Margin=Padding.Empty,WrapContents=false};
        links.Controls.AddRange([github,coffee]);
        SearchRow("Links:",links,27);
        ColorAdvancedRows();
    }

    private void ColorAdvancedRows()
    {
        foreach(Control control in _rows.Controls){
            if(control is Label or CheckBox)
                control.ForeColor=control.Tag is "AdvancedDetail"?Subtle:Ink;
            else if(control is Button {Tag:"CreatorLink"} link){
                link.BackColor=Field;
                link.ForeColor=SystemInformation.HighContrast?SystemColors.HotTrack:Blue;
            }
            else if(control is FlowLayoutPanel actions){
                actions.BackColor=BackColor;
                foreach(var button in actions.Controls.OfType<Button>()){
                    button.BackColor=Field;
                    button.ForeColor=button.Tag is "CreatorLink" or "SupportLink" ?
                        (SystemInformation.HighContrast ? SystemColors.HotTrack : Blue) : Ink;
                }
            }
        }
    }
}

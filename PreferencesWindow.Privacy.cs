internal sealed partial class PreferencesWindow
{
    internal Func<PrivacyDataKinds,Task>? ClearPrivacyWebsiteData {get;set;}
    internal Func<bool>? PrivacyTrackingApplied {get;set;}
    private readonly Button _privacyHelp=new GlassSettingsButton {Text="?",AccessibleName="Privacy help",
        Visible=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};
    private readonly Button _privacyAbout=new GlassSettingsButton {Text="About Scarfari & PrivacyΓÇª",
        AccessibleName="About Scarfari and Privacy",Visible=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};
    private readonly Button _privacyAdvanced=new GlassSettingsButton {Text="Advanced Settings",
        AccessibleName="Advanced Settings",Visible=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Left};

    private void ConfigurePrivacyFrame(bool visible)
    {
        if(_privacyHelp.Parent is null){
            Controls.AddRange([_privacyHelp,_privacyAbout,_privacyAdvanced]);
            _privacyHelp.Click+=(_,_)=>ShowPrivacyAbout();
            _privacyAbout.Click+=(_,_)=>ShowPrivacyAbout();
            _privacyAdvanced.Click+=(_,_)=>SelectCategory("Advanced");
            _privacyHelp.BringToFront();_privacyAbout.BringToFront();_privacyAdvanced.BringToFront();
        }
        _privacyHelp.Visible=_privacyAbout.Visible=_privacyAdvanced.Visible=visible;
        if(!visible)return;
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(354));
        _body.Padding=new Padding(0,Px(17),0,0);
        _rows.ColumnStyles[0].Width=Px(282);
        _rows.ColumnStyles[1].Width=Px(505);
        _privacyHelp.SetBounds(PaneSize.Width-Px(46),PaneSize.Height-Px(46),Px(28),Px(28));
        _privacyAbout.SetBounds(PaneSize.Width-Px(237),PaneSize.Height-Px(46),Px(182),Px(28));
        _privacyAdvanced.SetBounds(Px(18),PaneSize.Height-Px(46),Px(145),Px(28));
    }

    private void PrivacyNote(string text,int height,int top=0)
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        var note=new Label {Text=text,Tag="PrivacyHint",Font=_status.Font,
            Width=Px(430),Padding=new Padding(Px(19),Px(1),0,0)};
        SearchRow("",note,height,top);
    }

    private void AddPrivacyRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        var tracking=new CheckBox {Text="Prevent cross-site tracking",AccessibleName="Prevent cross-site tracking",
            Width=Px(470),Checked=_prefs.PreventCrossSiteTracking,Enabled=PrivacyTrackingApplied is not null};
        var manage=ActionButton("Manage Website DataΓÇª",ShowPrivacyWebsiteData);
        manage.Width=Px(177);
        manage.Enabled=ClearPrivacyWebsiteData is not null;
        tracking.CheckedChanged+=(_,_)=>{
            _prefs.PreventCrossSiteTracking=tracking.Checked;
            Apply();
            if(PrivacyTrackingApplied?.Invoke()==false)
                _status.Text="This WebKit build did not apply tracking prevention.";
        };
        SearchRow("Website tracking:",tracking);
        var maskInfo=new Label {Text="Hide IP address from trackers (unavailable)",AccessibleName="Hide IP address from trackers: unavailable",
            Tag="PrivacyHint",Width=Px(480),TextAlign=ContentAlignment.MiddleLeft};
        SearchRow("Hide IP address:",maskInfo,24,10);
        PrivacyNote("Scarfari does not include an IP-masking relay.\nCross-site tracking prevention does not hide your IP address.",42);
        SearchRow("Website data:",manage,25,13);
        var privateInfo=new Label {Text="Require password to view locked tabs (unavailable)",
            AccessibleName="Require password to view locked tabs: unavailable",Tag="PrivacyHint",
            Width=Px(485),TextAlign=ContentAlignment.MiddleLeft};
        SearchRow("Private Browsing:",privateInfo,24,11);
        ColorPrivacyRows();
    }

    private void ColorPrivacyRows()
    {
        var quiet=SystemInformation.HighContrast?SystemColors.WindowText:Light?Color.FromArgb(89,89,89):Color.FromArgb(174,174,174);
        foreach (var label in _rows.Controls.OfType<Label>())label.ForeColor=label.Tag is "PrivacyHint"?quiet:Ink;
        foreach (var toggle in _rows.Controls.OfType<CheckBox>())toggle.ForeColor=Ink;
    }

    private void ShowPrivacyAbout()=>ScarfariDialog.Notice(this,
        "Cross-site tracking prevention uses WebKit. Private tabs use separate temporary storage with tracking prevention on. The regular website store is shared by normal Scarfari windows. Clearing website data does not clear bookmarks or history. Scarfari does not provide an IP-masking relay or password-locked private tabs.","About Scarfari & Privacy");

    private void ShowPrivacyWebsiteData()
    {
        if(ClearPrivacyWebsiteData is not {} clear)return;
        bool busy=false;
        using var dialog=new Form {Text="Manage Website Data",ClientSize=new Size(510,277),
            StartPosition=FormStartPosition.CenterParent,BackColor=BackColor,ForeColor=Ink,Font=Font};
        var intro=new Label {Text="Clear selected data across all websites in this Scarfari profile. Private tabs are not affected.",
            Location=new Point(20,14),Size=new Size(470,44)};
        var kinds=new CheckedListBox {AccessibleName="Website data to remove",Location=new Point(20,64),
            Size=new Size(470,74),CheckOnClick=true,BackColor=Field,ForeColor=Ink};
        kinds.Items.AddRange(new object[]{"Cookies (signs you out of sites)","Site storage (removes local site data and credentials)","Browser cache"});
        var detail=new Label {Text="Close any tabs you donΓÇÖt want to write website data again after clearing.",
            Location=new Point(20,149),Size=new Size(470,42),ForeColor=Subtle};
        var state=new Label {Location=new Point(20,195),Size=new Size(470,42),AccessibleName="Website data removal status"};
        var remove=ActionButton("Clear Selected",()=>{});remove.SetBounds(362,235,128,28);remove.Enabled=false;
        var done=ActionButton("Done",()=>dialog.Close());done.SetBounds(263,235,91,28);done.DialogResult=DialogResult.Cancel;
        kinds.ItemCheck+=(_,e)=>remove.Enabled=kinds.CheckedIndices.Cast<int>().Any(i=>i!=e.Index) || e.NewValue==CheckState.Checked;
        dialog.FormClosing+=(_,e)=>{if(busy)e.Cancel=true;};
        remove.Click+=async(_,_ )=>{
            if(busy)return;
            var selected=kinds.CheckedIndices.Cast<int>().Aggregate(PrivacyDataKinds.None,(bits,i)=>bits|(PrivacyDataKinds)(1<<i));
            if(selected==PrivacyDataKinds.None)return;
            if(!ConfirmPrivacyRemoval(dialog,selected))return;
            busy=true;kinds.Enabled=remove.Enabled=done.Enabled=false;
            state.Text="Clearing selected website dataΓÇª";
            try{
                await clear(selected);
                if(dialog.IsDisposed)return;
                foreach(var index in kinds.CheckedIndices.Cast<int>().ToArray())kinds.SetItemChecked(index,false);
                state.Text="Selected website data cleared.";
            }catch(Exception e) when(e is TimeoutException or EntryPointNotFoundException or InvalidOperationException){
                if(!dialog.IsDisposed)state.Text="CouldnΓÇÖt confirm every item was cleared.";
            }finally{
                busy=false;
                if(!dialog.IsDisposed){kinds.Enabled=done.Enabled=true;remove.Enabled=kinds.CheckedIndices.Count>0;}
            }
        };
        dialog.Controls.AddRange([intro,kinds,detail,state,done,remove]);dialog.CancelButton=done;
        ScarfariDialog.Attach(dialog);dialog.ShowDialog(this);
    }

    private bool ConfirmPrivacyRemoval(Form owner,PrivacyDataKinds selected)
    {
        using var prompt=new Form {Text="Clear Website Data?",ClientSize=new Size(449,144),
            StartPosition=FormStartPosition.CenterParent,BackColor=BackColor,ForeColor=Ink,Font=Font};
        string selectedNames=string.Join(", ",new[]{
            (PrivacyDataKinds.Cookies,"cookies"),(PrivacyDataKinds.SiteStorage,"site storage"),(PrivacyDataKinds.Cache,"browser cache")
        }.Where(x=>selected.HasFlag(x.Item1)).Select(x=>x.Item2));
        var msg=new Label{Text=$"Remove {selectedNames} for all websites in this Scarfari profile? This canΓÇÖt be undone.",
            Location=new Point(20,17),Size=new Size(409,73)};
        var yes=ActionButton("Clear Data",()=>prompt.DialogResult=DialogResult.OK);yes.SetBounds(315,100,114,29);
        var no=ActionButton("Cancel",()=>prompt.DialogResult=DialogResult.Cancel);no.SetBounds(212,100,95,29);
        prompt.Controls.AddRange([msg,no,yes]);prompt.AcceptButton=no;prompt.CancelButton=no;
        ScarfariDialog.Attach(prompt);
        return prompt.ShowDialog(owner)==DialogResult.OK;
    }
}

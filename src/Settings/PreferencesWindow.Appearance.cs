internal sealed partial class PreferencesWindow
{
    private void ConfigureAppearanceFrame()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(482));
        _body.Padding=new Padding(0,Px(16),0,0);
        _rows.ColumnStyles[0].Width=Px(300);
        _rows.ColumnStyles[1].Width=Px(504);
    }

    private void AddAppearanceRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        const int rail=347;
        var preview=new TintPreview(_prefs){Width=Px(rail),AccessibleName="Live window tint preview"};
        var modes=new AppearanceModeCards(_prefs.WindowAppearance){Width=Px(rail)};
        modes.ModeChanged+=(_,_)=>{
            _prefs.WindowAppearance=modes.Mode;
            RefreshTheme();
            preview.Invalidate();
            Apply();
        };
        SearchRow("Window appearance:",modes,91);

        var tint=new GlassSettingsSlider {
            Minimum=0,Maximum=100,Value=Math.Clamp(_prefs.GlassTint,0,100),
            SmallChange=1,LargeChange=10,TickStyle=TickStyle.None,AutoSize=false,
            AccessibleName="Glass tint strength",Dock=DockStyle.Fill
        };
        var amount=new Label {Text=$"{tint.Value}%",Dock=DockStyle.Right,Width=Px(51),TextAlign=ContentAlignment.MiddleRight};
        var controls=new Panel {Width=Px(rail)};
        controls.Controls.Add(tint);
        controls.Controls.Add(amount);
        tint.ValueChanged+=(_,_)=>{
            _prefs.GlassTint=tint.Value;
            amount.Text=$"{tint.Value}%";
            preview.Invalidate();
            _tintSave.Stop();
            _tintSave.Start();
        };
        SearchRow("Glass tint:",controls,27,12);
        SearchRow("Live preview:",preview,78,4);

        var rounding=new CheckBox {Text="Round window corners",AccessibleName="Round window corners",
            Checked=_prefs.RoundedCorners,Width=Px(rail)};
        rounding.CheckedChanged+=(_,_)=>{
            _prefs.RoundedCorners=rounding.Checked;
            UpdateRegion();
            preview.Invalidate();
            Apply();
        };
        SearchRow("Window shape:",rounding,25,10);
        var windowControls=new GlassSettingsChoice {Compact=true, Width=Px(rail), BackColor=Field, ForeColor=Ink,
            AccessibleName="Window controls layout"};
        windowControls.Items.AddRange(BrowserPreferences.WindowControlChoices);
        windowControls.SelectedIndex=_prefs.WindowControlIndex;
        windowControls.SelectedIndexChanged+=(_,_)=>{
            if(windowControls.SelectedIndex<0)return;
            _prefs.WindowControls=BrowserPreferences.WindowControlChoices[windowControls.SelectedIndex];
            preview.Invalidate(); Apply();
        };
        SearchRow("Window controls:",windowControls,27,5);

        var advanced=ActionButton("Open Appearance Controls...",_openAppearance);
        advanced.Width=Px(212);
        SearchRow("",advanced,27,12);
        var hint=new Label {Text="Changes Scarfari's windows, not the websites you visit.",Tag="AppearanceHint",
            Width=Px(430),Font=_status.Font,TextAlign=ContentAlignment.MiddleLeft};
        SearchRow("",hint,19,5);
        ColorAppearanceRows();
    }

    private void ColorAppearanceRows()
    {
        var quiet=SystemInformation.HighContrast?SystemColors.WindowText:
            Light?Color.FromArgb(89,89,89):Color.FromArgb(174,174,174);
        foreach(var label in _rows.Controls.OfType<Label>())
            label.ForeColor=label.Tag is "AppearanceHint"?quiet:Ink;
        foreach(var check in _rows.Controls.OfType<CheckBox>())check.ForeColor=Ink;
        foreach(var choice in _rows.Controls.OfType<GlassSettingsChoice>()){choice.BackColor=Field;choice.ForeColor=Ink;choice.Invalidate();}
        foreach(var pane in _rows.Controls.OfType<Panel>())
            if(pane is not AppearanceModeCards){
                pane.BackColor=BackColor;
                foreach(var label in pane.Controls.OfType<Label>())label.ForeColor=Ink;
            }
    }
}

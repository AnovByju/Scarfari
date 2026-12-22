internal sealed partial class PreferencesWindow
{
    private void ConfigureSecurityFrame()
    {
        int Px(int value)=>LogicalToDeviceUnits(value);
        PaneSize=new Size(Px(834),Px(235));
        _body.Padding=new Padding(0,Px(14),0,0);
        _rows.ColumnStyles[0].Width=Px(325);
        _rows.ColumnStyles[1].Width=Px(475);
    }

    private void AddSecurityRows()
    {
        int Px(int value)=>LogicalToDeviceUnits(value);
        void Option(string label,string title,bool value,Action<bool> set,int top=0)
        {
            var check=new CheckBox {Text=title,AccessibleName=title,Checked=value,Width=Px(465)};
            check.CheckedChanged+=(_,_)=>{set(check.Checked);Apply();};
            SearchRow(label,check,25,top);
        }
        void Hint(string detail,int height=20)
        {
            var hint=new Label {Text=detail,Width=Px(450),Font=_status.Font,
                Padding=new Padding(Px(20),0,0,0),ForeColor=Subtle,Tag="SecurityHint"};
            SearchRow("",hint,height);
        }
        var unsupported=new Label{Text="Fraudulent website warnings unavailable",AccessibleName="Fraudulent website warnings unavailable",
            Width=Px(455),Padding=new Padding(Px(20),0,0,0),TextAlign=ContentAlignment.MiddleLeft,Tag="SecurityHint"};
        unsupported.Paint+=(_,e)=>{
            var d=Px(12);
            using var pen=new Pen(SystemInformation.HighContrast?SystemColors.GrayText:Subtle);
            e.Graphics.DrawRectangle(pen,1,(unsupported.Height-d)/2,d,d);
        };
        SearchRow("Fraudulent sites:",unsupported,25);
        Hint("This WebKit build does not include a phishing reputation service.");
        Option("Web content:","Enable JavaScript",_prefs.JavaScriptEnabled,b=>_prefs.JavaScriptEnabled=b,3);
        Option("Non-secure connections:","Warn before opening websites over HTTP",_prefs.WarnOnHttp,b=>_prefs.WarnOnHttp=b,6);
    }

    private void ColorSecurityRows()
    {
        foreach(Control cell in _rows.Controls)
            cell.ForeColor=cell.Tag is "SecurityHint"?Subtle:Ink;
    }

    private bool CheckSecurityLayout()
    {
        SelectCategory("Security");
        var checks=_rows.Controls.OfType<CheckBox>().ToArray();
        if(checks.Length!=2 || checks[0].Text!="Enable JavaScript" ||
            checks[1].Text!="Warn before opening websites over HTTP" ||
            checks.Any(x=>!x.Enabled) || !_rows.Controls.OfType<Label>().Any(x=>x.Text.Contains("reputation service")))return false;
        bool js=checks[0].Checked,http=checks[1].Checked;
        try {
            checks[0].Checked=!js;checks[1].Checked=!http;
            return _prefs.JavaScriptEnabled==!js && _prefs.WarnOnHttp==!http &&
                HttpSecurityNavigation.IsHttp(new Uri("http://example.test/a")) &&
                !HttpSecurityNavigation.IsHttp(new Uri("https://example.test/a"));
        } finally {
            checks[0].Checked=js;checks[1].Checked=http;
        }
    }
}

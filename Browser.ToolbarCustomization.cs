internal readonly record struct ToolbarChoices(bool AlwaysShowDownloads,bool Share,bool NewTab,bool AllTabs)
{
    internal static ToolbarChoices Defaults => new(true,false,true,true);
}

internal sealed class CustomizeToolbarDialog : Form
{
    private readonly GlassSettingsChoice _downloads=new() { AccessibleName="Downloads button visibility",Dock=DockStyle.Fill };
    private readonly CheckBox _copy=new() { Text="Share (copies page link)",AutoSize=true };
    private readonly CheckBox _new=new() { Text="New Tab",AutoSize=true };
    private readonly CheckBox _all=new() { Text="All Tabs",AutoSize=true };
    internal ToolbarChoices Choices => new(_downloads.SelectedIndex==0,_copy.Checked,_new.Checked,_all.Checked);

    internal CustomizeToolbarDialog(ToolbarChoices current,ChromePalette palette)
    {
        Text="Customize Toolbar";
        AccessibleName=Text;
        StartPosition=FormStartPosition.CenterParent;
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Segoe UI",10);
        ClientSize=new Size(434,283);
        BackColor=SystemInformation.HighContrast?SystemColors.Window:palette.Frame;
        ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:palette.Ink;
        var content=new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(18,12,18,7), ColumnCount=2 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,120));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Label Label(string text)=>new(){Text=text,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,4,8,2)};
        _downloads.Items.AddRange(new object[]{"Always","When there are downloads"});
        content.Controls.Add(Label("Downloads"),0,0);
        content.Controls.Add(_downloads,1,0);
        var hint=Label("The button follows this session’s Downloads list.");
        hint.ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:palette.Muted;
        content.Controls.Add(hint,1,1);
        content.Controls.Add(Label("Toolbar buttons"),0,2);
        var options=new FlowLayoutPanel {FlowDirection=FlowDirection.TopDown,WrapContents=false,Dock=DockStyle.Fill,AutoSize=true,Padding=new Padding(1,0,0,0)};
        options.Controls.AddRange([_copy,_new,_all]);
        content.Controls.Add(options,1,2);
        content.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute,47));
        content.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var footer=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=51,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(12,4,12,4)};
        var done=new GlassSettingsButton {Text="Done",Primary=true,DialogResult=DialogResult.OK,Width=77,Height=33};
        var cancel=new GlassSettingsButton {Text="Cancel",DialogResult=DialogResult.Cancel,Width=81,Height=33};
        var reset=new GlassSettingsButton {Text="Restore Defaults",Width=126,Height=33};
        reset.Click+=(_,_)=>Apply(ToolbarChoices.Defaults);
        footer.Controls.AddRange([done,cancel,reset]);
        Controls.Add(content);
        Controls.Add(footer);
        AcceptButton=done;
        CancelButton=cancel;
        Apply(current);
        ScarfariDialog.Attach(this);
    }

    private void Apply(ToolbarChoices choices)
    {
        _downloads.SelectedIndex=choices.AlwaysShowDownloads?0:1;
        _copy.Checked=choices.Share;
        _new.Checked=choices.NewTab;
        _all.Checked=choices.AllTabs;
    }
}

internal sealed partial class Browser
{
    private void InitializeToolbarCustomization()
    {
        if (_downloads is { } model) model.AvailabilityChanged+=ApplyToolbarCustomization;
        _toolbar.ConfigureCustomization(OpenToolbarCustomization,ShowDownloadsFromToolbarMenu);
        ApplyToolbarCustomization();
    }

    private void ApplyToolbarCustomization()
    {
        if (!_closing && !_toolbar.IsDisposed)
            _toolbar.ApplyCustomization(_preferences.ToolbarChoices,_downloads?.HasRows==true);
    }

    private void OpenToolbarCustomization()
    {
        if (_closing || IsDisposed || Disposing) return;
        if (_fullscreen) RevealFromFullscreenEdge();
        _suggestions.Dismiss();
        using var dialog=new CustomizeToolbarDialog(_preferences.ToolbarChoices,_toolbar.Palette);
        if (dialog.ShowDialog(this)!=DialogResult.OK) return;
        _preferences.StoreToolbarChoices(dialog.Choices);
        ApplyToolbarCustomization();
        try { SavePreferences(); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            ScarfariDialog.Notice(this,"These changes apply for this window but couldn't be saved.","Customize Toolbar");
        }
    }

    private void ShowDownloadsFromToolbarMenu()
    {
        if (_closing || _downloads is null) return;
        _suggestions.Dismiss();
        _downloads.Toggle(_toolbar.DownloadAnchor);
    }

    private bool HandleToolbarContextMenu(ref Message message)
    {
        if (_closing || _toolbar is not {Visible:true,IsHandleCreated:true} || message.Msg!=0x007B || message.LParam==-1)
            return false;
        var screen=WindowChrome.ScreenPoint(message.LParam);
        if (!_toolbar.ClientRectangle.Contains(_toolbar.PointToClient(screen))) return false;
        _toolbar.ShowCustomizationMenu(screen);
        message.Result=0;
        return true;
    }
}

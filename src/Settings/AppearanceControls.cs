using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal readonly record struct AppearanceLook(string Theme,int Tint,int Refraction,int Outline,int Chromatic,string StartChrome="Safari")
{
    internal const int DefaultTint=69;
    internal const int DefaultChromatic=24;
    internal static AppearanceLook Default => new("Automatic",DefaultTint,50,50,DefaultChromatic);
}

internal sealed class AppearanceControls : Form
{
    private static readonly string[] Presets=["Keep saved look","Clear Safari Glass","Balanced Glass","Frosted Glass","Prismatic Glass","Custom"];
    private static readonly int[] LevelValues=[0,25,50,75,100];
    private static readonly string[] LevelNames=["Off (0%)","Subtle (25%)","Medium (50%)","Strong (75%)","Maximum (100%)","Custom"];
    private readonly AppearanceLook _saved;
    private readonly ComboBox _preset=new GlassSettingsChoice(){DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Appearance preset"};
    private readonly List<ComboBox> _levels=[];
    // Mode cards share the same appearance selection as the Settings window.
    private readonly Action<AppearanceLook?> _preview;
    private readonly Action<AppearanceLook> _apply;
    private readonly ComboBox _startChrome=new GlassSettingsChoice(){DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Start Page top bar"};
    private readonly AppearanceModeCards _theme;
    private readonly TrackBar _tint=Slider("Glass tint"),_edge=Slider("Edge refraction"),_outline=Slider("Glass outline"),_chromatic=Slider("Chromatic aberration");
    private readonly Label[] _values=[new(),new(),new(),new()];
    private readonly Label _note=new(){AutoSize=true,Text="Preview on Scarfari. Apply saves this look for future updates."};
    private readonly Button _save=new GlassSettingsButton(){Text="Apply",Primary=true},_cancel=new GlassSettingsButton(){Text="Cancel"},_reset=new GlassSettingsButton(){Text="Reset"};
    private bool _setting,_committed;
    private AppearanceLook Look => new(_theme.Mode,_tint.Value,_edge.Value,_outline.Value,_chromatic.Value,_startChrome.SelectedIndex==1?"Tinted":"Safari");

    internal AppearanceControls(AppearanceLook current,Action<AppearanceLook?> preview,Action<AppearanceLook> apply)
    {
        _saved=current;_preview=preview;_apply=apply;_theme=new(current.Theme);
        Text="Scarfari Appearance";AccessibleName=Text;AutoScaleMode=AutoScaleMode.Dpi;Font=new Font("Segoe UI",10);
        DoubleBuffered=true;ClientSize=new Size(640,572);FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;
        var title=new Label{Text="Appearance",Dock=DockStyle.Top,Height=37,TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI Semibold",11)};
        title.MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(Handle,0xa1,2,0);}};
        var table=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=2,Padding=new Padding(20,4,20,2)};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,148));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var sample=new Sample(()=>Look){Dock=DockStyle.Top,Height=107,AccessibleName="Live appearance preview"};
        table.Controls.Add(sample,0,table.RowCount++);table.SetColumnSpan(sample,2);
        _preset.Items.AddRange(Presets);
        Row(table,"Try a look",_preset);
        Row(table,"Window appearance",_theme);
        _startChrome.Items.AddRange(["Safari Glass","Previous look"]);
        Row(table,"Start Page top bar",_startChrome);
        Row(table,"Glass tint",TrackRow(_tint,_values[0]));
        Row(table,"Edge refraction",TrackRow(_edge,_values[1]));
        Row(table,"Glass outline",TrackRow(_outline,_values[2]));
        Row(table,"Chromatic aberration",TrackRow(_chromatic,_values[3]));
        _note.Padding=new Padding(0,7,0,4);table.Controls.Add(_note,0,table.RowCount++);table.SetColumnSpan(_note,2);
        var footer=new FlowLayoutPanel{FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Bottom,Height=44,Padding=new Padding(9,2,16,4)};
        foreach(var button in new[]{_save,_cancel,_reset}){
            button.Size=new Size(79,30);button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;footer.Controls.Add(button);
        }
        Controls.AddRange([table,footer,title]);ScarfariDialog.Lights(this,title,"Close and cancel");
        AcceptButton=_save;CancelButton=_cancel;
        _save.Click+=(_,_)=>Commit();_cancel.Click+=(_,_)=>Close();
        _reset.Click+=(_,_)=>{Set(AppearanceLook.Default);Changed();};
        _preset.SelectedIndexChanged+=(_,_)=>{
            if(!_setting && _preset.SelectedIndex is >=0 and <=4){ Set(Preset(_preset.SelectedIndex));Changed(); }
        };
        _theme.ModeChanged+=(_,_)=>Changed();_startChrome.SelectedIndexChanged+=(_,_)=>Changed();
        foreach(var slider in new[]{_tint,_edge,_outline,_chromatic}) slider.ValueChanged+=(_,_)=>Changed();
        Set(current);SyncLabels();Recolor();
    }
    private static TrackBar Slider(string name)=>new GlassSettingsSlider(){AccessibleName=name,Minimum=0,Maximum=100,TickStyle=TickStyle.None,
        Height=26,AutoSize=false,SmallChange=1,LargeChange=10,Dock=DockStyle.Fill};
    private Control TrackRow(TrackBar track,Label label){
        var choice=new GlassSettingsChoice{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=track.AccessibleName+" options",Dock=DockStyle.Fill};
        choice.Items.AddRange(LevelNames);
        _levels.Add(choice);
        choice.SelectedIndexChanged+=(_,_)=>{
            if(!_setting && choice.SelectedIndex is >=0 and <5)track.Value=LevelValues[choice.SelectedIndex];
        };
        label.Dock=DockStyle.Fill;label.TextAlign=ContentAlignment.MiddleRight;
        var panel=new TableLayoutPanel{Height=31,ColumnCount=3,RowCount=1,Margin=Padding.Empty,Padding=Padding.Empty};
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,139));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,45));
        choice.Margin=new Padding(0,1,7,0);track.Margin=new Padding(0,1,0,0);label.Margin=Padding.Empty;
        panel.Controls.Add(choice,0,0);panel.Controls.Add(track,1,0);panel.Controls.Add(label,2,0);
        return panel;
    }
    private AppearanceLook Preset(int index) => index switch {
        1 => new(_saved.Theme,72,36,27,12,"Safari"),
        2 => AppearanceLook.Default with {Theme=_saved.Theme},
        3 => new(_saved.Theme,100,20,55,8,"Tinted"),
        4 => new(_saved.Theme,88,78,58,68,"Safari"),
        _ => _saved
    };
    private void SyncLabels()
    {
        bool previous=_setting;_setting=true;
        try{
            int[] amounts=[_tint.Value,_edge.Value,_outline.Value,_chromatic.Value];
            for(int i=0;i<_levels.Count;i++){
                int at=Array.IndexOf(LevelValues,amounts[i]);
                _levels[i].SelectedIndex=at<0?5:at;
            }
            int matching=Enumerable.Range(0,5).FirstOrDefault(i=>Preset(i)==Look,-1);
            _preset.SelectedIndex=matching<0?5:matching;
        }finally{_setting=previous;}
    }
    private static void Row(TableLayoutPanel table,string caption,Control control){
        int i=table.RowCount++;table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var label=new Label{Text=caption,TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Fill,Margin=new Padding(0,1,0,1)};
        control.Dock=DockStyle.Top;control.Margin=new Padding(0,3,0,3);table.Controls.Add(label,0,i);table.Controls.Add(control,1,i);
    }
    private void Set(AppearanceLook look)
    {
        _setting=true;
        try{
            _theme.Mode=look.Theme;
            _startChrome.SelectedIndex=look.StartChrome=="Tinted"?1:0;
            _tint.Value=look.Tint;_edge.Value=look.Refraction;_outline.Value=look.Outline;_chromatic.Value=look.Chromatic;
        }finally{_setting=false;}
    }
    private void Changed(){if(!_setting){SyncLabels();_preview(Look);Recolor();}}
    private bool? _paintedLight;
    private void Recolor()
    {
        bool light=ThemeCrossfade.SettingsLight(Look.Theme);
        bool change=_paintedLight is bool former && former!=light;
        _paintedLight=light;
        ThemeCrossfade.Change(change,()=>CommitColors(light),this);
    }
    private void CommitColors(bool light)
    {
        bool high=SystemInformation.HighContrast;
        BackColor=high?SystemColors.Window:ThemeCrossfade.SettingsCanvas(light);
        ForeColor=high?SystemColors.WindowText:ThemeCrossfade.SettingsInk(light);
        foreach(var combo in _levels.Concat(new[]{_preset,_startChrome})){combo.BackColor=BackColor;combo.ForeColor=ForeColor;}
        _note.ForeColor=high?SystemColors.WindowText:light?Color.FromArgb(71,83,103):Color.FromArgb(180,189,205);
        _values[0].Text=$"{_tint.Value}%";_values[1].Text=$"{_edge.Value}%";_values[2].Text=$"{_outline.Value}%";_values[3].Text=$"{_chromatic.Value}%";
        _save.BackColor=LiquidMaterial.SelectionSolid(light);_save.ForeColor=high?SystemColors.HighlightText:Color.White;
        _cancel.BackColor=_reset.BackColor=high?SystemColors.Control:light?Color.FromArgb(226,233,242):Color.FromArgb(52,56,66);
        Invalidate(true);
    }
    internal void SetSlidersForCheck(int tint,int refraction,int outline,int chromatic)
    { Set(Look with{Tint=tint,Refraction=refraction,Outline=outline,Chromatic=chromatic});Changed(); }
    internal void ChoosePresetForCheck(int index)=>_preset.SelectedIndex=index;
    internal void ChooseLevelForCheck(int row,int index)=>_levels[row].SelectedIndex=index;
    internal void SelectPreviousForCheck()=>_startChrome.SelectedIndex=1;
    internal void ApplyForCheck()=>_save.PerformClick();
    private void Commit()
    {
        try{_apply(Look);_committed=true;Close();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){_note.Text="Couldn’t save these settings. Try Apply again, or Cancel.";}
    }
    protected override void OnFormClosing(FormClosingEventArgs e){base.OnFormClosing(e);if(!e.Cancel&&!_committed)_preview(null);}
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        if(!SystemInformation.HighContrast){using var shape=SafariSearchPopup.Round(ClientRectangle,LogicalToDeviceUnits(17));Region=new Region(shape);}
    }
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd,int msg,nint w,nint l);
    private sealed class Sample(Func<AppearanceLook> read):Control
    {
        private readonly PageRefraction _optics=new();
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<40||Height<28)return;
            var look=read();var box=Rectangle.Inflate(ClientRectangle,-2,-2);
            var palette=ChromePalette.Window(Color.FromArgb(168,185,236),false,false,look.StartChrome=="Safari"?"Light":look.Theme,look.Tint);
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using var silhouette=SafariSearchPopup.Round(box,LogicalToDeviceUnits(13));
            var state=g.Save();g.SetClip(silhouette);
            if(SystemInformation.HighContrast)g.FillRectangle(SystemBrushes.Window,box);
            else StartWallpaper.Paint(g,box,box,HomeAppearance.Pastel);
            StartWallpaper.PaintToolbar(g,box,new Rectangle(box.Left,box.Top,box.Width,LogicalToDeviceUnits(37)),HomeAppearance.Pastel,palette,look.StartChrome!="Safari",safariGlass:look.StartChrome=="Safari");
            var pill=new Rectangle(box.Left+box.Width/5,box.Top+5,box.Width*3/5,26);
            using var glass=SafariSearchPopup.Round(pill,pill.Height/2);
            using(var tint=LiquidMaterial.Tint(pill,palette,true))g.FillPath(tint,glass);
            _optics.Refresh(0,box.Width,false,true,HomeAppearance.Pastel);
            if(_optics.Texture(pill) is {} texture){
                var token=g.Save();g.SetClip(glass,CombineMode.Intersect);g.DrawImage(texture,pill);g.Restore(token);
            }
            LiquidMaterial.Rim(g,glass,pill,palette);
            TextRenderer.DrawText(g,"Search or enter website name",Font,pill,palette.Ink,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            g.Restore(state);
        }
        protected override void Dispose(bool disposing){if(disposing)_optics.Dispose();base.Dispose(disposing);}
    }
}

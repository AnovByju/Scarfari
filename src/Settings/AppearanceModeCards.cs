using System.Drawing.Drawing2D;

internal sealed class AppearanceModeCards : FlowLayoutPanel
{
    internal static readonly string[] Values=["Light","Dark","Automatic"];
    private readonly ModeCard[] _cards;
    private bool _setting;
    internal event EventHandler? ModeChanged;
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Mode
    {
        get => _cards.FirstOrDefault(c=>c.Checked)?.Mode ?? "Automatic";
        set {
            _setting=true;
            try { (_cards.FirstOrDefault(c=>c.Mode==value) ?? _cards[2]).Checked=true; }
            finally {_setting=false;}
        }
    }

    internal AppearanceModeCards(string mode)
    {
        AccessibleName="Window appearance";AccessibleRole=AccessibleRole.Grouping;
        AutoSize=false;WrapContents=false;TabStop=false;FlowDirection=FlowDirection.LeftToRight;
        Height=90;BackColor=Color.Transparent;
        _cards=Values.Select(m=>new ModeCard(m)).ToArray();
        foreach(var card in _cards){
            card.CheckedChanged+=(_,_)=>{card.Invalidate();if(card.Checked && !_setting)ModeChanged?.Invoke(this,EventArgs.Empty);};
            Controls.Add(card);
        }
        Mode=mode;
    }
    internal void ClickForCheck(string mode)=>_cards.Single(c=>c.Mode==mode).AccessibilityObject.DoDefaultAction();

    private sealed class ModeCard : RadioButton
    {
        internal string Mode {get;}
        internal ModeCard(string mode)
        {
            Mode=mode;
            Text=mode=="Automatic"?"Auto":mode;
            AccessibleName=mode=="Automatic"?"Auto (follow Windows)":mode;
            AccessibleDescription="Choose "+Text+" appearance";
            AccessibleRole=AccessibleRole.RadioButton;
            AutoSize=false;UseVisualStyleBackColor=false;Size=new(104,85);
            Margin=new Padding(0,0,9,0);
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
            BackColor=Color.Transparent;
            GotFocus+=(_,_)=>Invalidate();LostFocus+=(_,_)=>Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(FindForm()?.BackColor ?? SystemColors.Window);
            var preview=new Rectangle(3,4,Width-6,Math.Max(30,Height-24));
            var label=new Rectangle(0,preview.Bottom+3,Width,Height-preview.Bottom-3);
            var colors=SystemInformation.HighContrast;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using var outline=SafariSearchPopup.Round(preview,Math.Max(3,LogicalToDeviceUnits(7)));
            if(colors){
                using var solid=new SolidBrush(SystemColors.Window);
                g.FillPath(solid,outline);
                TextRenderer.DrawText(g,Text,Font,preview,SystemColors.WindowText,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }else{
                var save=g.Save();
                g.SetClip(outline);
                var state=g.Save();
                g.TranslateTransform(preview.X,preview.Y);
                g.ScaleTransform(preview.Width/100f,preview.Height/66f);
                using(var wall=new LinearGradientBrush(new Rectangle(0,0,100,66),Color.FromArgb(0,89,162),Color.FromArgb(42,12,53),20))g.FillRectangle(wall,0,0,100,66);
                using(var rose=new SolidBrush(Color.FromArgb(213,17,67))){
                    using var path=new GraphicsPath();
                    path.AddBezier(0,33,28,26,38,8,67,39);
                    path.AddBezier(67,39,81,47,92,33,110,29);
                    path.AddLine(110,29,110,70);path.AddLine(110,70,0,70);path.CloseFigure();g.FillPath(rose,path);
                }
                using(var floor=new LinearGradientBrush(new Rectangle(0,38,100,31),Color.FromArgb(10,24,64),Color.FromArgb(73,17,48),0f))
                    g.FillPolygon(floor,new Point[]{new(0,58),new(23,50),new(50,51),new(84,39),new(100,44),new(100,68),new(0,68)});
                if(Mode=="Automatic"){
                    var half=g.Save();g.IntersectClip(new Rectangle(0,0,50,66));DrawWindows(g,false);g.Restore(half);
                    half=g.Save();g.IntersectClip(new Rectangle(50,0,50,66));DrawWindows(g,true);g.Restore(half);
                    using var line=new Pen(Color.FromArgb(102,231,234,255),1);
                    g.DrawLine(line,50,1,50,65);
                }else DrawWindows(g,Mode=="Dark");
                g.Restore(state);g.Restore(save);
            }
            using var rim=new Pen(Checked ? (colors?SystemColors.Highlight:Color.FromArgb(35,116,247)) : (colors?SystemColors.WindowText:Color.FromArgb(100,58,64,80)), Checked?LogicalToDeviceUnits(2):1);
            g.DrawPath(rim,outline);
            TextRenderer.DrawText(g,Text,Font,label,colors?SystemColors.WindowText:(FindForm()?.ForeColor??SystemColors.WindowText),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(0,0,Width-1,Height-1));
        }

        private static void DrawWindows(Graphics g,bool dark)
        {
            PaintWindow(g,new Rectangle(5,10,46,20),dark,true);
            PaintWindow(g,new Rectangle(31,35,61,40),dark,false);
        }
        private static void PaintWindow(Graphics g,Rectangle r,bool dark,bool front)
        {
            using var card=SafariSearchPopup.Round(r,5);
            using var panel=new SolidBrush(dark?Color.FromArgb(32,32,44):Color.FromArgb(244,161,176));
            using var bar=new SolidBrush(dark?Color.FromArgb(52,57,76):Color.FromArgb(251,193,210));
            using var accent=new SolidBrush(Color.FromArgb(0,124,255));
            g.FillPath(panel,card);
            var state=g.Save();g.SetClip(card,CombineMode.Intersect);
            g.FillRectangle(bar,r.X,r.Y,r.Width,front?3:9);
            if(front)g.FillRectangle(accent,r.X+3,r.Y+4,r.Width-7,7);
            else{
                Color[] dots=[Color.FromArgb(252,100,96),Color.FromArgb(250,192,60),Color.FromArgb(79,199,94)];
                for(int i=0;i<3;i++){using var dot=new SolidBrush(dots[i]);g.FillEllipse(dot,r.X+6+12*i,r.Y+9,8,8);}
            }
            g.Restore(state);
        }
    }
}

using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal static class ScarfariDialog
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd,int message,nint w,nint l);

    internal static Panel Lights(Form window,Control title,string closeName,bool cancel=false)
    {
        var lights=SafariToolbar.CreateDialogTrafficLights(window,closeName,()=>{
            if(cancel && window.Modal)window.DialogResult=DialogResult.Cancel;
            else window.Close();
        });
        void Position(){
            int h=Math.Min(title.Height,window.LogicalToDeviceUnits(36));
            lights.SetBounds(window.LogicalToDeviceUnits(14),(title.Height-h)/2,
                window.LogicalToDeviceUnits(72),h);
            lights.BackColor=title.BackColor;
        }
        title.SizeChanged+=(_,_)=>Position();
        title.LocationChanged+=(_,_)=>Position();
        title.BackColorChanged+=(_,_)=>Position();
        window.DpiChanged+=(_,_)=>Position();
        title.Controls.Add(lights);
        Position();
        lights.BringToFront();
        return lights;
    }

    internal static void Attach(Form dialog)
    {
        var dialogSize=dialog.ClientSize;
        var padding=dialog.Padding;
        var accept=dialog.AcceptButton;var cancel=dialog.CancelButton;
        dialog.SuspendLayout();
        dialog.FormBorderStyle=FormBorderStyle.None;
        dialog.AutoScaleMode=AutoScaleMode.Dpi;
        dialog.AccessibleName=dialog.Text;
        dialog.ShowInTaskbar=false;
        dialog.MinimizeBox=dialog.MaximizeBox=false;
        dialog.Padding=Padding.Empty;
        var client=new Panel{Dock=DockStyle.Fill,Padding=padding};
        var former=dialog.Controls.Cast<Control>().ToArray();
        foreach(var control in former)client.Controls.Add(control);
        var title=new Label {Text=dialog.Text,Height=34,Dock=DockStyle.Top,TextAlign=ContentAlignment.MiddleCenter,
            Padding=new Padding(94,0,94,0),UseMnemonic=false};
        title.MouseDown+=(_,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            ReleaseCapture();SendMessage(dialog.Handle,0xA1,2,0);
        };
        dialog.Controls.Add(client);
        dialog.Controls.Add(title);
        dialog.AcceptButton=accept;dialog.CancelButton=cancel;
        dialog.ClientSize=new Size(dialogSize.Width,dialogSize.Height+title.Height);
        Lights(dialog,title,"Close "+dialog.Text,cancel:true);
        void Frame(){
            var old=dialog.Region;
            if(SystemInformation.HighContrast || dialog.ClientSize.Width<10 || dialog.ClientSize.Height<10)dialog.Region=null;
            else{
                using var shape=SafariSearchPopup.Round(dialog.ClientRectangle,dialog.LogicalToDeviceUnits(13));
                dialog.Region=new Region(shape);
            }
            old?.Dispose();
        }
        dialog.SizeChanged+=(_,_)=>Frame();
        Frame();
        dialog.ResumeLayout(true);
    }

    internal static void Notice(IWin32Window? owner,string message,string title)
    {
        var palette=owner is Form surface?GlassControlPaint.Palette(surface):ChromePalette.Window(null,false,false,BrowserPreferences.Load().WindowAppearance,69);
        using var dialog=new Form { Text=title,ClientSize=new Size(474,162),
            StartPosition=owner is null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,
            Font=new Font("Segoe UI",10),BackColor=SystemInformation.HighContrast?SystemColors.Window:palette.Frame,
            ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:palette.Ink };
        int bodyHeight=Math.Max(78,TextRenderer.MeasureText(message,dialog.Font,new Size(434,0),
            TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+10);
        dialog.ClientSize=new Size(474,bodyHeight+73);
        var info=new Label {Text=message,Location=new Point(20,13),Size=new Size(434,bodyHeight),UseMnemonic=false};
        var ok=new GlassSettingsButton{Text="OK",Primary=true,Location=new Point(365,bodyHeight+22),Size=new Size(89,32),DialogResult=DialogResult.OK};
        dialog.Controls.AddRange([info,ok]);dialog.AcceptButton=ok;dialog.CancelButton=ok;
        Attach(dialog);
        if(owner is null)dialog.ShowDialog();else dialog.ShowDialog(owner);
    }

    internal static bool Check(string report)
    {
        using var dialog=new Form {Text="Traffic-light fixture",ClientSize=new Size(440,126),BackColor=Color.FromArgb(29,29,29),ForeColor=Color.White};
        var button=new Button{Text="Done",Location=new Point(319,77),DialogResult=DialogResult.OK};
        dialog.Controls.Add(button);dialog.AcceptButton=button;
        Attach(dialog);dialog.CreateControl();dialog.PerformLayout();
        var lights=dialog.Controls.OfType<Label>().SelectMany(p=>p.Controls.OfType<Panel>()).Single(p=>p.AccessibleName=="Window controls");
        bool good=dialog.FormBorderStyle==FormBorderStyle.None && ReferenceEquals(dialog.AcceptButton,button) &&
            lights.Controls.OfType<Button>().Select(b=>b.Enabled).SequenceEqual([true,false,false]) &&
            lights.Controls.OfType<Button>().Select(b=>b.AccessibleName).SequenceEqual(["Close Traffic-light fixture","Minimize window","Enter full screen"]);
        if(!good)File.WriteAllText(Path.ChangeExtension(report,".dialog.txt"),$"border={dialog.FormBorderStyle}; accept={ReferenceEquals(dialog.AcceptButton,button)}; controls={string.Join(",",lights.Controls.OfType<Button>().Select(x=>x.AccessibleName+":"+x.Enabled))}");
        using var frame=new Bitmap(dialog.Width,dialog.Height);
        dialog.DrawToBitmap(frame,dialog.ClientRectangle);
        frame.Save(Path.ChangeExtension(report,".dialog.png"));
        return good;
    }
}
internal sealed partial class StartSurface
{
    private const string FavoriteDragFormat="Scarfari.StartFavorite";
    private string? _draggingFavorite;
    private TextBox? _renamingFavorite;
    internal event Action<string,string>? FavoriteRenamed;
    internal event Action<string,string>? FavoriteMoved;
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool AllowEditFavorites {get;set;}=true;

    internal void BeginFavoriteRename(Button tile,string address)
    {
        if(!AllowEditFavorites || !tile.Visible || tile.Parent!=this)return;
        EndFavoriteRename();
        var editor=new TextBox {AccessibleName="Rename favorite",Text=tile.Text,MaxLength=85,
            TextAlign=HorizontalAlignment.Center,BackColor=EditorPalette.Face,ForeColor=EditorPalette.Ink,
            BorderStyle=BorderStyle.FixedSingle};
        _renamingFavorite=editor;
        int width=Math.Max(Px(66),tile.Width-Px(8));
        editor.SetBounds(tile.Left+(tile.Width-width)/2,tile.Bottom-Px(21),width,Px(21));
        void Finish(bool commit){
            if(_renamingFavorite!=editor)return;
            var name=editor.Text.Trim();
            EndFavoriteRename();
            if(commit && name.Length>0 && AllowEditFavorites && name!=tile.Text)
                FavoriteRenamed?.Invoke(address,name);
        }
        editor.KeyDown+=(_,e)=>{
            if(e.KeyCode is not (Keys.Enter or Keys.Escape))return;
            e.Handled=e.SuppressKeyPress=true;
            Finish(e.KeyCode==Keys.Enter);
            if(!tile.IsDisposed)tile.Focus();
            else if(!IsDisposed)_edit.Focus();
        };
        editor.LostFocus+=(_,_)=>Finish(commit:true);
        Controls.Add(editor);editor.BringToFront();editor.Focus();editor.SelectAll();
    }

    private void EndFavoriteRename()
    {
        if(_renamingFavorite is not {} editor)return;
        _renamingFavorite=null;
        Controls.Remove(editor);editor.Dispose();
    }

    internal void WireFavoriteTile(Button tile,string address)
    {
        Point? down=null;
        tile.AllowDrop=true;
        tile.MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left && AllowEditFavorites)down=e.Location;};
        tile.MouseUp+=(_,_)=>down=null;
        tile.MouseCaptureChanged+=(_,_)=>{if(!tile.Capture)down=null;};
        tile.MouseMove+=(_,e)=>{
            if(!AllowEditFavorites || e.Button!=MouseButtons.Left || down is not {} p)return;
            var trigger=new Rectangle(p.X-SystemInformation.DragSize.Width/2,p.Y-SystemInformation.DragSize.Height/2,
                SystemInformation.DragSize.Width,SystemInformation.DragSize.Height);
            if(trigger.Contains(e.Location))return;
            down=null;
            EndFavoriteRename();
            tile.Capture=false;
            _draggingFavorite=address;
            try{tile.DoDragDrop(new DataObject(FavoriteDragFormat,address),DragDropEffects.Move);}
            finally{_draggingFavorite=null;tile.Invalidate();}
        };
        bool ValidDrop(DragEventArgs e)=>AllowEditFavorites && _draggingFavorite is {} source &&
            source!=address && e.Data?.GetDataPresent(FavoriteDragFormat,autoConvert:false)==true;
        void Feedback(DragEventArgs e){e.Effect=ValidDrop(e)?DragDropEffects.Move:DragDropEffects.None;}
        tile.DragEnter+=(_,e)=>Feedback(e);
        tile.DragOver+=(_,e)=>Feedback(e);
        tile.DragDrop+=(_,e)=>{
            if(!ValidDrop(e) || _draggingFavorite is not {} source || IsDisposed)return;
            e.Effect=DragDropEffects.Move;
            BeginInvoke((Action)(()=>{if(AllowEditFavorites && !IsDisposed)FavoriteMoved?.Invoke(source,address);}));
        };
        tile.KeyDown+=(_,e)=>{
            if(e.KeyCode!=Keys.F2 || !AllowEditFavorites)return;
            e.Handled=e.SuppressKeyPress=true;
            BeginFavoriteRename(tile,address);
        };
    }
}

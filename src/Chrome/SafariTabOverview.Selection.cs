using System.Drawing.Drawing2D;

internal sealed partial class SafariTabOverview
{
    private readonly HashSet<object> _batchSelection=new(ReferenceEqualityComparer.Instance);
    private object? _batchAnchor;
    private Action<IReadOnlyList<object>>? _closeBatch;
    private Action? _dismissOverview;
    private FlowLayoutPanel _selectionBar=null!;
    private Label _selectionCount=null!;
    private OverviewAction _clearSelected=null!, _closeSelected=null!;
    private ContextMenuStrip _actions=null!;
    private bool _closingBatch;
    private bool IsBatchSelected(SafariOverviewEntry entry)=>_batchSelection.Contains(entry.Key);

    private void InitializeInput()
    {
        _selectionBar=new FlowLayoutPanel { FlowDirection=FlowDirection.LeftToRight,WrapContents=false,
            Visible=false,Margin=Padding.Empty,BackColor=Color.Transparent,AccessibleName="Selected tab actions" };
        _selectionCount=new Label { Padding=new Padding(1,0,3,0),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true };
        _clearSelected=new OverviewAction(this,"Clear",ClearBatch) { AccessibleName="Clear tab selection" };
        _closeSelected=new OverviewAction(this,"Close selected",CloseBatch) { AccessibleName="Close selected tabs" };
        _selectionBar.Controls.AddRange([_selectionCount,_clearSelected,_closeSelected]);
        Controls.Add(_selectionBar);
        _selectionBar.BringToFront();
        _actions=new ScarfariContextMenu(()=>Palette);
        var all=_actions.Items.Add("Select All Tabs",null,(_,_)=>SelectAllVisible());
        var clear=_actions.Items.Add("Clear Selection",null,(_,_)=>ClearBatch());
        _actions.Items.Add(new ToolStripSeparator());
        var close=_actions.Items.Add("Close Selected Tabs",null,(_,_)=>CloseBatch());
        _actions.Opening+=(_,e)=>{
            e.Cancel=_dismiss is not null || _closingBatch;
            all.Enabled=FilteredEntryCount>0;
            clear.Enabled=close.Enabled=_batchSelection.Count>0;
        };
        _grid.ContextMenuStrip=_actions;
        _grid.MouseDown+=OnBackgroundPressed;
        _heading.MouseDown+=OnBackgroundPressed;
        _empty.MouseDown+=OnBackgroundPressed;
        MouseDown+=OnBackgroundPressed;
    }

    internal void SetOverviewActions(Action dismiss,Action<IReadOnlyList<object>> close)
    { _dismissOverview=dismiss; _closeBatch=close; }

    private void OnBackgroundPressed(object? sender,MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left && _dismiss is null && !_closingBatch) _dismissOverview?.Invoke();
    }

    private void ActivateCard(SafariOverviewEntry? entry,Action activate,Keys keys)
    {
        if (_dismiss is not null || _closingBatch) return;
        bool control=(keys&Keys.Control)!=0, shift=(keys&Keys.Shift)!=0;
        if (entry is null || (!control && !shift)) { activate(); return; }
        var visible=_tiles.Select(t=>t.Entry).OfType<SafariOverviewEntry>().ToArray();
        int target=Array.FindIndex(visible,t=>ReferenceEquals(t.Key,entry.Key));
        if(target<0) return;
        if(shift){
            var anchor=_batchAnchor ?? visible.FirstOrDefault(t=>t.Selected)?.Key;
            int first=Array.FindIndex(visible,t=>ReferenceEquals(t.Key,anchor));
            if(first<0) first=target;
            if(!control)_batchSelection.Clear();
            for(int i=Math.Min(first,target);i<=Math.Max(first,target);i++) _batchSelection.Add(visible[i].Key);
            _batchAnchor=visible[first].Key;
        } else {
            if(!_batchSelection.Add(entry.Key))_batchSelection.Remove(entry.Key);
            _batchAnchor=entry.Key;
        }
        UpdateBatch();
    }

    private void SelectAllVisible()
    {
        if (_closingBatch || _dismiss is not null) return;
        foreach(var tile in _tiles) if(tile.Entry is { } entry) {
            _batchAnchor ??= entry.Key;
            _batchSelection.Add(entry.Key);
        }
        UpdateBatch();
    }
    private void ClearBatch()
    {
        if (_closingBatch) return;
        _batchSelection.Clear(); _batchAnchor=null;
        UpdateBatch();
    }
    private void PruneBatch()
    {
        var visible=new HashSet<object>(_tiles.Select(t=>t.Entry?.Key).OfType<object>(),ReferenceEqualityComparer.Instance);
        _batchSelection.RemoveWhere(key=>!visible.Contains(key));
        if (_batchAnchor is { } anchor && !visible.Contains(anchor)) _batchAnchor=null;
        UpdateBatch();
    }
    private void UpdateBatch()
    {
        _selectionCount.Text=string.Concat(_batchSelection.Count," selected");
        _selectionCount.ForeColor=Ink;
        _selectionBar.Visible=!_motionSurfaceActive && _batchSelection.Count>0;
        _heading.Visible=!_motionSurfaceActive && _batchSelection.Count==0;
        _closeSelected.Enabled=_clearSelected.Enabled=!_closingBatch;
        foreach(var tile in _tiles)tile.UpdateBatchState();
        PlaceSelectionBar(_heading.Left,_heading.Top,_heading.Width,_heading.Height);
    }
    private void PlaceSelectionBar(int x,int y,int width,int height)
    {
        if(_selectionBar is null)return;
        _selectionBar.SetBounds(x,y,width,height);
        _selectionCount.Size=new Size(Pi(71),height);
        _selectionCount.Margin=Padding.Empty;
        _clearSelected.Size=new Size(Pi(46),Math.Max(4,height-Pi(4)));
        _closeSelected.Size=new Size(Math.Max(Pi(73),Math.Min(Pi(116),width-Pi(122))),Math.Max(4,height-Pi(4)));
        _clearSelected.Margin=new Padding(0,Pi(2),Pi(3),0);
        _closeSelected.Margin=new Padding(0,Pi(2),0,0);
    }
    private void CloseBatch()
    {
        if(_closingBatch || _dismiss is not null || _batchSelection.Count==0) return;
        var closing=_entries.Where(IsBatchSelected).Select(e=>e.Key).ToArray();
        _closingBatch=true;
        UpdateBatch();
        try { _closeBatch?.Invoke(closing); }
        finally { _closingBatch=false; if(!IsDisposed)PruneBatch(); }
    }

    internal bool HandleOverviewKey(Keys key)
    {
        if (_dismiss is not null || _closingBatch) return false;
        if (key==(Keys.Control|Keys.Shift|Keys.A)) { ClearBatch(); return true; }
        if (key==(Keys.Control|Keys.A) && !_search.Input.Focused) { SelectAllVisible(); return true; }
        if (key==Keys.Escape && _search.Input.TextLength>0) { _search.Input.Clear(); return true; }
        if (key==Keys.Escape && _batchSelection.Count>0) { ClearBatch(); return true; }
        if ((key&Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down && !_search.Input.Focused) {
            int index=_tiles.FindIndex(t=>t.ContainsFocus);
            if(index<0 || _tiles.Count==0)return false;
            int cols=Math.Max(1,RenderedColumnCount);
            int delta=(key&Keys.KeyCode) switch { Keys.Left=>-1,Keys.Right=>1,Keys.Up=>-cols,_=>cols };
            int next=Math.Clamp(index+delta,0,_tiles.Count-1);
            var tile=_tiles[next];
            tile.Focus();
            _grid.ScrollControlIntoView(tile);
            if ((key&Keys.Shift)!=0 && tile.Entry is { } entry) ActivateCard(entry,entry.Activate,key);
            return true;
        }
        return false;
    }

    internal bool CheckPointerSelection()
    {
        if (_entries.Count!=2 || _tiles.Count!=3) return false;
        var one=_tiles[0].Entry!;
        var two=_tiles[1].Entry!;
        ActivateCard(one,one.Activate,Keys.Control);
        if(!IsBatchSelected(one) || IsBatchSelected(two))return false;
        ActivateCard(two,two.Activate,Keys.Shift);
        if(_batchSelection.Count!=2 || !_selectionBar.Visible)return false;
        ActivateCard(one,one.Activate,Keys.Control);
        if(_batchSelection.Count!=1 || IsBatchSelected(one) || !IsBatchSelected(two))return false;
        if(!HandleOverviewKey(Keys.Control|Keys.Shift|Keys.A) || _batchSelection.Count!=0)return false;
        SelectAllVisible();
        if(_batchSelection.Count!=2)return false;
        var old=_search.Input.Text;
        _search.Input.Text="scarfari-no-result-fixture";
        var filtered=_batchSelection.Count==0;
        _search.Input.Text=old;
        return filtered && _batchSelection.Count==0;
    }

    internal void CloseLastPairForCheck()
    {
        var visible=_tiles.Select(t=>t.Entry).OfType<SafariOverviewEntry>().ToArray();
        if(visible.Length<3)return;
        foreach(var entry in visible.TakeLast(2)) ActivateCard(entry,entry.Activate,Keys.Control);
        _closeSelected.PerformClick();
    }

    internal void ClickBackgroundForCheck()
    {
        WindowChrome.SendPointerMessage(_grid.Handle,0x0201,1,new Point(2,Math.Max(2,_grid.Height-3)));
        WindowChrome.SendPointerMessage(_grid.Handle,0x0202,0,new Point(2,Math.Max(2,_grid.Height-3)));
    }

    private sealed class OverviewAction : Button
    {
        private readonly SafariTabOverview _owner;
        private bool _hover;
        internal OverviewAction(SafariTabOverview owner,string text,Action click)
        {
            _owner=owner;Text=text;FlatStyle=FlatStyle.Flat;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            Click+=(_,_)=>click();
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hover=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            var box=RectangleF.Inflate(ClientRectangle,-1,-1);
            if(box.Width<4 || box.Height<4)return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var shape=Rounded(box,box.Height/2);
            LiquidMaterial.Paint(e.Graphics,shape,box,_owner.Dark,colorful:true,focused:Focused);
            if(_hover) { using var fill=new SolidBrush(_owner.NeutralHover); e.Graphics.FillPath(fill,shape); }
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?_owner.Ink:_owner.Muted,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        }
    }
}

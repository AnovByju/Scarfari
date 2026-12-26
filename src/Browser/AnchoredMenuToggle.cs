using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// ContextMenuStrip auto-closes on the mouse-down which precedes a toolbar
// button's mouse-up click. Remember that exact down message, never a time
// window or an unrelated outside click.
internal static class AnchoredMenuToggle
{
    private sealed class State
    {
        internal ContextMenuStrip? Menu;
        internal int? DismissedPress;
    }
    private static readonly ConditionalWeakTable<Control,State> States=new();
    [DllImport("user32.dll")] private static extern int GetMessageTime();
    [DllImport("user32.dll")] private static extern uint GetMessagePos();

    internal static void Track(Control anchor,ContextMenuStrip menu)
    {
        var state=States.GetOrCreateValue(anchor);
        state.Menu=menu;
        state.DismissedPress=null;
        ToolStripDropDownClosedEventHandler? closed=null;
        EventHandler? disposed=null;
        void Detach(){
            menu.Closed-=closed;
            menu.Disposed-=disposed;
        }
        closed=(_,e)=>{
            Detach();
            if(!ReferenceEquals(state.Menu,menu))return;
            state.Menu=null;
            if(e.CloseReason==ToolStripDropDownCloseReason.AppClicked &&
                !anchor.IsDisposed && anchor.Visible && (Control.MouseButtons&MouseButtons.Left)!=0){
                uint packed=GetMessagePos();
                var screen=new Point(unchecked((short)(packed&0xffff)),unchecked((short)(packed>>16)));
                if(anchor.RectangleToScreen(anchor.ClientRectangle).Contains(screen))
                    state.DismissedPress=GetMessageTime();
            }
        };
        disposed=(_,_)=>{
            Detach();
            if(ReferenceEquals(state.Menu,menu)){state.Menu=null;state.DismissedPress=null;}
        };
        menu.Closed+=closed;
        menu.Disposed+=disposed;
    }

    internal static bool CloseIfOpen(Control anchor)
    {
        if(!States.TryGetValue(anchor,out var state) || state.Menu is not {Visible:true,IsDisposed:false} menu)return false;
        menu.Close(ToolStripDropDownCloseReason.CloseCalled);
        return true;
    }

    internal static bool IsOpen(Control anchor)=>States.TryGetValue(anchor,out var state) && state.Menu is {Visible:true,IsDisposed:false};

    internal static void DismissOutsideForFixture(Control anchor){
        if(States.TryGetValue(anchor,out var state) && state.Menu is {Visible:true} menu)menu.Close(ToolStripDropDownCloseReason.AppClicked);
    }

    internal static bool ConsumePointerDown(Control anchor)
    {
        if(!States.TryGetValue(anchor,out var state))return false;
        int? dismissed=state.DismissedPress;
        state.DismissedPress=null;
        return dismissed==GetMessageTime() || CloseIfOpen(anchor);
    }
}

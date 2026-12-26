using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    // Window messages from the native WKView are consumed by WebKit, not the
    // managed parent. Preserve WM_CHAR/dead-key ordering and avoid injecting
    // synthetic DOM input. Dedicated browser shortcuts have already run.
    private bool DispatchNativePageKeyboard(ref Message message)
    {
        if(Program.IsAutomatedFixture && Environment.GetEnvironmentVariable("SCARFARI_NATIVE_KEYS_DISABLE")=="1")
            return false;
        if(message.Msg is not (0x100 or 0x101 or 0x102 or 0x103 or 0x104 or 0x105 or 0x106 or 0x107 or 0x109) ||
           _closing || _showOverview || _home.Visible || ReaderViewIsOpen ||
           DisplayedTab is not { Window: not 0 } tab || !tab.Host.Visible || tab.RendererStopped ||
           (message.HWnd!=tab.Window&&!IsChild(tab.Window,message.HWnd)&&message.HWnd!=tab.Host.Handle))return false;
        var pt=NativeKeyboardMessagePos();
        var native=new NativeKeyboardMessage {
            Window=message.HWnd==tab.Host.Handle?tab.Window:message.HWnd,Message=(uint)message.Msg,WParam=(nuint)message.WParam,
            LParam=message.LParam,Time=unchecked((uint)NativeKeyboardMessageTime()),
            X=unchecked((short)(pt&0xffff)),Y=unchecked((short)(pt>>16))
        };
        // Translate before dispatch, exactly as a standard native pump does.
        // WebView::onKeyEvent then coalesces the pending native WM_CHAR event.
        if(message.Msg is 0x100 or 0x104)TranslateNativeKeyboard(ref native);
        DispatchNativeKeyboard(ref native);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeKeyboardMessage
    {
        public nint Window;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X,Y;
        public uint Private;
    }
    [DllImport("user32.dll",EntryPoint="TranslateMessage")] private static extern bool TranslateNativeKeyboard(ref NativeKeyboardMessage message);
    [DllImport("user32.dll",EntryPoint="DispatchMessageW")] private static extern nint DispatchNativeKeyboard(ref NativeKeyboardMessage message);
    [DllImport("user32.dll",EntryPoint="GetMessageTime")] private static extern int NativeKeyboardMessageTime();
    [DllImport("user32.dll",EntryPoint="GetMessagePos")] private static extern uint NativeKeyboardMessagePos();
}

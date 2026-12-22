$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public static class NativeMseProbe {
    // Matches public mfmediaengine.h and mfobjects.h SDK vtables.
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr r,uint flags);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid cls,IntPtr outer,uint ctx,ref Guid iid,out IntPtr instance);
    [DllImport("mfplat.dll")] static extern int MFStartup(uint version,uint flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr value,uint size);

    [ComVisible(true), Guid("a7901327-05dd-4469-a7b7-0e01979e361d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface INotify {
        [PreserveSig] void OnSourceOpen();
        [PreserveSig] void OnSourceEnded();
        [PreserveSig] void OnSourceClose();
    }
    [ComVisible(true), Guid("24cd47f7-81d8-4785-adb2-af697a963cd2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IListNotify {
        [PreserveSig] void OnAddSourceBuffer();
        [PreserveSig] void OnRemoveSourceBuffer();
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class Notify : INotify, IListNotify {
        public void OnSourceOpen(){}
        public void OnSourceEnded(){}
        public void OnSourceClose(){}
        public void OnAddSourceBuffer(){}
        public void OnRemoveSourceBuffer(){}
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int SetUnknown(IntPtr self,ref Guid id,IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int SetUInt32(IntPtr self,ref Guid id,uint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CreateMse(IntPtr self,uint flags,IntPtr attributes,out IntPtr source);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int IsSupported(IntPtr self,[MarshalAs(UnmanagedType.BStr)] string mediaType);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetService(IntPtr self,ref Guid service,ref Guid iid,out IntPtr value);
    static T Slot<T>(IntPtr obj,int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size));
    static void Check(string label,int hr) {
        if(hr<0) throw new InvalidOperationException(label+" returned 0x"+hr.ToString("X8"));
    }
    static void Free(IntPtr p) { if(p != IntPtr.Zero) Marshal.Release(p); }

    public static void Run() {
        int apartment=CoInitializeEx(IntPtr.Zero,0);
        if(apartment<0 && apartment!=unchecked((int)0x80010106)) Check("COM init",apartment);
        IntPtr factory=IntPtr.Zero, attrs=IntPtr.Zero, callback=IntPtr.Zero, list=IntPtr.Zero, mse=IntPtr.Zero;
        bool mf=false;
        try {
            Check("MFStartup",MFStartup(0x00020070,0)); mf=true;
            Guid cls=new Guid("b44392da-499b-446b-a4cb-005fead0e6d5"), iid=new Guid("c56156c6-ea5b-48a5-9df8-fbe035d0929e");
            Check("MediaEngineClassFactoryEx",CoCreateInstance(ref cls,IntPtr.Zero,1,ref iid,out factory));
            Check("MFCreateAttributes",MFCreateAttributes(out attrs,5));
            var notify=new Notify();
            callback=Marshal.GetComInterfaceForObject(notify,typeof(INotify));
            list=Marshal.GetComInterfaceForObject(notify,typeof(IListNotify));
            var put=Slot<SetUnknown>(attrs,27);
            foreach(var key in new[] {"9063a7c0-42c5-4ffd-a8a8-6fcf9ea3d00c","949bda0f-4549-46d5-ad7f-b846e1ab1652","42e669b0-d60e-4afb-a85b-d8e5fe6bdab5"}) {
                var guid=new Guid(key); Check("set callback",put(attrs,ref guid,key.StartsWith("9063") ? callback : list));
            }
            var make=Slot<CreateMse>(factory,6);
            int hr=make(factory,0,attrs,out mse);
            Check("CreateMediaSourceExtension",hr);
            Console.WriteLine("Windows Media Foundation MSE object created.");
            Print(mse,"OS defaults");
            var mediaSource = new Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66");
            IntPtr direct;
            int directHr=Marshal.QueryInterface(mse,in mediaSource,out direct);
            Console.WriteLine("QueryInterface(IMFMediaSource): 0x"+directHr.ToString("X8"));
            Free(direct);
            var service = new Guid("fa993888-4383-415a-a930-dd472a8cf6f7");
            int serviceHr=Marshal.QueryInterface(mse,in service,out direct);
            Console.WriteLine("QueryInterface(IMFGetService): 0x"+serviceHr.ToString("X8"));
            if (serviceHr>=0) {
                var sourceService = new Guid("f09992f7-9fba-4c4a-a37f-8c47b4e1dfe7");
                IntPtr source;
                int sourceHr=Slot<GetService>(direct,3)(direct,ref sourceService,ref mediaSource,out source);
                Console.WriteLine("GetService(MF_MEDIASOURCE_SERVICE, IMFMediaSource): 0x"+sourceHr.ToString("X8"));
                Free(source);
            }
            Free(direct);
            var engineExtension = new Guid("2f69d622-20b5-41e9-afdf-89ced1dda04e");
            int extensionHr=Marshal.QueryInterface(mse,in engineExtension,out direct);
            Console.WriteLine("QueryInterface(IMFMediaEngineExtension): 0x"+extensionHr.ToString("X8"));
            Free(direct);
            Free(mse); mse=IntPtr.Zero;
            var vp9=new Guid("92d78429-d88b-4ff0-8322-803efa6e9626");
            var opus=new Guid("4d224cc1-8cc4-48a3-a7a7-e4c16ce6388a");
            var putInt=Slot<SetUInt32>(attrs,21);
            Check("query configuration VP9",putInt(attrs,ref vp9,1));
            Check("query configuration Opus",putInt(attrs,ref opus,0));
            Check("CreateMediaSourceExtension with optional formats",make(factory,0,attrs,out mse));
            Print(mse,"VP9/Opus opt-in (test object only)");
            GC.KeepAlive(notify);
        } finally {
            Free(mse); Free(list); Free(callback); Free(attrs); Free(factory);
            if(mf) MFShutdown();
            if(apartment>=0) CoUninitialize();
        }
    }
    static void Print(IntPtr mse,string mode) {
        var supports=Slot<IsSupported>(mse,11);
        if(supports(mse,"application/octet-stream")!=0 || supports(mse,"video/mp4; codecs=\"scarfari-invalid\"")!=0)
            throw new InvalidOperationException("Windows accepted a deliberately invalid MIME/codec control.");
        Console.WriteLine(mode+":");
        foreach(var type in new [] {"video/mp4; codecs=\"avc1.640028\"","audio/mp4; codecs=\"mp4a.40.2\"","video/webm; codecs=\"vp9\"","audio/webm; codecs=\"opus\"","video/mp4; codecs=\"av01.0.05M.08\""})
            Console.WriteLine((supports(mse,type)!=0 ? "  Yes " : "  No  ")+type);
    }
}
"@
[NativeMseProbe]::Run()

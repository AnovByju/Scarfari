using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Opt-in DirectComposition chrome-slide prototype (SCARFARI_WIN_DCOMP_SIDEBAR=1).
// Uploads the cached sidebar snapshot ONCE into an IDCompositionSurface GPU
// texture and runs the slide animation on the Windows DWM compositor thread
// at native display refresh rate (60/120/144 Hz), completely off the UI thread.
internal sealed class DirectCompositionSidebar : IDisposable
{
    internal static bool Enabled =>
        Environment.GetEnvironmentVariable("SCARFARI_WIN_DCOMP_SIDEBAR") == "1" &&
        !SystemInformation.HighContrast &&
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763);

    private nint _d3dDevice, _d3dContext, _dxgiDevice, _dcompDevice, _target, _visual, _surface;
    private Size _surfaceSize;
    private nint _hwnd;
    private bool _failed, _disposed, _showing;
    internal bool IsActive => _showing && !_failed && !_disposed;
    internal bool IsAvailable => !_failed && !_disposed && Enabled;
    internal string LastStatus { get; private set; } = "off";

    private static readonly Guid IID_IDXGIDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid IID_IDCompositionDevice = new("C37EA93A-E7AA-450D-B16F-9746CB0407F3");
    private static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(
        nint pAdapter, int driverType, nint software, uint flags,
        nint pFeatureLevels, uint featureLevels, uint sdkVersion,
        out nint ppDevice, out int pFeatureLevel, out nint ppImmediateContext);

    [DllImport("dcomp.dll", ExactSpelling = true)]
    private static extern int DCompositionCreateDevice(
        nint dxgiDevice, in Guid iid, out nint dcompositionDevice);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_BOX { public uint left, top, front, right, bottom, back; }

    // COM vtable call helpers (avoid RCW overhead and keep exact ABI offsets)
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QI_Fn(nint self, in Guid iid, out nint ppv);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint Release_Fn(nint self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Commit_Fn(nint self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateTargetForHwnd_Fn(nint self, nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out nint target);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateVisual_Fn(nint self, out nint visual);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateSurface_Fn(nint self, uint width, uint height, int pixelFormat, int alphaMode, out nint surface);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateAnimation_Fn(nint self, out nint animation);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetRoot_Fn(nint self, nint visual);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetOffsetX_Fn(nint self, float offsetX);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetOffsetXAnim_Fn(nint self, nint animation);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetOffsetY_Fn(nint self, float offsetY);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetContent_Fn(nint self, nint content);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int BeginDraw_Fn(nint self, nint updateRect, in Guid iid, out nint updateObject, out POINT updateOffset);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EndDraw_Fn(nint self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void UpdateSubresource_Fn(nint self, nint dstResource, uint dstSubresource, in D3D11_BOX dstBox, nint srcData, uint srcRowPitch, uint srcDepthPitch);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int AnimAddCubic_Fn(nint self, double beginOffset, float constantCoeff, float linearCoeff, float quadraticCoeff, float cubicCoeff);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int AnimEnd_Fn(nint self, double endOffset, float endValue);

    private static T VT<T>(nint com, int slot) where T : Delegate
    {
        nint vtbl = Marshal.ReadIntPtr(com);
        nint fn = Marshal.ReadIntPtr(vtbl, slot * nint.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fn);
    }
    private static void SafeRelease(ref nint com)
    {
        if (com == 0) return;
        nint ptr = com;
        com = 0;
        VT<Release_Fn>(ptr, 2)(ptr);
    }

    internal bool EnsureInitialized(nint hwnd)
    {
        if (_failed || _disposed || !Enabled || hwnd == 0) return false;
        if (_dcompDevice != 0 && _hwnd == hwnd) return true;
        ReleaseResources();
        try {
            // D3D_DRIVER_TYPE_HARDWARE = 1, D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20, D3D11_SDK_VERSION = 7
            int hr = D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out _d3dDevice, out _, out _d3dContext);
            if (hr < 0 || _d3dDevice == 0 || _d3dContext == 0) { _failed = true; return false; }

            hr = VT<QI_Fn>(_d3dDevice, 0)(_d3dDevice, in IID_IDXGIDevice, out _dxgiDevice);
            if (hr < 0 || _dxgiDevice == 0) { _failed = true; ReleaseResources(); return false; }

            hr = DCompositionCreateDevice(_dxgiDevice, in IID_IDCompositionDevice, out _dcompDevice);
            if (hr < 0 || _dcompDevice == 0) { _failed = true; ReleaseResources(); return false; }

            // IDCompositionDevice: Commit=3, CreateTargetForHwnd=6, CreateVisual=7, CreateSurface=8, CreateAnimation=19
            hr = VT<CreateTargetForHwnd_Fn>(_dcompDevice, 6)(_dcompDevice, hwnd, true, out _target);
            if (hr < 0 || _target == 0) { _failed = true; ReleaseResources(); return false; }

            hr = VT<CreateVisual_Fn>(_dcompDevice, 7)(_dcompDevice, out _visual);
            if (hr < 0 || _visual == 0) { _failed = true; ReleaseResources(); return false; }

            // IDCompositionTarget: SetRoot=3
            hr = VT<SetRoot_Fn>(_target, 3)(_target, _visual);
            if (hr < 0) { _failed = true; ReleaseResources(); return false; }

            _hwnd = hwnd;
            LastStatus = "dcomp-ready";
            return true;
        } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or COMException or SEHException) {
            _failed = true;
            LastStatus = "dcomp-err:" + ex.GetType().Name;
            ReleaseResources();
            return false;
        }
    }

    internal bool UploadSnapshot(Bitmap snapshot)
    {
        if (_dcompDevice == 0 || _visual == 0 || _failed || _disposed) return false;
        int w = snapshot.Width, h = snapshot.Height;
        if (w < 2 || h < 2) return false;
        try {
            if (_surface == 0 || _surfaceSize.Width != w || _surfaceSize.Height != h) {
                SafeRelease(ref _surface);
                // DXGI_FORMAT_B8G8R8A8_UNORM = 87, DXGI_ALPHA_MODE_PREMULTIPLIED = 1
                int hrCreate = VT<CreateSurface_Fn>(_dcompDevice, 8)(_dcompDevice, (uint)w, (uint)h, 87, 1, out _surface);
                if (hrCreate < 0 || _surface == 0) return false;
                _surfaceSize = new Size(w, h);
                // IDCompositionVisual: SetContent=15
                if (VT<SetContent_Fn>(_visual, 15)(_visual, _surface) < 0) return false;
                // MSVC reverse-overload order: SetOffsetY(anim)=5, SetOffsetY(float)=6
                VT<SetOffsetY_Fn>(_visual, 6)(_visual, 0f);
            }

            // IDCompositionSurface: BeginDraw=3, EndDraw=4
            int hr = VT<BeginDraw_Fn>(_surface, 3)(_surface, 0, in IID_ID3D11Texture2D, out nint tex, out var offset);
            if (hr < 0 || tex == 0) return false;
            try {
                var data = snapshot.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try {
                    var box = new D3D11_BOX {
                        left = (uint)offset.X, top = (uint)offset.Y, front = 0,
                        right = (uint)(offset.X + w), bottom = (uint)(offset.Y + h), back = 1
                    };
                    // ID3D11DeviceContext::UpdateSubresource = 48
                    VT<UpdateSubresource_Fn>(_d3dContext, 48)(_d3dContext, tex, 0, in box, data.Scan0, (uint)data.Stride, 0);
                } finally {
                    snapshot.UnlockBits(data);
                }
            } finally {
                SafeRelease(ref tex);
                VT<EndDraw_Fn>(_surface, 4)(_surface);
            }
            return true;
        } catch {
            return false;
        }
    }

    // Programs DWM's compositor thread directly with piecewise cubic curves
    // approximating our damped spring (preserving velocity on mid-flight reversal).
    internal bool AnimateSlideX(double fromPhase, double targetPhase, double initialVelocityPerMs, double durationMs, int sidebarWidth)
    {
        if (_dcompDevice == 0 || _visual == 0 || _surface == 0 || durationMs <= 0) return false;
        nint anim = 0;
        try {
            // IDCompositionDevice::CreateAnimation = 25 (verified against SDK 10.0.26100.0 dcomp.h)
            int hr = VT<CreateAnimation_Fn>(_dcompDevice, 25)(_dcompDevice, out anim);
            if (hr < 0 || anim == 0) return false;

            const int segments = 8;
            double dtMs = durationMs / segments;
            double dtSec = dtMs / 1000.0;
            for (int i = 0; i < segments; i++) {
                double t0 = i * dtMs;
                double t1 = (i + 1) * dtMs;
                var (p0, v0) = GlassMotion.SidebarSpring(fromPhase, targetPhase, initialVelocityPerMs, t0, durationMs);
                var (p1, v1) = GlassMotion.SidebarSpring(fromPhase, targetPhase, initialVelocityPerMs, t1, durationMs);
                float x0 = (float)((p0 - 1.0) * sidebarWidth);
                float x1 = (float)((p1 - 1.0) * sidebarWidth);
                float m0 = (float)(v0 * 1000.0 * sidebarWidth); // px/sec
                float m1 = (float)(v1 * 1000.0 * sidebarWidth); // px/sec
                // Hermite cubic on [0, dtSec]: c0 + c1*t + c2*t^2 + c3*t^3
                float c0 = x0;
                float c1 = m0;
                float dx = x1 - x0;
                float T = (float)dtSec;
                float c2 = (3f * dx / (T * T)) - (2f * m0 + m1) / T;
                float c3 = (-2f * dx / (T * T * T)) + (m0 + m1) / (T * T);
                // IDCompositionAnimation::AddCubic = 5
                VT<AnimAddCubic_Fn>(anim, 5)(anim, t0 / 1000.0, c0, c1, c2, c3);
            }
            float endX = (float)((targetPhase - 1.0) * sidebarWidth);
            // IDCompositionAnimation::End = 8 (verified against SDK dcompanimation.h)
            VT<AnimEnd_Fn>(anim, 8)(anim, durationMs / 1000.0, endX);
            // MSVC reverse-overload order: SetOffsetX(IDCompositionAnimation*)=3, SetOffsetX(float)=4
            if (VT<SetOffsetXAnim_Fn>(_visual, 3)(_visual, anim) < 0) { LastStatus = "dcomp-setoffset-failed"; return false; }
            _showing = true;
            bool ok = VT<Commit_Fn>(_dcompDevice, 3)(_dcompDevice) >= 0;
            LastStatus = ok ? "dcomp-active" : "dcomp-commit-failed";
            return ok;
        } catch {
            return false;
        } finally {
            SafeRelease(ref anim);
        }
    }

    internal void Hide()
    {
        if (!_showing || _dcompDevice == 0 || _visual == 0) return;
        _showing = false;
        try {
            // Detach content so zero compositor overlay remains after commit.
            VT<SetContent_Fn>(_visual, 15)(_visual, 0);
            // SetOffsetX(float) = 4
            VT<SetOffsetX_Fn>(_visual, 4)(_visual, 0f);
            VT<Commit_Fn>(_dcompDevice, 3)(_dcompDevice);
        } catch { }
    }

    private void ReleaseResources()
    {
        _showing = false;
        _surfaceSize = Size.Empty;
        _hwnd = 0;
        SafeRelease(ref _surface);
        SafeRelease(ref _visual);
        SafeRelease(ref _target);
        SafeRelease(ref _dcompDevice);
        SafeRelease(ref _dxgiDevice);
        SafeRelease(ref _d3dContext);
        SafeRelease(ref _d3dDevice);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseResources();
    }
}

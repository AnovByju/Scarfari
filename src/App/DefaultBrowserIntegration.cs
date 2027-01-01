using System.Diagnostics;
using Microsoft.Win32;

internal static class DefaultBrowserIntegration
{
    internal const string RegisteredName="Scarfari";
    internal const string SettingsUri="ms-settings:defaultapps?registeredAppUser=Scarfari";
    internal static bool Registered()
    {
        using var key=Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications");
        return string.Equals(key?.GetValue(RegisteredName) as string,@"Software\Scarfari\Capabilities",StringComparison.OrdinalIgnoreCase);
    }
    internal static void OpenSettings()
    {
        using var process=Process.Start(new ProcessStartInfo(Registered()?SettingsUri:"ms-settings:defaultapps"){UseShellExecute=true});
    }
    // Only package-local GStreamer paths are used. Never alter the machine PATH.
    internal static bool ConfigureInstalledRuntime()
    {
        var root=AppContext.BaseDirectory;
        var gst=Path.Combine(root,"gst");
        if(!File.Exists(Path.Combine(root,"scarfari-installed.marker")) ||
            !Directory.Exists(Path.Combine(gst,"lib","gstreamer-1.0"))) return false;
        string local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Scarfari","Media");
        Directory.CreateDirectory(local);
        void Set(string n,string v)=>Environment.SetEnvironmentVariable(n,v,EnvironmentVariableTarget.Process);
        Set("PATH",root+";"+Path.Combine(gst,"bin")+";"+Environment.GetEnvironmentVariable("PATH"));
        Set("GST_PLUGIN_SYSTEM_PATH",Path.Combine(gst,"lib","gstreamer-1.0"));
        Set("GST_PLUGIN_PATH","");
        Set("GST_PLUGIN_SCANNER",Path.Combine(gst,"libexec","gstreamer-1.0","gst-plugin-scanner.exe"));
        Set("GST_REGISTRY",Path.Combine(local,"gst-registry.bin"));
        Set("GST_REGISTRY_UPDATE","yes");
        // Prefer Windows Media Foundation audio when available. Preserve automatic fallback.
        Set("GST_PLUGIN_FEATURE_RANK","mfaacdec:320,mfmp3dec:320");
        Set("SCARFARI_INSTALLED","1");
        Set("SCARFARI_PREVIEW_KEEP_SIGNIN","");
        foreach(var name in new[]{"SCARFARI_EXPERIMENT_WIN_HTML_FULLSCREEN","SCARFARI_EXPERIMENT_WIN_FRAME_METADATA","SCARFARI_EXPERIMENT_WIN_NATIVE_IMAGE","SCARFARI_EXPERIMENT_WIN_DIRECT_RGB","SCARFARI_EXPERIMENT_MAPPED_RGB","SCARFARI_EXPERIMENT_WIN_FALLBACK_REPAINT","SCARFARI_WIN_MAP_VIDEO","SCARFARI_WIN_LOCAL_PAINT","SCARFARI_WIN_LOCAL_PRESENT","SCARFARI_WIN_DIRECT_BLIT","SCARFARI_WIN_FRAME_TASK","SCARFARI_WIN_RENDER_TASK","SCARFARI_WIN_D3D12_SINK","SCARFARI_WIN_AV_PACING","SCARFARI_WIN_LIGHT_VIDEO","SCARFARI_WIN_COALESCE_REPAINT"})Set(name,"1");
        return true;
    }
}

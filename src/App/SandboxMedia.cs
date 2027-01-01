using System.Diagnostics;
using System.Runtime.InteropServices;

internal static class SandboxMedia
{
    [DllImport("WebKit2.dll", CallingConvention=CallingConvention.StdCall, CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern int ScarfariPrepareMedia(string path);
    internal static void Prepare()
    {
        string root=AppContext.BaseDirectory;
        string gst=Path.Combine(root,"gst");
        if (!Directory.Exists(gst)) throw new DirectoryNotFoundException("GStreamer runtime missing.");
        string folder=Program.IsAutomatedFixture ? root :
            Path.Combine(BrowserPreferences.DataFolder,"Media");
        Directory.CreateDirectory(folder);
        string bin=Path.Combine(gst,"bin");
        string gioModules=Path.Combine(gst,"lib","gio","modules");
        string proxyBackend=Path.Combine(gst,"lib","libproxy");
        if(!Directory.Exists(gioModules) || !Directory.Exists(proxyBackend))
            throw new DirectoryNotFoundException("Package media modules missing.");
        foreach (string path in new[]{folder,root,gst,bin,gioModules,proxyBackend})
            for(DirectoryInfo? item=new DirectoryInfo(path);item is not null;item=item.Parent)
                if((item.Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException("Media directory redirected.");
        string registry=Path.Combine(folder,Program.IsAutomatedFixture?"lab-registry.bin":"gst-registry.bin");
        if(File.Exists(registry) && (File.GetAttributes(registry)&FileAttributes.ReparsePoint)!=0)throw new IOException("Registry redirected.");
        void Set(string key,string value) {
            Environment.SetEnvironmentVariable(key,value);
            Environment.SetEnvironmentVariable(key+"_1_0",value);
        }
        // Scope GIO module discovery to the reviewed package. The proxy backend is
        // in gst/lib/libproxy rather than gst/bin; include only that exact path.
        string processPath=Environment.GetEnvironmentVariable("PATH")??"";
        var packageSearch=new[]{root,bin,proxyBackend};
        var remaining=processPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(path=>!packageSearch.Contains(path,StringComparer.OrdinalIgnoreCase));
        Environment.SetEnvironmentVariable("PATH",
            string.Join(Path.PathSeparator,packageSearch.Concat(remaining)),
            EnvironmentVariableTarget.Process);
        Environment.SetEnvironmentVariable("GIO_MODULE_DIR",gioModules,EnvironmentVariableTarget.Process);
        Environment.SetEnvironmentVariable("GIO_EXTRA_MODULES",null,EnvironmentVariableTarget.Process);
        Set("GST_REGISTRY",registry);
        Set("GST_PLUGIN_SYSTEM_PATH",Path.Combine(gst,"lib","gstreamer-1.0"));
        Set("GST_PLUGIN_PATH","");
        Set("GST_PLUGIN_SCANNER",Path.Combine(gst,"libexec","gstreamer-1.0","gst-plugin-scanner.exe"));
        foreach(string key in new[]{"GST_REGISTRY_FORK","GST_REGISTRY_UPDATE","GST_DEBUG_FILE","GST_TRACERS","GST_PLUGIN_LOADING_WHITELIST"})
            Environment.SetEnvironmentVariable(key,null);
        var start=new ProcessStartInfo(Path.Combine(gst,"bin","gst-inspect-1.0.exe"),"coreelements") {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,RedirectStandardOutput=true,RedirectStandardError=true
        };
        using var probe=Process.Start(start)??throw new IOException("GStreamer startup failed.");
        probe.BeginOutputReadLine();probe.BeginErrorReadLine();
        if (!WaitForRegistry(probe)) {
            if (!probe.HasExited) probe.Kill(entireProcessTree:true);
            throw new TimeoutException("GStreamer startup timed out.");
        }
        if(probe.ExitCode!=0 || !File.Exists(registry) || ScarfariPrepareMedia(registry)!=1)
            throw new IOException("Could not prepare restricted media registry.");
        Environment.SetEnvironmentVariable("GST_REGISTRY_UPDATE","no");
    }

    // A cold scan of the packaged plugins can exceed 90 seconds on Windows.
    // Avoid a blank launch on a slow disk. Do not admit a partial registry.
    private static bool WaitForRegistry(Process probe)
    {
        if (Program.IsAutomatedFixture) return probe.WaitForExit(90_000);
        var elapsed = Stopwatch.StartNew();
        if (probe.WaitForExit(2_000)) return true;
        using var status = new Form {
            Text = "Scarfari", StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false,
            ClientSize = new Size(380, 96), AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96, 96), ShowInTaskbar = true
        };
        status.Controls.Add(new Label {
            Text = "Preparing audio and video support…",
            AutoSize = true, Location = new Point(20, 20)
        });
        status.Controls.Add(new ProgressBar {
            Location = new Point(20, 55), Size = new Size(340, 14),
            Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 40
        });
        using var poll = new System.Windows.Forms.Timer { Interval = 200 };
        poll.Tick += (_, _) => {
            if (probe.HasExited || elapsed.Elapsed >= TimeSpan.FromMinutes(5))
                status.Close();
        };
        poll.Start();
        status.ShowDialog();
        return probe.HasExited;
    }
}

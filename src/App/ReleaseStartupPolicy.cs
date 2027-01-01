using System.Collections;

internal static class ReleaseStartupPolicy
{
    internal static bool Accepts(string[] args)
    {
        if (args.Length == 0) return true;
        if (args.Length == 2 && args[0] == "--profile")
            return Guid.TryParseExact(args[1], "N", out _) && args[1] == args[1].ToLowerInvariant();
        if (args.Length != 1) return false;
        if (args[0] is "--sidekick" or "--sidechick") return true;
        return Uri.TryCreate(args[0], UriKind.Absolute, out var uri) &&
               uri.Scheme is "http" or "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0;
    }
    internal static bool IsInheritedOverride(string key) =>
        new[] { "SCARFARI_", "WEBKIT_", "GST_", "GIO_", "G_TLS_" }.Any(prefix => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    internal static void Configure(string root)
    {
        // Only the current process and its descendants are affected. Normal OS
        // proxy configuration and user settings are not changed. Internal
        // feature settings are established by the installed runtime afterward.
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables(EnvironmentVariableTarget.Process))
            if (entry.Key is string key && IsInheritedOverride(key))
                Environment.SetEnvironmentVariable(key, null, EnvironmentVariableTarget.Process);
        string gst = Path.Combine(root, "gst");
        string bin = Path.Combine(gst, "bin");
        string proxy = Path.Combine(gst, "lib", "libproxy");
        string gio = Path.Combine(gst, "lib", "gio", "modules");
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator,
            new[] { root, bin, proxy, Environment.SystemDirectory, windows }), EnvironmentVariableTarget.Process);
        Environment.SetEnvironmentVariable("GIO_MODULE_DIR", gio, EnvironmentVariableTarget.Process);
    }
}

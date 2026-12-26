using System.Runtime.InteropServices;

// OS DLLs are resolved from System32 only. The registered Kit resolver gives
// WebKit2.dll the explicit application-directory path and safe dependency flags.
// Do not search a user-controlled working directory or PATH for P/Invoke DLLs.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

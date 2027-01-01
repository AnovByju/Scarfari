using System.Runtime.InteropServices;
using System.Text;

// This is the address bar's link-target policy, not a web-content file upload.
// File drops are never interpreted as URLs and other schemes are not accepted.
internal static class AddressDrop
{
    private static readonly string[] Formats = ["UniformResourceLocatorW", "UniformResourceLocator", DataFormats.UnicodeText, DataFormats.Text];
    internal static void Install(Control target, Action<string> navigate)
    {
        target.AllowDrop=true;
        target.DragEnter+=Feedback;
        target.DragOver+=Feedback;
        target.DragDrop+=(_,e)=>{
            e.Effect=DragDropEffects.None;
            if((e.AllowedEffect & DragDropEffects.Copy)==0 || !TryRead(e.Data,out var address))return;
            e.Effect=DragDropEffects.Copy;
            navigate(address);
        };
        static void Feedback(object? sender,DragEventArgs e) =>
            e.Effect=(e.AllowedEffect & DragDropEffects.Copy)!=0 && TryRead(e.Data,out _) ? DragDropEffects.Copy : DragDropEffects.None;
    }
    internal static bool TryRead(IDataObject? data,out string address)
    {
        address="";
        if(data is null)return false;
        try{
            if(data.GetDataPresent(DataFormats.FileDrop,false))return false;
            foreach(string format in Formats) {
                if(!data.GetDataPresent(format,false))continue;
                string? text=null;
                if(!ReadTyped<string>(data,format,out text) &&
                   ReadTyped<MemoryStream>(data,format,out var bytes) && bytes is not null && bytes.Length<=16384) {
                    byte[] raw=bytes.ToArray();
                    text=(format=="UniformResourceLocatorW" ? Encoding.Unicode : Encoding.UTF8).GetString(raw).TrimEnd('\0');
                }
                if(text is null || text.Length>8192)continue;
                text=text.Trim();
                if(text.Any(char.IsControl))continue;
                if(Uri.TryCreate(text,UriKind.Absolute,out var url) &&
                   url.Scheme is "http" or "https" && url.Host.Length>0 && url.UserInfo.Length==0) {
                    address=url.AbsoluteUri;
                    return true;
                }
            }
        }catch(Exception ex) when(ex is COMException or ExternalException or InvalidOperationException or ArgumentException) {
            // Malformed/expired OLE data object; do not navigate.
        }
        return false;
    }
    // Read only the explicitly allowed primitive/stream representation; never
    // supply a general runtime type resolver or enable legacy deserialization.
    private static bool ReadTyped<T>(IDataObject data,string format,out T? value)
    {
        try { return data.TryGetData<T>(format,false,out value); }
        catch(Exception ex) when(ex is COMException or ExternalException or InvalidOperationException or ArgumentException or NotSupportedException) {
            value=default;
            return false;
        }
    }
}

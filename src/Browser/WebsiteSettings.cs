using System.Globalization;

internal sealed class WebsiteSettings
{
    internal static readonly int[] ZoomLevels=[50,67,75,80,90,100,110,125,150,175,200,250,300];
    public bool ReaderDefault {get;set;}
    public int ZoomDefault {get;set;}=100;
    public Dictionary<string,bool> ReaderByHost {get;set;}=new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string,int> ZoomByHost {get;set;}=new(StringComparer.OrdinalIgnoreCase);

    internal static string? HostKey(string? address)
    {
        if(!Uri.TryCreate(address,UriKind.Absolute,out var uri) || uri.Scheme is not ("https" or "http") ||
            uri.UserInfo.Length!=0 || uri.HostNameType!=UriHostNameType.Dns)return null;
        string key=uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        return key.Length is >0 and <=253 ? key:null;
    }
    internal bool ReaderFor(string key,bool priv=false)=>!priv && ((ReaderByHost?.TryGetValue(key,out bool on)==true)?on:ReaderDefault);
    internal int ZoomFor(string key,bool priv=false)
    {
        int configured=!priv && ZoomByHost?.TryGetValue(key,out int local)==true?local:ZoomDefault;
        return ZoomLevels.Contains(configured)?configured:100;
    }
    internal static string ZoomLabel(int value)=>value.ToString(CultureInfo.InvariantCulture)+"%";
    internal static bool Check()
    {
        var settings=new WebsiteSettings {ReaderDefault=true,ZoomDefault=110};
        settings.ReaderByHost["example.test"]=false;
        settings.ZoomByHost["example.test"]=150;
        return HostKey("HTTPS://EXAMPLE.TEST./read")=="example.test" &&
            HostKey("https://user@example.test/")==null && HostKey("file:///C:/test.html")==null &&
            settings.ReaderFor("other.test") && !settings.ReaderFor("example.test") &&
            !settings.ReaderFor("other.test",true) && settings.ZoomFor("example.test")==150 &&
            settings.ZoomFor("example.test",true)==110 && settings.ZoomFor("other.test")==110;
    }
}
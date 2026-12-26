using System.Text.RegularExpressions;

internal static class AdGuardFilter
{
    private static readonly Regex Block=new(@"^\|\|(?<host>[a-z0-9.-]{4,253})\^(?:\$third-party)?$",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
    private static readonly Regex Except=new(@"^@@\|\|(?<host>[a-z0-9.-]{4,253})[\^/]",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
    internal static string[] Hosts(string source)
    {
        if(source.Length>2_000_000)return [];
        var blocked=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var exceptions=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader=new StringReader(source);
        while(reader.ReadLine() is {} line){
            line=line.Trim();
            if(line.Length is 0 or >600 || line[0]=='!')continue;
            var plain=Block.Match(line);
            var exception=Except.Match(line);
            var match=plain.Success?plain:exception;
            if(!match.Success)continue;
            string host=match.Groups["host"].Value.TrimEnd('.').ToLowerInvariant();
            if(!host.Contains('.') || !host.Split('.').All(x=>x.Length is >0 and <=63 && char.IsAsciiLetterOrDigit(x[0]) &&
                char.IsAsciiLetterOrDigit(x[^1])) || Uri.CheckHostName(host)!=UriHostNameType.Dns)continue;
            if(plain.Success)blocked.Add(host);else exceptions.Add(host);
        }
        return blocked.Where(host=>!exceptions.Any(e=>host==e || host.EndsWith("."+e,StringComparison.Ordinal) ||
            e.EndsWith("."+host,StringComparison.Ordinal))).Order(StringComparer.Ordinal).Take(10000).ToArray();
    }

}

internal sealed partial class Browser
{
    private bool _adGuardRequested,_adGuardConfigured;
    private bool _adGuardReady;
    private string AdGuardStatus()
    {
        if(_preferences.AdGuardEnabled!=_adGuardRequested)return "Reopen Scarfari to apply this change.";
        if(!_adGuardRequested)return "Off.";
        if(!_adGuardConfigured)return "The YouTube filter is enabled; the native network filter could not start.";
        if(AdGuardBundle.IsReady(_context))return $"{AdGuardBundle.RuleCount:N0} AdGuard host rules ready; YouTube filter enabled.";
        return "The filter starts when WebKit opens a page.";
    }

    private void RefreshAdGuardBanner()
    {
        if(!_adGuardConfigured)return;
        bool ready=AdGuardBundle.IsReady(_context);
        if(ready==_adGuardReady)return;
        _adGuardReady=ready;
        _settingsWindow?.RefreshAdGuardStatus?.Invoke();
    }
}
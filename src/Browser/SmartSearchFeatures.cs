using System.Text.Json;

internal static class SmartSearchFeatures
{
    internal static readonly string[] SiteNames=["Wikipedia","YouTube","Apple"];
    private static readonly (string Keyword,string Endpoint)[] Sites=[
        ("wikipedia","https://en.wikipedia.org/w/index.php?search="),
        ("youtube","https://www.youtube.com/results?search_query="),
        ("apple","https://www.apple.com/search?src=globalnav&q=")
    ];
    private static readonly HttpClient Client=new(new HttpClientHandler{
        UseCookies=false,AllowAutoRedirect=false,CheckCertificateRevocationList=true,AutomaticDecompression=System.Net.DecompressionMethods.All
    }) {Timeout=TimeSpan.FromSeconds(3),MaxResponseContentBufferSize=32*1024};

    internal static bool TrySite(string input,int mask,out SafariSearchPopup.Item? row)
    {
        row=null;
        var query=input.Trim();
        int split=query.IndexOf(' ');
        if(split<1 || split>=query.Length-1 || query.Length>512)return false;
        string alias=query[..split],terms=query[(split+1)..].Trim();
        if(terms.Length==0)return false;
        for(int i=0;i<Sites.Length;i++){
            if((mask&(1<<i))==0 || !alias.Equals(Sites[i].Keyword,StringComparison.OrdinalIgnoreCase))continue;
            row=new($"Search {SiteNames[i]} for {terms}",SiteNames[i],Sites[i].Endpoint+Uri.EscapeDataString(terms.Trim()),true,"Quick Website Search");
            return true;
        }
        return false;
    }

    internal static bool SupportsSuggestions(string engine)=>engine is "Google" or "Bing" or "DuckDuckGo";
    internal static Uri? SuggestionAddress(string engine,string query,bool privateTab)
    {
        if(privateTab || query.Length is <3 or >100 || !SupportsSuggestions(engine) ||
           query.Any(ch=>char.IsControl(ch) || "\\/@:%?&#=+.".Contains(ch)))return null;
        string encoded=Uri.EscapeDataString(query);
        return new Uri(engine switch {
            "Bing"=>"https://www.bing.com/osjson.aspx?form=OSDJAS&query="+encoded,
            "DuckDuckGo"=>"https://duckduckgo.com/ac/?type=list&q="+encoded,
            _=>"https://www.google.com/complete/search?client=firefox&q="+encoded
        });
    }

    internal static async Task<string[]> SuggestAsync(Uri endpoint,string query,CancellationToken cancel)
    {
        try{
            using var request=new HttpRequestMessage(HttpMethod.Get,endpoint);
            request.Headers.Accept.ParseAdd("application/json");
            using var response=await Client.SendAsync(request,cancel).ConfigureAwait(false);
            if(!response.IsSuccessStatusCode)return [];
            var body=await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            return Parse(body,query);
        } catch(Exception e) when(e is HttpRequestException or OperationCanceledException or IOException){return [];}
    }

    internal static string[] Parse(string body,string query)
    {
        if(body.Length>32768)return [];
        try{
            using var json=JsonDocument.Parse(body,new JsonDocumentOptions {MaxDepth=12});
            var root=json.RootElement;
            if(root.ValueKind!=JsonValueKind.Array || root.GetArrayLength()<2 ||
                root[0].ValueKind!=JsonValueKind.String || !string.Equals(root[0].GetString(),query,StringComparison.OrdinalIgnoreCase) ||
                root[1].ValueKind!=JsonValueKind.Array)return [];
            return root[1].EnumerateArray().Where(x=>x.ValueKind==JsonValueKind.String).Select(x=>x.GetString()!.Trim())
                .Where(x=>x.Length is >0 and <=150 && !x.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format) && !x.Equals(query,StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
        } catch(JsonException){return [];}
    }

    internal static string? PreloadTarget(IEnumerable<SafariSearchPopup.Item> rows,string query,bool privateTab)
    {
        if(privateTab || query.Length<4)return null;
        var best=rows.FirstOrDefault();
        if(best is not {Section:"Top Hit",IsSearch:false,OpenTab:null})return null;
        return best.Target is "https://www.apple.com/" or "https://www.wikipedia.org/" or "https://weather.com/" ? best.Target:null;
    }

    internal static bool Check()
    {
        return TrySite("wikipedia moon landing",7,out var row) && row!.Target.EndsWith("moon%20landing",StringComparison.Ordinal) &&
            !TrySite("wikipedia moon landing",6,out _) && !TrySite("https://apple.com test",7,out _) &&
            SuggestionAddress("Google","moon landing",true) is null &&
            SuggestionAddress("Google","example.com",false) is null &&
            SuggestionAddress("DuckDuckGo","moon landing",false)?.Host=="duckduckgo.com" &&
            Parse("""["moon",["moon","moon base","MOON BASE","moon map"]]""","moon").SequenceEqual(["moon base","moon map"]) &&
            PreloadTarget([new("Apple","","https://www.apple.com/",false,"Top Hit")],"apple",false)!=null &&
            PreloadTarget([new("Apple","","https://www.apple.com/",false,"Top Hit")],"apple",true)==null &&
            PreloadTarget([new("Other","","https://example.test/",false,"Top Hit")],"example",false)==null;
    }
}
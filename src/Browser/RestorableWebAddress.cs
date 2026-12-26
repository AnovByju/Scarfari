using System.Collections.Generic;

internal static class RestorableWebAddress
{
    // Only implicit browser retention uses this policy. Live navigation,
    // copy-link and explicit bookmarks are still governed by the normal URL rules.
    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase) {
        "access_token", "refresh_token", "id_token", "auth_token", "session_token",
        "client_secret", "password", "passwd", "api_key", "apikey", "private_key",
        "samlresponse", "x-amz-signature", "x-goog-signature"
    };

    internal static string? Filter(string value)
    {
        if(BrowserPreferences.ValidateHomepage(value) is not {} address ||
            !Uri.TryCreate(address,UriKind.Absolute,out var uri))return null;
        if(Sensitive(uri.Query) || Sensitive(uri.Fragment))return null;
        return address;
    }

    private static bool Sensitive(string part)
    {
        bool code=false,state=false;
        // OAuth parameters can appear in query or in an SPA's fragment route.
        // A generic code parameter alone is not credential material.
        foreach(var field in part.TrimStart('?','#').Split(['&',';','?'],StringSplitOptions.RemoveEmptyEntries)){
            int equals=field.IndexOf('=');
            if(equals<=0 || equals==field.Length-1)continue;
            string name=Uri.UnescapeDataString(field[..equals].Replace('+',' '));
            if(SensitiveNames.Contains(name))return true;
            code |= name.Equals("code",StringComparison.OrdinalIgnoreCase);
            state |= name.Equals("state",StringComparison.OrdinalIgnoreCase);
        }
        return code && state;
    }

    internal static bool Check()
    {
        var ordinary=new[]{
            "https://example.invalid/path",
            "https://example.invalid/search?q=local&code=sample",
            "https://example.invalid/#section",
            "https://example.invalid/#/route?state=layout",
            "https://example.invalid/?access_token="
        };
        var sensitive=new[]{
            "https://example.invalid/?access_token=SYNTHETIC",
            "https://example.invalid/?ID_TOKEN=SYNTHETIC",
            "https://example.invalid/#/callback?refresh_token=SYNTHETIC",
            "https://example.invalid/?%63ode=SYNTHETIC&state=SYNTHETIC",
            "https://example.invalid/#code=SYNTHETIC&state=SYNTHETIC",
            "https://example.invalid/?X-Amz-Signature=SYNTHETIC",
            "https://user:synthetic@example.invalid/"
        };
        return ordinary.All(x=>Filter(x)==new Uri(x).AbsoluteUri) && sensitive.All(x=>Filter(x) is null);
    }
}

using System.Text;
using System.Text.RegularExpressions;

internal static class DownloadFileNamePolicy
{
    private static readonly char[] Invalid=Path.GetInvalidFileNameChars();
    private static readonly Regex Device=new(
        @"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9\u00B9\u00B2\u00B3]|LPT[1-9\u00B9\u00B2\u00B3])$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    private static bool Unsafe(char c)=>char.IsControl(c) || Invalid.Contains(c) ||
        c is '/' or '\\' or '\u061C' or '\u200E' or '\u200F' or
            >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';

    internal static bool Valid(string name)
    {
        if(name.Length is 0 or >255 || name.EndsWith('.') || name.EndsWith(' ') ||
            Device.IsMatch(name.Split('.')[0].TrimEnd(' ','.')) || name.Any(Unsafe))return false;
        for(int i=0;i<name.Length;i++){
            if(char.IsHighSurrogate(name[i])){
                if(i+1>=name.Length || !char.IsLowSurrogate(name[++i]))return false;
            }else if(char.IsLowSurrogate(name[i]))return false;
        }
        return true;
    }

    internal static string Sanitize(string name)
    {
        var builder=new StringBuilder(Math.Min(name.Length,8192));
        for(int i=0;i<name.Length;i++){
            char c=name[i];
            if(char.IsHighSurrogate(c) && i+1<name.Length && char.IsLowSurrogate(name[i+1])){
                builder.Append(c);builder.Append(name[++i]);continue;
            }
            builder.Append(Unsafe(c)||char.IsSurrogate(c)?'_':c);
        }
        string clean=builder.ToString().Trim(' ','.');
        string extension=Path.GetExtension(clean);
        if(extension.Length>32 || extension.Equals(".",StringComparison.Ordinal))extension="";
        if(clean.Length>160){
            string stem=extension.Length>0?clean[..^extension.Length]:clean;
            int take=Math.Min(stem.Length,160-extension.Length);
            if(take>0 && char.IsHighSurrogate(stem[take-1]))take--;
            clean=stem[..take].TrimEnd(' ','.')+extension;
        }
        return Valid(clean)?clean:Valid("Download"+extension)?"Download"+extension:"Download";
    }

    internal static bool Check()
    {
        string[] invalid=["","..","NUL.txt","CON .txt","COM\u00B9.txt","CONIN$.dat",
            "file:stream","nested\\file","abc\u202E.txt","abc\u061C.txt","abc\u200F.txt","bad\uD800.txt","tail."];
        foreach(string name in invalid)
            if(Valid(name)||!Valid(Sanitize(name)))return false;
        string normal="signed report 2026.pdf";
        string preserved="x"+new string('a',155)+"\U0001F525"+".pdf";
        string safe=Sanitize(preserved);
        return Sanitize(normal)==normal && safe.EndsWith(".pdf",StringComparison.Ordinal) &&
            safe.Length<=160 && Valid(safe) && Valid("ordinary\u200Dtext.txt");
    }
}

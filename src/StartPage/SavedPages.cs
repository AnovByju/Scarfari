using System.Text.Json;

// The UI thread owns one library for the preview's normal windows.
internal sealed class SavedPages
{
    internal static readonly Lazy<SavedPages> Shared=new(()=>new(Path.Combine(BrowserPreferences.DataFolder,"saved-pages.json")));
    private sealed record Page(string Title,string Url,bool Reading);
    private readonly string? _file;
    internal readonly List<(string Title,string Url)> Bookmarks=[],Reading=[];
    internal event Action? Changed;
    internal SavedPages(string? file=null)
    {
        _file=file;
        if(file==null || !File.Exists(file))return;
        try{
            using var stream=File.OpenRead(file);
            foreach(var page in JsonSerializer.Deserialize<Page[]>(stream)??[]){
                if(page is null || BrowserPreferences.ValidateHomepage(page.Url) is not {} url)continue;
                (page.Reading?Reading:Bookmarks).Add((page.Title??url,url));
            }
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){
            // Keep an unreadable library intact.
            _file=null;
        }
    }
    internal void Commit()
    {
        if(_file!=null){
            string pending=_file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                using(var output=File.Create(pending))
                    JsonSerializer.Serialize(output,Bookmarks.Select(p=>new Page(p.Title,p.Url,false))
                        .Concat(Reading.Select(p=>new Page(p.Title,p.Url,true))));
                File.Move(pending,_file,true);
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
                System.Media.SystemSounds.Beep.Play();
                try{File.Delete(pending);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
            }
        }
        Changed?.Invoke();
    }
    internal static bool Check(string file)
    {
        var library=new SavedPages(file);
        library.Bookmarks.Add(("Favorite","https://example.org/"));
        library.Reading.Add(("Article","https://example.org/article"));
        library.Commit();
        var restored=new SavedPages(file);
        if(!restored.Bookmarks.SequenceEqual(library.Bookmarks) || !restored.Reading.SequenceEqual(library.Reading))return false;
        restored.Reading.Clear();
        restored.Commit();
        var final=new SavedPages(file);
        return final.Bookmarks.SequenceEqual(library.Bookmarks) && final.Reading.Count==0;
    }
}

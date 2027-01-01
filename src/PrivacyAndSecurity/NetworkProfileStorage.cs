using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

internal static class NetworkProfileStorage
{
    private const string Dll="WebKit2.dll";
    [DllImport(Dll,CallingConvention=CallingConvention.StdCall,CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int ScarfariNetworkStorageFolder(StringBuilder destination,uint capacity);
    [DllImport(Dll,CallingConvention=CallingConvention.StdCall,CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int ScarfariSetProfileScope(string profileId);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern SafeFileHandle CreateFileW(string file,uint access,uint share,nint security,uint creation,uint flags,nint template);
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoNative {
        internal uint Attributes;
        internal uint CreationLow,CreationHigh,AccessLow,AccessHigh,WriteLow,WriteHigh;
        internal uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfoNative info);
    private const uint ReadAttributes=0x80,GenericRead=0x80000000,OpenExisting=3,BackupSemantics=0x02000000,OpenReparsePoint=0x00200000,
        AttributeDirectory=0x10,AttributeReparse=0x400,ShareRead=1,ShareWrite=2;
    internal static void Initialize(string id)
    {
        // Native role identities include the trusted logical profile ID.
        if(ScarfariSetProfileScope(id)!=1)throw new IOException("Scarfari could not select the isolated profile identity.");
    }
    private static SafeFileHandle OpenGuard(string path,bool directory)
    {
        var h=CreateFileW(path,directory?ReadAttributes:GenericRead, directory?ShareRead|ShareWrite:ShareRead,0,OpenExisting,
            OpenReparsePoint|(directory?BackupSemantics:0),0);
        if(h.IsInvalid){h.Dispose();throw new IOException("Unable to open a protected site-storage entry.");}
        if(!GetFileInformationByHandle(h,out var info)||((info.Attributes&AttributeDirectory)!=0)!=directory||
            (info.Attributes&AttributeReparse)!=0||(!directory&&info.Links!=1)){
            h.Dispose();throw new IOException("A site-storage entry is redirected or linked.");
        }
        return h;
    }
    private static string Folder()
    {
        var dest=new StringBuilder(32768);
        if(ScarfariNetworkStorageFolder(dest,(uint)dest.Capacity)!=1)
            throw new IOException("Unable to resolve the isolated Network storage.");
        var container=Path.GetFullPath(dest.ToString());
        if(!Directory.Exists(container))throw new IOException("Network storage folder missing.");
        for(DirectoryInfo? item=new DirectoryInfo(container);item is not null;item=item.Parent)
            if((item.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Network storage redirected.");
        return container;
    }
    private static void CopyTree(string source,string destination)
    {
        // Hold each directory open without delete sharing while descending.
        using var guard=OpenGuard(source,true);
        Directory.CreateDirectory(destination);
        using var destinationGuard=OpenGuard(destination,true);
        foreach(string entry in Directory.EnumerateFileSystemEntries(source)) {
            string name=Path.GetFileName(entry),target=Path.Combine(destination,name);
            var attrs=File.GetAttributes(entry);
            if((attrs&FileAttributes.ReparsePoint)!=0)throw new IOException("A legacy site-storage entry is redirected.");
            if((attrs&FileAttributes.Directory)!=0)CopyTree(entry,target);
            else {
                using var sourceHandle=OpenGuard(entry,false);
                using var input=new FileStream(sourceHandle,FileAccess.Read);
                byte[] original=SHA256.HashData(input);input.Position=0;
                using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    input.CopyTo(output);output.Flush(true);
                }
                using var targetHandle=OpenGuard(target,false);
                using var verify=new FileStream(targetHandle,FileAccess.Read);
                if(!CryptographicOperations.FixedTimeEquals(original,SHA256.HashData(verify)))
                    throw new IOException("A migrated site-storage file could not be verified.");
            }
        }
    }
    internal static string Open(string logicalRoot,bool fixture)
    {
        string name=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(logicalRoot).ToUpperInvariant()))).ToLowerInvariant();
        string basePath=Path.Combine(Folder(),fixture?"ScarfariSyntheticStores":"ScarfariWebsiteStores");
        Directory.CreateDirectory(basePath);
        using var baseGuard=OpenGuard(basePath,true);
        string target=Path.Combine(basePath,name);
        if(Directory.Exists(target)){
            using var g=OpenGuard(target,true);
            if(!File.Exists(Path.Combine(target,".scarfari-migration-v1")))throw new IOException("An incomplete migrated site store exists.");
            using var marker=OpenGuard(Path.Combine(target,".scarfari-migration-v1"),false);
            return target;
        }
        // Atomic rename after verified copy; original site data is never deleted.
        // A failed transaction leaves its unique temporary folder, never the target.
        string temporary=Path.Combine(basePath,name+".pending-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        using(var oldRoot=OpenGuard(logicalRoot,true)){
            foreach(string part in new[]{"Data","Cache"}){
                string previous=Path.Combine(logicalRoot,part),next=Path.Combine(temporary,part);
                if(Directory.Exists(previous))CopyTree(previous,next);
                else if(File.Exists(previous))throw new IOException("Legacy site-storage directory is not a directory.");
                else Directory.CreateDirectory(next);
            }
            using var marker=new FileStream(Path.Combine(temporary,".scarfari-migration-v1"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            marker.Write("Scarfari site store v1"u8);marker.Flush(true);
        }
        Directory.Move(temporary,target);
        return target;
    }
    internal static bool FixtureHasStore(string logicalRoot,bool cookieDatabase=false)
    {
        if(!Program.IsAutomatedFixture)return false;
        string name=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(logicalRoot).ToUpperInvariant()))).ToLowerInvariant();
        var path=Path.Combine(Folder(),"ScarfariSyntheticStores",name);
        if(!Directory.Exists(path)||!Directory.Exists(Path.Combine(path,"Data")))return false;
        using var guard=OpenGuard(path,true);
        if(!cookieDatabase)return true;
        var db=Path.Combine(path,"Data","Cookies.db");
        if(!File.Exists(db))return false;
        using var handle=CreateFileW(db,GenericRead,ShareRead|ShareWrite,0,OpenExisting,OpenReparsePoint,0);
        if(handle.IsInvalid || !GetFileInformationByHandle(handle,out var info) ||
            (info.Attributes&(AttributeDirectory|AttributeReparse))!=0 || info.Links!=1)return false;
        using var file=new FileStream(handle,FileAccess.Read);
        Span<byte> magic=stackalloc byte[16];
        return file.Read(magic)==16&&magic.SequenceEqual("SQLite format 3\0"u8);
    }
    internal static bool CheckMigration(string logicalRoot)
    {
        if(!Program.IsAutomatedFixture)return false;
        Directory.CreateDirectory(Path.Combine(logicalRoot,"Data"));
        Directory.CreateDirectory(Path.Combine(logicalRoot,"Cache"));
        var old=Path.Combine(logicalRoot,"Data","synthetic.txt");File.WriteAllText(old,"synthetic migration fixture");
        using var guard=new FileStream(Path.Combine(logicalRoot,"owner.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        string moved=Open(logicalRoot,true);
        string copied=Path.Combine(moved,"Data","synthetic.txt");
        if(File.ReadAllText(copied)!="synthetic migration fixture"||File.ReadAllText(old)!="synthetic migration fixture")return false;
        File.WriteAllText(copied,"new store fixture");
        return Open(logicalRoot,true)==moved&&File.ReadAllText(copied)=="new store fixture"&&File.ReadAllText(old)=="synthetic migration fixture";
    }
}

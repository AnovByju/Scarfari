import os
"""Separate provenance-gated Windows custom drop experiment; never activates DLL."""
from pathlib import Path
import ctypes,hashlib,os,re,shutil,subprocess,difflib
root=Path(os.environ.get("SCARFARI_NATIVE_TEST_ROOT", str(Path(__file__).resolve().parents[2] / "TestResults")))
eng=root/'webkit-native-build/engine-rel'
src=root/'webkit-native-mse-source'
here=Path(__file__).resolve().parent
lab=here.parents[1]/'TestResults'
restricted=lab/'native-drop-input-lifetime'
prior=lab/'native-drop-form-combined'
out=lab/'native-drop-custom-provenance'
out.mkdir(parents=True,exist_ok=True)
assert hashlib.sha256((prior/'WebKit2.dll').read_bytes()).hexdigest()=='180811cd41d2551a9ba1178c86f16bf0913422e884f7f5130c9ed1ab79c91609'
for report in ('native-drop-restricted.txt','form-mutation.txt','links.txt','preview-profile.txt'):
    assert (prior/report).read_text(encoding='utf-8-sig').startswith('PASS'),report
def reserve():
    if shutil.disk_usage(out).free<5.6*1024**3:raise SystemExit('Disk reserve; not building')
def sub(s,a,b):
    assert s.count(a)==1,(a[:90],s.count(a))
    return s.replace(a,b)
def stage(p,s):
    q=out/p.name
    if not q.exists() or q.read_text(encoding='utf8')!=s:q.write_text(s,encoding='utf8',newline='\n')
    return q
# This separate candidate keeps all restricted lifetime, path and exact native
# grant checks intact. DHTML targets require an accepted native copy operation.
view=src/'Source/WebKit/UIProcess/win/WebView.cpp'
v=(restricted/'WebView.cpp').read_text(encoding='utf8')
v=sub(v,'return handling==WebCore::DragHandlingMethod::UploadFile;','return handling==WebCore::DragHandlingMethod::UploadFile || handling==WebCore::DragHandlingMethod::NonDefault;')
stage(view,v)
pb=src/'Source/WebCore/platform/win/PasteboardWin.cpp'
p=pb.read_text(encoding='utf8')
# The private provenance key exists only on the sanitized WebCore pasteboard,
# never the serialized DragDataMap or any writable native COM object. Real
# file names MUST equal the UI-approved list. Before Drop, only empty
# placeholders are accepted; they expose the standard Files type, not data.
p=sub(p,'''// static
std::unique_ptr<Pasteboard> Pasteboard::create(const DragData& dragData)
{
    if (dragData.platformData())
        return makeUnique<Pasteboard>(dragData.createPasteboardContext(), dragData.platformData());
    // FIXME: Should add a const overload of dragDataMap so we don't need a const_cast here.
    return makeUnique<Pasteboard>(dragData.createPasteboardContext(), const_cast<DragData&>(dragData).dragDataMap());
}''','''// Private non-CLIPFORMAT marker on the sanitized in-process pasteboard only.
// This value is never accepted from IPC or a writable page/clipboard object.
static constexpr unsigned scarfariAuthorizedExternalFileDrop = 0xFFFFFFFDu;
static bool scarfariOrdinaryFilePath(const String& path)
{
    if (path.length()<4 || path.length()>32767)
        return false;
    auto drive=path[0];
    return ((drive>='A' && drive<='Z') || (drive>='a' && drive<='z'))
        && path[1]==':' && path[2]=='\\\\' && !path.substring(2).contains(':')
        && !path.contains(static_cast<char16_t>(0));
}
// static
std::unique_ptr<Pasteboard> Pasteboard::create(const DragData& dragData)
{
    // Clipboard and page-owned writable COM objects never receive authorization.
    if (dragData.platformData())
        return makeUnique<Pasteboard>(dragData.createPasteboardContext(), dragData.platformData());
    auto map=const_cast<DragData&>(dragData).dragDataMap();
    bool forged=map.contains(scarfariAuthorizedExternalFileDrop);
    map.remove(scarfariAuthorizedExternalFileDrop);
    auto files=map.find(CF_HDROP);
    if (files!=map.end()) {
        bool valid=!forged && !dragData.flags().contains(DragApplicationFlags::IsSource)
            && map.size()==1 && !files->value.isEmpty() && files->value.size()<=128;
        auto& selected=dragData.fileNames();
        if (valid && selected.isEmpty()) {
            // DragEnter/Over metadata: only blank count placeholders, no paths.
            for (auto& path : files->value)
                valid &= path.isEmpty();
        } else if (valid) {
            valid=selected==files->value;
            for (auto& path : files->value)
                valid &= scarfariOrdinaryFilePath(path);
        }
        if (valid)
            map.set(scarfariAuthorizedExternalFileDrop, Vector<String>{});
        else
            map.remove(CF_HDROP);
    }
    return makeUnique<Pasteboard>(dragData.createPasteboardContext(),map);
}''')
p=sub(p,'''        for (DragDataMap::const_iterator it = m_dragDataMap.begin(); it != m_dragDataMap.end(); ++it) {
            FORMATETC data;''','''        for (DragDataMap::const_iterator it = m_dragDataMap.begin(); it != m_dragDataMap.end(); ++it) {
#if ENABLE(DRAG_SUPPORT)
            if (it->key == scarfariAuthorizedExternalFileDrop)
                continue;
#endif
            FORMATETC data;''')
p=sub(p,'''Pasteboard::FileContentState Pasteboard::fileContentState()
{
    // FIXME:''','''Pasteboard::FileContentState Pasteboard::fileContentState()
{
#if ENABLE(DRAG_SUPPORT)
    // Protected hover exposes only the Files type; no readable file paths.
    if (m_dragDataMap.contains(scarfariAuthorizedExternalFileDrop) && m_dragDataMap.contains(CF_HDROP))
        return FileContentState::MayContainFilePaths;
#endif
    // FIXME:''')
p=sub(p,'''    for (auto& filename : list->value)
        reader.readFilename(filename);''','''    for (auto& filename : list->value) {
        // Blank metadata placeholders can never become File objects.
        if (!filename.isEmpty())
            reader.readFilename(filename);
    }''')
stage(pb,p)
dt=src/'Source/WebCore/dom/DataTransfer.cpp'
d=dt.read_text(encoding='utf8')
d=sub(d,'''#elif PLATFORM(GTK) || PLATFORM(WPE)
    // File drag access is disabled until''','''#elif PLATFORM(WIN) && ENABLE(DRAG_SUPPORT)
    // Keep the 271957 protection for all clipboard, arbitrary URI, page-
    // initiated and writable data. Only the external native OLE map passed
    // through the validated Pasteboard::create has the private proof marker.
    static constexpr unsigned scarfariAuthorizedExternalFileDrop = 0xFFFFFFFDu;
    return forFileDrag() && m_pasteboard && m_pasteboard->dragDataMap().size()==2
        && m_pasteboard->dragDataMap().contains(15) // CF_HDROP
        && m_pasteboard->dragDataMap().contains(scarfariAuthorizedExternalFileDrop);
#elif PLATFORM(GTK) || PLATFORM(WPE)
    // File drag access is disabled until''')
stage(dt,d)
unity=eng/'WebCore/DerivedSources/unified-sources/UnifiedSource-dom-6.cpp'
u=unity.read_text(encoding='utf8')
u=sub(u,'#include "dom\\DataTransfer.cpp"','#include "'+(out/dt.name).as_posix()+'"')
stage(unity,u)
patch=[]
for pth,new,old in [(view,v,(restricted/'WebView.cpp').read_text(encoding='utf8')),(pb,p,pb.read_text(encoding='utf8')),(dt,d,dt.read_text(encoding='utf8'))]:
    rel=pth.relative_to(src).as_posix()
    patch.extend(difflib.unified_diff(old.splitlines(True),new.splitlines(True),'a/'+rel,'b/'+rel))
(here/'custom-provenance.patch').write_text(''.join(patch),encoding='utf8',newline='\n')
vc=Path('C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools/VC/Tools')
sdk=Path('C:/Program Files (x86)/Windows Kits/10')
os.environ['INCLUDE']=';'.join(map(str,[vc/'MSVC/14.44.35207/include']+[sdk/'Include/10.0.26100.0'/x for x in ['ucrt','um','shared','winrt']]))
os.environ['LIB']=';'.join(map(str,[vc/'MSVC/14.44.35207/lib/x64']+[sdk/'Lib/10.0.26100.0'/x/'x64' for x in ['ucrt','um']]))
llvm=vc/'Llvm/x64/bin'
lines=(eng/'build.ninja').read_text().splitlines()
args=(prior/'link.rsp').read_text()
parse=ctypes.windll.shell32.CommandLineToArgvW
parse.argtypes=[ctypes.c_wchar_p,ctypes.POINTER(ctypes.c_int)]
parse.restype=ctypes.POINTER(ctypes.c_wchar_p)
for path in (view,pb,unity):
    reserve()
    i=next(i for i,l in enumerate(lines) if l.startswith('build Source\\') and path.name+'.obj:' in l)
    attrs=dict(l.strip().split(' = ',1) for l in lines[i+1:i+8] if ' = ' in l)
    argc=ctypes.c_int();ptr=parse('clang '+' '.join(attrs[k] for k in ('DEFINES','INCLUDES','FLAGS')),ctypes.byref(argc))
    flags=[ptr[j] for j in range(1,argc.value)];ctypes.windll.kernel32.LocalFree(ctypes.cast(ptr,ctypes.c_void_p))
    obj=out/(path.name+'.obj');rsp=out/(path.name+'.rsp')
    response=subprocess.list2cmdline([*flags,'/I'+str(path.parent),'/I'+str(dt.parent),'/Fo'+str(obj),'-c','--',str(out/path.name)])
    if not rsp.exists() or rsp.read_text()!=response:rsp.write_text(response,encoding='utf8')
    if not obj.exists() or obj.stat().st_mtime<max((out/path.name).stat().st_mtime,rsp.stat().st_mtime,(out/dt.name).stat().st_mtime if path==unity else 0):
        print('Compile',path.name,flush=True);subprocess.run([llvm/'clang-cl.exe','@'+str(rsp)],cwd=eng,check=True)
    args,n=re.subn(r'(?:"[^"]+[\\/]'+re.escape(path.name)+r'\.obj"|\S+[\\/]'+re.escape(path.name)+r'\.obj)(?=\s|$)',lambda m:'"'+str(obj)+'"',args)
    assert n==1,(path.name,n)
reserve()
rsp=out/'link.rsp';rsp.write_text(args)
i=next(i for i,l in enumerate(lines) if l.startswith('build bin\\WebKit2.dll lib\\WebKit2.lib:'))
flags=[f for f in lines[i+3].split(' = ',1)[1].split() if f.upper()!='/DEBUG']
print('Link separate custom provenance candidate without PDB',flush=True)
subprocess.run([llvm/'lld-link.exe','/nologo','@'+str(rsp),'/out:'+str(out/'WebKit2.dll'),'/implib:'+str(out/'WebKit2.lib'),'/dll','/version:0.0',*flags],cwd=eng,check=True)
print('Custom candidate SHA256',hashlib.sha256((out/'WebKit2.dll').read_bytes()).hexdigest(),flush=True)


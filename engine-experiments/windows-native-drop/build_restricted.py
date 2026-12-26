import os
"""Restricted lifecycle-safe candidate; never mutates the previous binary."""
from pathlib import Path
import ctypes,hashlib,os,re,shutil,subprocess,difflib
root=Path(os.environ.get("SCARFARI_NATIVE_TEST_ROOT", str(Path(__file__).resolve().parents[2] / "TestResults")))
eng=root/'webkit-native-build/engine-rel'
src=root/'webkit-native-mse-source'
here=Path(__file__).resolve().parent
lab=here.parents[1]/'TestResults'
prior=lab/'native-drop-experiment'
out=lab/'native-drop-input-lifetime'
out.mkdir(parents=True,exist_ok=True)
assert hashlib.sha256((prior/'WebKit2.dll').read_bytes()).hexdigest()=='26780ced77d300b1f59f646cee1026db01dc34f64124ba2609d6795862f97090'
def reserve():
    if shutil.disk_usage(out).free<5.6*1024**3:raise SystemExit('Disk safety reserve; not building')
def sub(s,a,b):
    assert s.count(a)==1,(a[:90],s.count(a))
    return s.replace(a,b)
def stage(p,s):
    q=out/p.name
    if not q.exists() or q.read_text(encoding='utf8')!=s:q.write_text(s,encoding='utf8',newline='\n')
    return q
v=(prior/'WebView.cpp').read_text(encoding='utf8')
# Restrict this release candidate to actual upload inputs only. Browser DHTML
# file grants remain intentionally disabled until separately secure.
v=sub(v,'return handling==WebCore::DragHandlingMethod::UploadFile || handling==WebCore::DragHandlingMethod::NonDefault;',
      'return handling==WebCore::DragHandlingMethod::UploadFile;')
# Store selected names only in native UI memory and compare exact payload again
# on Drop. No pathname crosses IPC until the accepted and unexpired Drop.
v=sub(v,'m_count=readFiles(object,nullptr);','m_count=readFiles(object,&m_expectedFiles);')
v=sub(v,'if (readFiles(object,&files)!=m_count || files.size()!=m_count || !samePage())',
      'if (readFiles(object,&files)!=m_count || files!=m_expectedFiles || !samePage())')
v=sub(v,'        m_count=0;\n        m_page->performDragOperation', '        m_count=0;\n        m_expectedFiles.clear();\n        m_page->performDragOperation')
v=sub(v,'        m_state.reset(); m_count=0; m_frame.reset();',
      '        m_state.reset(); m_count=0; m_frame.reset(); m_expectedFiles.clear();')
v=sub(v,'    unsigned m_count{0};','    unsigned m_count{0};\n    Vector<String> m_expectedFiles;')
# Hide or detach expires the exact drag authority, even if the page is later shown.
v=sub(v,'    case WM_SHOWWINDOW:\n        lResult = onShowWindowEvent',
      '    case WM_SHOWWINDOW:\n#if ENABLE(DRAG_SUPPORT)\n        if (!wParam) cancelScarfariDropTarget(hWnd);\n#endif\n        lResult = onShowWindowEvent')
v=sub(v,'void WebView::setIsInWindow(bool isInWindow)\n{\n    m_isInWindow',
      'void WebView::setIsInWindow(bool isInWindow)\n{\n#if ENABLE(DRAG_SUPPORT)\n    if (!isInWindow) cancelScarfariDropTarget(m_window);\n#endif\n    m_isInWindow')
v=sub(v,'static void cancelScarfariDropTarget(HWND window)','void cancelScarfariDropTarget(HWND window)')
view=src/'Source/WebKit/UIProcess/win/WebView.cpp'
stage(view,v)
pc=src/'Source/WebKit/UIProcess/win/PageClientImpl.cpp'
c=pc.read_text(encoding='utf8')
c=sub(c,'namespace WebKit {','namespace WebKit {\n#if ENABLE(DRAG_SUPPORT)\nvoid cancelScarfariDropTarget(HWND);\n#endif')
# This Windows callback was still a stub; WebView's main-document cancellation
# had never been reached. Commit and finish expire any previous drag state.
c=sub(c,'void PageClientImpl::didCommitLoadForMainFrame(const String& /* mimeType */, bool /* useCustomContentProvider */ )\n{\n    notImplemented();\n}',
      'void PageClientImpl::didCommitLoadForMainFrame(const String& /* mimeType */, bool useCustomContentProvider)\n{\n#if ENABLE(DRAG_SUPPORT)\n    cancelScarfariDropTarget(m_view.window());\n#endif\n    (void)useCustomContentProvider;\n}')
c=sub(c,'void PageClientImpl::didFinishNavigation(API::Navigation*)\n{\n    notImplemented();\n}',
      'void PageClientImpl::didFinishNavigation(API::Navigation*)\n{\n#if ENABLE(DRAG_SUPPORT)\n    cancelScarfariDropTarget(m_view.window());\n#endif\n}')
stage(pc,c)
# Keep reproducible delta; previous hardened IPC objects and source are unchanged.
patch=[]
for p,new in [(view,v),(pc,c)]:
    old=(prior/'WebView.cpp').read_text(encoding='utf8') if p==view else p.read_text(encoding='utf8')
    rel=p.relative_to(src).as_posix()
    patch.extend(difflib.unified_diff(old.splitlines(True),new.splitlines(True),'a/'+rel,'b/'+rel))
(here/'restricted-lifetime.patch').write_text(''.join(patch),encoding='utf8',newline='\n')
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
for p in (view,pc):
    reserve()
    i=next(i for i,l in enumerate(lines) if l.startswith('build Source\\') and p.name+'.obj:' in l)
    attrs=dict(l.strip().split(' = ',1) for l in lines[i+1:i+8] if ' = ' in l)
    argc=ctypes.c_int();ptr=parse('clang '+' '.join(attrs[k] for k in ('DEFINES','INCLUDES','FLAGS')),ctypes.byref(argc))
    flags=[ptr[j] for j in range(1,argc.value)];ctypes.windll.kernel32.LocalFree(ctypes.cast(ptr,ctypes.c_void_p))
    obj=out/(p.name+'.obj');rsp=out/(p.name+'.rsp')
    response=subprocess.list2cmdline([*flags,'/I'+str(p.parent),'/Fo'+str(obj),'-c','--',str(out/p.name)])
    if not rsp.exists() or rsp.read_text()!=response:rsp.write_text(response,encoding='utf8')
    if not obj.exists() or obj.stat().st_mtime<max((out/p.name).stat().st_mtime,rsp.stat().st_mtime):
        print('Compile',p.name,flush=True);subprocess.run([llvm/'clang-cl.exe','@'+str(rsp)],cwd=eng,check=True)
    args,n=re.subn(r'(?:"[^"]+'+re.escape(p.name)+r'\.obj"|\S+'+re.escape(p.name)+r'\.obj)',lambda m:'"'+str(obj)+'"',args)
    assert n==1,(p.name,n)
reserve()
rsp=out/'link.rsp';rsp.write_text(args)
i=next(i for i,l in enumerate(lines) if l.startswith('build bin\\WebKit2.dll lib\\WebKit2.lib:'))
flags=[f for f in lines[i+3].split(' = ',1)[1].split() if f.upper()!='/DEBUG']
print('Link restricted lifetime candidate without PDB',flush=True)
subprocess.run([llvm/'lld-link.exe','/nologo','@'+str(rsp),'/out:'+str(out/'WebKit2.dll'),'/implib:'+str(out/'WebKit2.lib'),'/dll','/version:0.0',*flags],cwd=eng,check=True)
print('Restricted candidate SHA256',hashlib.sha256((out/'WebKit2.dll').read_bytes()).hexdigest(),flush=True)


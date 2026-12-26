import os
"""Isolated experiment only; never writes the shared native source or runtime."""
from pathlib import Path
import os, re, subprocess, difflib, ctypes, shutil, sys, hashlib
root=Path(os.environ.get("SCARFARI_NATIVE_TEST_ROOT", str(Path(__file__).resolve().parents[2] / "TestResults")))
eng=root/'webkit-native-build/engine-rel'
src=root/'webkit-native-mse-source'
prev=root/'webkit-native-build/page-load-20261223/native'
out=Path(__file__).resolve().parents[2]/'TestResults/native-drop-experiment'
out.mkdir(parents=True,exist_ok=True)
basehash=hashlib.sha256((prev/'WebKit2.dll').read_bytes()).hexdigest()
assert basehash=="a8f8099db4a105b9d77068a97b7d94cc1856e3946c10a8cf535a0cb497730ce1",basehash
def reserve():
    free=shutil.disk_usage(out).free
    if free<5.6*1024**3:raise SystemExit(f"Storage guard: {free/1024**3:.2f} GiB; reserve 5.6 GiB before compile/link")
reserve()
def replace(s,a,b):
    assert s.count(a)==1,(a[:100],s.count(a))
    return s.replace(a,b,1)
def stage(source,content):
    p=out/source.name
    if not p.exists() or p.read_text(encoding='utf-8')!=content:
        p.write_text(content,encoding='utf-8',newline='\n')
    return p
view=src/'Source/WebKit/UIProcess/win/WebView.cpp'
v=view.read_text(encoding='utf-8')
v=replace(v,'#include "WebPageProxy.h"','#include "WebPageProxy.h"\n#include "WebFrameProxy.h"\n#include "PageLoadState.h"\n#include <WebCore/DragData.h>\n#include <ole2.h>\n#include <shellapi.h>\n#include <atomic>\n#include <memory>\n#include <cwchar>')
v=replace(v,'namespace WebKit {','namespace WebKit {\n'+(Path(__file__).with_name('WinDropTarget.inc').read_text(encoding='utf-8-sig')))
v=replace(v,'    case WM_DESTROY:\n        m_isBeingDestroyed = true;', '    case WM_DESTROY:\n#if ENABLE(DRAG_SUPPORT)\n        revokeScarfariDropTarget(hWnd);\n#endif\n        m_isBeingDestroyed = true;')
v=replace(v,'    m_page->setIntrinsicDeviceScaleFactor(deviceScaleFactorForWindow(m_window));','    m_page->setIntrinsicDeviceScaleFactor(deviceScaleFactorForWindow(m_window));\n#if ENABLE(DRAG_SUPPORT)\n    registerScarfariDropTarget(m_window,*m_page);\n#endif')
v=replace(v,'void WebView::didCommitLoadForMainFrame(bool useCustomRepresentation)\n{\n}','void WebView::didCommitLoadForMainFrame(bool useCustomRepresentation)\n{\n#if ENABLE(DRAG_SUPPORT)\n    cancelScarfariDropTarget(m_window);\n#endif\n}')
stage(view,v)
data=src/'Source/WebCore/platform/win/DragDataWin.cpp'
d=data.read_text(encoding='utf-8')
d=replace(d,'    , m_applicationFlags(flags)\n    , m_pageID(pageID)','    , m_applicationFlags(flags)\n    , m_dragDestinationActionMask({ DragDestinationAction::DHTML, DragDestinationAction::Edit })\n    , m_pageID(pageID)')
d=replace(d,'    if (!m_dragDataMap.isEmpty() || !m_platformDragData)\n        return m_dragDataMap;','    if (m_disallowFileAccess) {\n        m_dragDataMap.remove(cfHDropFormat()->cfFormat);\n        return m_dragDataMap;\n    }\n    if (!m_dragDataMap.isEmpty() || !m_platformDragData)\n        return m_dragDataMap;')
a=d.index('unsigned DragData::numberOfFiles() const')
b=d.index('bool DragData::containsPlainText()',a)
d=d[:a]+'''unsigned DragData::numberOfFiles() const
{
    if (m_disallowFileAccess)
        return 0;
    if (!m_platformDragData)
        return m_dragDataMap.get(cfHDropFormat()->cfFormat).size();
    STGMEDIUM medium { };
    if (FAILED(m_platformDragData->GetData(cfHDropFormat(), &medium)))
        return 0;
    unsigned count = medium.tymed == TYMED_HGLOBAL && medium.hGlobal
        ? DragQueryFileW(reinterpret_cast<HDROP>(medium.hGlobal), 0xFFFFFFFF, nullptr, 0) : 0;
    ReleaseStgMedium(&medium);
    return count;
}

Vector<String> DragData::asFilenames() const
{
    if (m_disallowFileAccess)
        return { };
    if (!m_platformDragData)
        return m_dragDataMap.get(cfHDropFormat()->cfFormat);
    Vector<String> result;
    STGMEDIUM medium { };
    if (FAILED(m_platformDragData->GetData(cfHDropFormat(), &medium)))
        return result;
    if (medium.tymed == TYMED_HGLOBAL && medium.hGlobal) {
        auto drop = reinterpret_cast<HDROP>(medium.hGlobal);
        unsigned count = DragQueryFileW(drop, 0xFFFFFFFF, nullptr, 0);
        for (unsigned i=0; i<count; ++i) {
            UINT length=DragQueryFileW(drop,i,nullptr,0);
            if (!length || length>32767)
                continue;
            Vector<wchar_t> path(length+1);
            if (DragQueryFileW(drop,i,path.mutableSpan().data(),length+1)==length)
                result.append(String(path.mutableSpan().data()));
        }
    }
    ReleaseStgMedium(&medium);
    return result;
}

'''+d[b:]
d=replace(d,'bool DragData::containsCompatibleContent(DraggingPurpose) const\n{','bool DragData::containsCompatibleContent(DraggingPurpose purpose) const\n{\n    if (purpose == DraggingPurpose::ForFileUpload && containsFiles() && !m_disallowFileAccess)\n        return true;')
stage(data,d)
gen=eng/'WebKit/DerivedSources/GeneratedSerializersShared.cpp'
g=gen.read_text(encoding='utf-8')
a=g.index('void ArgumentCoder<WebCore::DragData>::encode')
b=g.index('void ArgumentCoder<WebCore::DictationAlternative>::encode',a)
h=g[a:b]
h=replace(h,'    encoder << instance.pageID();','''    encoder << instance.pageID();
#if PLATFORM(WIN)
    // Keep map-backed external file metadata/payload across IPC. No OLE
    // interface travels across the process boundary.
    encoder << const_cast<WebCore::DragData&>(instance).dragDataMap();
    encoder << instance.fileNames();
#endif''')
h=replace(h,'    if (!decoder.isValid()) [[unlikely]]\n        return std::nullopt;\n    return {','''#if PLATFORM(WIN)
    auto map = decoder.decode<WebCore::DragDataMap>();
    auto selectedFiles = decoder.decode<Vector<String>>();
    if (!decoder.isValid() || !dragDestinationActionMask || !map || !selectedFiles || map->size()>1 || (!map->isEmpty() && !map->contains(15)) || selectedFiles->size()>128)
        return std::nullopt;
    // CF_HDROP is standard Windows format 15. Reject malformed/inconsistent
    // map payloads; the UI owns approved paths and only sends them on Drop.
    auto paths = map->get(15);
    if (paths.size()>128 || (!selectedFiles->isEmpty() && paths!=*selectedFiles))
        return std::nullopt;
    for (auto& path : paths) {
        if (path.length()>32767 || (selectedFiles->isEmpty() && !path.isEmpty()))
            return std::nullopt;
    }
    WebCore::DragData data { *map, *clientPosition, *globalPosition, *draggingSourceOperationMask, *flags, *pageID };
    data.setFileNames(*selectedFiles);
    return data;
#else
    if (!decoder.isValid()) [[unlikely]]
        return std::nullopt;
    return {''')
h=replace(h,'    };\n}\n\n#endif','    };\n#endif\n}\n\n#endif')
stage(gen,g[:a]+h+g[b:])
# Build only three isolated objects, then reuse the exact current tuned link
# response, omitting /DEBUG to avoid the 1.4 GiB PDB.
vc=Path('C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools/VC/Tools')
sdk=Path('C:/Program Files (x86)/Windows Kits/10')
os.environ['INCLUDE']=';'.join(map(str,[vc/'MSVC/14.44.35207/include']+[sdk/'Include/10.0.26100.0'/x for x in ['ucrt','um','shared','winrt']]))
os.environ['LIB']=';'.join(map(str,[vc/'MSVC/14.44.35207/lib/x64']+[sdk/'Lib/10.0.26100.0'/x/'x64' for x in ['ucrt','um']]))
llvm=vc/'Llvm/x64/bin'
lines=(eng/'build.ninja').read_text().splitlines()
args=(prev/'link.rsp').read_text()
parse=ctypes.windll.shell32.CommandLineToArgvW
parse.argtypes=[ctypes.c_wchar_p,ctypes.POINTER(ctypes.c_int)]
parse.restype=ctypes.POINTER(ctypes.c_wchar_p)
for p in (view,data,gen):
    reserve()
    i=next(i for i,l in enumerate(lines) if l.startswith('build Source\\') and p.name+'.obj:' in l)
    attrs=dict(l.strip().split(' = ',1) for l in lines[i+1:i+8] if ' = ' in l)
    argc=ctypes.c_int()
    ptr=parse('clang '+' '.join(attrs[k] for k in ('DEFINES','INCLUDES','FLAGS')),ctypes.byref(argc))
    flags=[ptr[j] for j in range(1,argc.value)]
    ctypes.windll.kernel32.LocalFree(ctypes.cast(ptr,ctypes.c_void_p))
    obj=out/(p.name+'.obj')
    rsp=out/(p.name+'.rsp')
    response=subprocess.list2cmdline([*flags,'/I'+str(p.parent),'/Fo'+str(obj),'-c','--',str(out/p.name)])
    if not rsp.exists() or rsp.read_text()!=response:rsp.write_text(response,encoding='utf-8')
    if not obj.exists() or obj.stat().st_mtime < max((out/p.name).stat().st_mtime,rsp.stat().st_mtime):
        print('Compile',p.name,flush=True)
        subprocess.run([llvm/'clang-cl.exe','@'+str(rsp)],cwd=eng,check=True)
    args,n=re.subn(r'\S+'+re.escape(p.name)+r'\.obj',lambda m:'"'+str(obj)+'"',args)
    assert n==1,(p.name,n)
reserve()
rsp=out/'link.rsp';rsp.write_text(args)
i=next(i for i,l in enumerate(lines) if l.startswith('build bin\\WebKit2.dll lib\\WebKit2.lib:'))
flags=[f for f in lines[i+3].split(' = ',1)[1].split() if f.upper()!='/DEBUG']
print('Link candidate without PDB',flush=True)
subprocess.run([llvm/'lld-link.exe','/nologo','@'+str(rsp),'/out:'+str(out/'WebKit2.dll'),'/implib:'+str(out/'WebKit2.lib'),'/dll','/version:0.0',*flags],cwd=eng,check=True)
print('Candidate only:',out/'WebKit2.dll',flush=True)


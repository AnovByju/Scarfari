import os
from pathlib import Path
import ctypes,os,re,hashlib,shutil,subprocess,difflib
root=Path(os.environ.get("SCARFARI_NATIVE_TEST_ROOT", str(Path(__file__).resolve().parents[2] / "TestResults")))
eng=root/'webkit-native-build/engine-rel'
src=root/'webkit-native-mse-source'
out=root/'webkit-native-build/form-reentrancy-20261224/native'
out.mkdir(parents=True,exist_ok=True)
assert shutil.disk_usage(out).free>8*1024**3
source=src/'Source/WebCore/html/HTMLFormElement.cpp'
old=source.read_text(encoding='utf8')
before='''    unsigned submissionTriggerCount = 0;
    for (auto& listedElement : borrow(m_listedElements)) {
        RefPtr formElement = dynamicDowncast<HTMLFormControlElement>(*listedElement);
        if (!formElement)
            continue;
        if (formElement->isSuccessfulSubmitButton()) {
            formElement->dispatchSimulatedClick(&event);
            return;
        }
        if (formElement->canTriggerImplicitSubmission())
            ++submissionTriggerCount;
    }

    if (!submissionTriggerCount)'''
after='''    unsigned submissionTriggerCount = 0;
    RefPtr<HTMLFormControlElement> submitButton;
    for (auto& listedElement : borrow(m_listedElements)) {
        RefPtr formElement = dynamicDowncast<HTMLFormControlElement>(*listedElement);
        if (!formElement)
            continue;
        if (formElement->isSuccessfulSubmitButton()) {
            submitButton = WTF::move(formElement);
            break;
        }
        if (formElement->canTriggerImplicitSubmission())
            ++submissionTriggerCount;
    }

    // The simulated click can run script that adds or removes form controls.
    // Release the borrowed list before dispatching the reentrant DOM event.
    if (submitButton) {
        submitButton->dispatchSimulatedClick(&event);
        return;
    }

    if (!submissionTriggerCount)'''
assert old.count(before)==1
new=old.replace(before,after)
local=out/source.name
local.write_text(new,encoding='utf8',newline='\n')
unity=eng/'WebCore/DerivedSources/unified-sources/UnifiedSource-html-8.cpp'
u=unity.read_text(encoding='utf8')
inc=r'#include "html\HTMLFormElement.cpp"'
assert u.count(inc)==1
staged=out/unity.name
staged.write_text(u.replace(inc,'#include "'+local.as_posix()+'"'),encoding='utf8',newline='\n')
patch=''.join(difflib.unified_diff(old.splitlines(True),new.splitlines(True),'a/Source/WebCore/html/HTMLFormElement.cpp','b/Source/WebCore/html/HTMLFormElement.cpp'))
(out/'form-borrow-reentrancy.patch').write_text(patch,encoding='utf8',newline='\n')
vc=Path('C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools/VC/Tools')
sdk=Path('C:/Program Files (x86)/Windows Kits/10')
os.environ['INCLUDE']=';'.join(map(str,[vc/'MSVC/14.44.35207/include']+[sdk/'Include/10.0.26100.0'/x for x in ['ucrt','um','shared','winrt']]))
os.environ['LIB']=';'.join(map(str,[vc/'MSVC/14.44.35207/lib/x64']+[sdk/'Lib/10.0.26100.0'/x/'x64' for x in ['ucrt','um']]))
llvm=vc/'Llvm/x64/bin'
lines=(eng/'build.ninja').read_text().splitlines()
i=next(i for i,l in enumerate(lines) if l.startswith('build Source\\WebCore\\') and unity.name+'.obj:' in l)
attrs=dict(l.strip().split(' = ',1) for l in lines[i+1:i+8] if ' = ' in l)
parse=ctypes.windll.shell32.CommandLineToArgvW;parse.argtypes=[ctypes.c_wchar_p,ctypes.POINTER(ctypes.c_int)];parse.restype=ctypes.POINTER(ctypes.c_wchar_p)
argc=ctypes.c_int();ptr=parse('clang '+' '.join(attrs[k] for k in ('DEFINES','INCLUDES','FLAGS')),ctypes.byref(argc));flags=[ptr[j] for j in range(1,argc.value)];ctypes.windll.kernel32.LocalFree(ctypes.cast(ptr,ctypes.c_void_p))
obj=out/(unity.name+'.obj');rsp=out/'compile.rsp'
rsp.write_text(subprocess.list2cmdline([*flags,'/Fo'+str(obj),'-c','--',str(staged)]),encoding='utf8')
print('Compile isolated HTML unified object',flush=True)
subprocess.run([llvm/'clang-cl.exe','@'+str(rsp)],cwd=eng,check=True)
base=root/'webkit-native-build/page-load-20261223/native/link.rsp'
args=base.read_text()
args,n=re.subn(r'(?:"[^"]+UnifiedSource-html-8\.cpp\.obj"|\S+UnifiedSource-html-8\.cpp\.obj)',lambda m:'"'+str(obj)+'"',args)
assert n==1
link=out/'link.rsp';link.write_text(args)
i=next(i for i,l in enumerate(lines) if l.startswith('build bin\\WebKit2.dll lib\\WebKit2.lib:'))
flags=[f for f in lines[i+3].split(' = ',1)[1].split() if f.upper()!='/DEBUG']
print('Link isolated form candidate',flush=True)
subprocess.run([llvm/'lld-link.exe','/nologo','@'+str(link),'/out:'+str(out/'WebKit2.dll'),'/implib:'+str(out/'WebKit2.lib'),'/dll','/version:0.0',*flags],cwd=eng,check=True)
print('SHA256',hashlib.sha256((out/'WebKit2.dll').read_bytes()).hexdigest(),flush=True)


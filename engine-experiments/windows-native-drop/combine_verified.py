import os
"""Combine independently verified form fix with the restricted native file-drop DLL.
Usage: python combine_verified.py <form-object-path> <original-object-basename>
Run only after both independent candidates and their regression reports pass.
"""
from pathlib import Path
import hashlib,os,re,shutil,subprocess,sys
if len(sys.argv)!=3:raise SystemExit(__doc__)
form=Path(sys.argv[1]).resolve(strict=True)
name=sys.argv[2]
assert form.is_file() and name.endswith('.cpp.obj') and Path(name).name==name
assert name not in {'WebView.cpp.obj','PageClientImpl.cpp.obj','DragDataWin.cpp.obj','GeneratedSerializersShared.cpp.obj'}
here=Path(__file__).resolve().parent
lab=here.parents[1]/'TestResults'
restricted=lab/'native-drop-input-lifetime'
assert hashlib.sha256((restricted/'WebKit2.dll').read_bytes()).hexdigest()=='9b0ef443a30d9819f9facc671e7d660b21c5d7f928b504b1daa19e990e6558d9'
assert (restricted/'native-drop-restricted.txt').read_text(encoding='utf-8-sig').startswith('PASS')
out=lab/'native-drop-form-combined'
out.mkdir(parents=True,exist_ok=True)
if shutil.disk_usage(out).free<5.6*1024**3:raise SystemExit('Disk safety reserve; not linking')
# Only replace the separate form fix's base object. Every previously verified
# drop, network, memory, fullscreen, rendering and media object remains exact.
args=(restricted/'link.rsp').read_text()
args,n=re.subn(r'(?:"[^"]+'+re.escape(name)+r'"|\S+'+re.escape(name)+r')(?=\s|$)',lambda m:'"'+str(form)+'"',args)
assert n==1,(name,n)
rsp=out/'link.rsp';rsp.write_text(args)
eng=Path(os.environ["SCARFARI_NATIVE_TEST_ROOT"]) / "webkit-native-build" / "engine-rel"
vc=Path('C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools/VC/Tools')
sdk=Path('C:/Program Files (x86)/Windows Kits/10')
os.environ['LIB']=';'.join(map(str,[vc/'MSVC/14.44.35207/lib/x64']+[sdk/'Lib/10.0.26100.0'/x/'x64' for x in ['ucrt','um']]))
llvm=vc/'Llvm/x64/bin'
lines=(eng/'build.ninja').read_text().splitlines()
i=next(i for i,l in enumerate(lines) if l.startswith('build bin\\WebKit2.dll lib\\WebKit2.lib:'))
flags=[f for f in lines[i+3].split(' = ',1)[1].split() if f.upper()!='/DEBUG']
subprocess.run([llvm/'lld-link.exe','/nologo','@'+str(rsp),'/out:'+str(out/'WebKit2.dll'),'/implib:'+str(out/'WebKit2.lib'),'/dll','/version:0.0',*flags],cwd=eng,check=True)
sha=hashlib.sha256((out/'WebKit2.dll').read_bytes()).hexdigest()
(out/'combined-provenance.txt').write_text(f'Restricted DLL: 9b0ef443a30d9819f9facc671e7d660b21c5d7f928b504b1daa19e990e6558d9\nForm object: {form}\nForm object SHA256: {hashlib.sha256(form.read_bytes()).hexdigest()}\nCombined candidate DLL: {sha}\nSeparate verification required before deployment.\n',encoding='utf8')
print('Combined SHA',sha,flush=True)


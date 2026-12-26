import os
from pathlib import Path
import os,subprocess,shutil,hashlib,sys
base=Path(os.environ["SCARFARI_NATIVE_TEST_ROOT"]) / "webkit-native-build" / "native-input-links-drop-20261224"
managed=Path(os.environ["SCARFARI_MANAGED_TEST_ROOT"]) / "native-drop-experiment" / "managed"
out=Path(os.environ.get('SCARFARI_NATIVE_DROP_CANDIDATE',str(managed.parent)))
app=out/'app'
gst=Path(os.environ["SCARFARI_NATIVE_TEST_ROOT"]) / "gst-win-1.26.10" / "runtime" / "PFiles64" / "gstreamer" / "1.0" / "msvc_x86_64"
for p in (base/'app').rglob('*'):
    if p.is_dir():continue
    rel=p.relative_to(base/'app')
    dest=app/rel;dest.parent.mkdir(parents=True,exist_ok=True)
    source=(out/'WebKit2.dll') if p.name=='WebKit2.dll' else managed/rel if p.name.startswith('Scarfari.') else p
    if dest.exists():
        if os.path.samefile(source,dest):continue
        dest.unlink()
    os.link(source,dest)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
expected=sha(out/'WebKit2.dll')
actual=sha(app/'WebKit2.dll')
assert actual==expected,(actual,expected)
print('Loaded DLL path:',app/'WebKit2.dll','SHA256:',actual,flush=True)
env=os.environ.copy()
env.update(PATH=str(app)+';'+str(gst/'bin')+';'+env['PATH'],
    GST_PLUGIN_SYSTEM_PATH=str(gst/'lib/gstreamer-1.0'),GST_PLUGIN_PATH='',
    GST_REGISTRY=str(base/'gst-registry.bin'),GST_REGISTRY_UPDATE='no',
    SCARFARI_ISOLATED_PREVIEW='1',SCARFARI_TEST_PROFILE='1',SCARFARI_QA_OFFSCREEN_VIDEO='1',
    SCARFARI_QA_ADDRESS_DROP='1',SCARFARI_QA_NATIVE_DROP='1')
env.pop('SCARFARI_PREVIEW_KEEP_SIGNIN',None)
# Match the verified native media runtime flags without touching its launcher
# or regular preview profile. Test profile remains disposable.
for key in (
'SCARFARI_EXPERIMENT_WIN_HTML_FULLSCREEN','SCARFARI_EXPERIMENT_WIN_FRAME_METADATA',
'SCARFARI_EXPERIMENT_WIN_NATIVE_IMAGE','SCARFARI_EXPERIMENT_WIN_DIRECT_RGB',
'SCARFARI_EXPERIMENT_MAPPED_RGB','SCARFARI_EXPERIMENT_WIN_FALLBACK_REPAINT',
'SCARFARI_WIN_MAP_VIDEO','SCARFARI_WIN_LOCAL_PAINT','SCARFARI_WIN_LOCAL_PRESENT',
'SCARFARI_WIN_DIRECT_BLIT','SCARFARI_WIN_FRAME_TASK','SCARFARI_WIN_RENDER_TASK',
'SCARFARI_WIN_D3D12_SINK','SCARFARI_WIN_AV_PACING','SCARFARI_WIN_LIGHT_VIDEO',
'SCARFARI_WIN_COALESCE_REPAINT'):
    env[key]='1'
startup=subprocess.STARTUPINFO()
startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW
startup.wShowWindow=0
mode=sys.argv[1] if len(sys.argv)>1 else 'native-drop'
report=out/(mode+'.txt')
check='--navigation-check'
if not mode.startswith('native-drop'):
    env.pop('SCARFARI_QA_ADDRESS_DROP',None)
    env.pop('SCARFARI_QA_NATIVE_DROP',None)
if mode=='navigation':
    env['SCARFARI_QA_NAV_CADENCE']='1'  # strictly loopback; avoid public URLs
if mode=='native-drop-restricted':
    env['SCARFARI_QA_NATIVE_DROP_RESTRICTED']='1'
if mode=='keyboard':
    check='--overview-style-check'
    env['SCARFARI_QA_KEYBOARD']='1'
if mode=='address':
    env['SCARFARI_QA_ADDRESS_DROP']='1'
if mode=='links':
    check='--smoke'
    env['SCARFARI_QA_LINKS']='1'
if mode in ('form-mutation','form-click','form-enter','form-no-button'):
    check='--smoke'
    env['SCARFARI_QA_PASSWORD_FORM']='1'
    for key in ('SCARFARI_QA_PASSWORD_MUTATION','SCARFARI_QA_PASSWORD_CLICK','SCARFARI_QA_PASSWORD_NO_BUTTON'):env.pop(key,None)
    if mode in ('form-mutation','form-click'):env['SCARFARI_QA_PASSWORD_MUTATION']='1'
    if mode=='form-click':env['SCARFARI_QA_PASSWORD_CLICK']='1'
    if mode=='form-no-button':env['SCARFARI_QA_PASSWORD_NO_BUTTON']='1'
if mode=='smoke':check='--smoke'
if mode=='video':
    check='--video-check'
    env['SCARFARI_CHECK_CANVAS']='1'
    env['SCARFARI_QA_MUTE_RATE']='1'
    fixtures=out/'video-fixtures'
    fixtures.mkdir(exist_ok=True)
    for p in (base.parent/'page-load-20261223'/'video-fixtures').glob('*.mp4'):
        dest=fixtures/p.name
        if not dest.exists():os.link(p,dest)
p=subprocess.run([str(app/'Scarfari.exe'),check,str(report)],cwd=app,env=env,startupinfo=startup,creationflags=subprocess.CREATE_NO_WINDOW,timeout=80)
print('return',p.returncode,'report',report.read_text(encoding='utf-8-sig') if report.exists() else 'missing')

raise SystemExit(p.returncode)


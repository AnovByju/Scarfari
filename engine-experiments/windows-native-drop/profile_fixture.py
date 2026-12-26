import os,sys,time,subprocess,uuid,hashlib
from http.server import ThreadingHTTPServer, BaseHTTPRequestHandler
from threading import Thread
from pathlib import Path
lab=Path(sys.argv[1]); 
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*a):pass
    def do_GET(self):
        mode=self.path.strip('/')
        if mode not in ('write','read','private'):
            self.send_response(404); self.end_headers();return
        cookie='yes' if 'scarfari_fixture=sample' in self.headers.get('Cookie','') else 'no'
        script="localStorage.setItem('fixture','sample');document.title='scarfari-profile-pass';" if mode=='write' else \
            f"if ({str(cookie=='yes').lower()} && localStorage.getItem('fixture')==='sample')document.title='scarfari-profile-pass';else document.title='profile-fail';" if mode=='read' else \
            f"if ({str(cookie=='no').lower()} && localStorage.getItem('fixture')===null)document.title='scarfari-profile-pass';else document.title='profile-fail';"
        d=f'<!doctype html><title>profile-wait</title><script>{script}</script><p>Loopback profile fixture</p>'.encode()
        self.send_response(200); self.send_header('Content-Type','text/html');self.send_header('Content-Length',str(len(d)))
        if mode=='write':self.send_header('Set-Cookie','scarfari_fixture=sample; Path=/; Max-Age=3600; SameSite=Lax')
        self.end_headers();self.wfile.write(d)
server=ThreadingHTTPServer(('127.0.0.1',0),Handler);Thread(target=server.serve_forever,daemon=True).start()
env=os.environ.copy();env.pop('SCARFARI_PREVIEW_KEEP_SIGNIN',None);env.update(SCARFARI_ISOLATED_PREVIEW='1',SCARFARI_TEST_PROFILE='1',SCARFARI_QA_PROFILE_PORT=str(server.server_address[1]),SCARFARI_QA_SESSION_ID=uuid.uuid4().hex)
reports=[]
for i,mode in enumerate(['write','read','private','read']):
    app=lab/'app'
    actual=hashlib.sha256((app/'WebKit2.dll').read_bytes()).hexdigest(); expected=hashlib.sha256((lab/'WebKit2.dll').read_bytes()).hexdigest()
    assert actual==expected,(actual,expected)
    print('Loaded candidate SHA',actual,flush=True)
    test=env.copy();test['SCARFARI_QA_PROFILE_MODE']=mode;test['PATH']=str(app)+';'+env['PATH'];out=lab/f'profile-{i}-{mode}.txt'
    startup=subprocess.STARTUPINFO();startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW;startup.wShowWindow=0
    p=subprocess.run([str(app/'Scarfari.exe'),'--preview-session-check',str(out)],cwd=app,env=test,timeout=30,startupinfo=startup,creationflags=subprocess.CREATE_NO_WINDOW)
    text=out.read_text(encoding='utf-8-sig');print(text,flush=True)
    if p.returncode or not text.startswith('PASS'):raise SystemExit(1)
    reports.append(text)
(lab/'preview-profile.txt').write_text('PASS: identical candidate DLL persists synthetic profile across processes, shares within a second window, private data stays separate, and regular cookie/storage survive second read.\n'+'\n'.join(reports),encoding='utf-8')
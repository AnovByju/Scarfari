from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from threading import Thread, Lock
from pathlib import Path
import os,time,subprocess,json,sys,base64
lab=Path(sys.argv[1]).resolve(); os.environ["SCARFARI_QA_PAGE_LOAD"]="1"; os.environ["SCARFARI_QA_PAGE_ADGUARD"]="1"; os.environ["SCARFARI_QA_OFFSCREEN_VIDEO"]="1"
lock=Lock()
counts={"active":0,"peak":0,"total":0}
gif=base64.b64decode("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7")
class Server(ThreadingHTTPServer):
    daemon_threads=True
    request_queue_size=100
class Handler(BaseHTTPRequestHandler):
    protocol_version="HTTP/1.1"
    def log_message(self,*args): pass
    def do_GET(self):
        if self.path.startswith("/page"):
            links="".join(f'<img src="http://127.0.0.1:{s.server_address[1]}/asset{i}?{self.path[5:]}">' for s in servers for i in range(8))
            data=f'<!doctype html><title>Congestion test</title><body>Controlled test, 48 delayed resources.{links}</body>'.encode()
            mime="text/html"
        elif self.path.startswith("/asset"):
            with lock:
                counts["active"]+=1
                counts["peak"]=max(counts["active"],counts["peak"])
                counts["total"]+=1
            time.sleep(0.65)
            with lock: counts["active"]-=1
            data=gif;mime="image/gif"
        else:
            data=b"";mime="image/x-icon"
        self.send_response(200)
        self.send_header("Content-Type",mime)
        self.send_header("Content-Length",str(len(data)))
        self.send_header("Cache-Control","no-store")
        self.send_header("Connection","close")
        self.end_headers()
        try:self.wfile.write(data)
        except OSError:pass
servers=[Server(("127.0.0.1",0),Handler) for _ in range(6)]
for s in servers:Thread(target=s.serve_forever,daemon=True).start()
for name,tuned in [("local-baseline-2",False),("local-tuned-2",True),("local-baseline-repeat-2",False),("local-tuned-repeat-2",True)]:
    env=os.environ.copy()
    for key in ("WEBKIT_CURL_MAX_TOTAL_CONNECTIONS","WEBKIT_CURL_MAX_HOST_CONNECTIONS","WEBKIT_CURL_MAXCONNECTS"):
        env.pop(key,None)
    env["SCARFARI_NETWORK_LIMITS_DISABLE"]="0" if tuned else "1"; appDir=lab/("app-candidate" if tuned else "app"); env["PATH"]=str(appDir)+";"+env["PATH"]
    env["SCARFARI_QA_PAGE_URLS"]=f"http://127.0.0.1:{servers[0].server_address[1]}/page?{name}"
    out=lab/(name+".txt")
    with lock: counts.update(active=0,peak=0,total=0)
    startup=subprocess.STARTUPINFO();startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW;startup.wShowWindow=0
    try:
        p=subprocess.run([str(appDir/"Scarfari.exe"),"--blank-check",str(out)],cwd=appDir,env=env,timeout=35,startupinfo=startup,creationflags=subprocess.CREATE_NO_WINDOW)
        print(name,p.returncode,counts,out.read_text(encoding="utf-8-sig") if out.exists() else "no result",flush=True)
    except subprocess.TimeoutExpired:print(name,"timeout",counts,flush=True)

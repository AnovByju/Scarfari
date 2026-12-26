"""Bounded, loopback-only Scarfari resource-volume/browser page-load gate.
Run with a candidate directory containing app/Scarfari.exe. No external URL input.
All inputs are synthetic, and results contain no browsing/profile data.
"""
import base64, json, math, os, re, statistics, subprocess, sys, threading, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlsplit

if len(sys.argv) != 3:
    raise SystemExit("Usage: LocalQualityLoad.py CANDIDATE REPORT_DIRECTORY")
candidate, output = map(lambda s: Path(s).resolve(), sys.argv[1:])
output.mkdir(parents=True, exist_ok=True)
app = candidate / "app"
if not (app / "Scarfari.exe").is_file():
    raise SystemExit("Candidate not found.")
# Set gates before any test starts. Each stage sequentially navigates six pages.
# Stress/spike are bounded browser resource bursts, not distributed network traffic.
STAGES = {
    "normal":  (12, 500, .015, 1500, .00),
    "peak":    (48, 2000, .035, 3500, .00),
    "stress":  (128, 5000, .075, 6500, .05),
    "spike":   (192, 5000, .060, 8000, .05),
    "overload":(192, 5000, .250, 10000, 1.00),
    "volume":  (16, 20000, .015, 5000, .00),
    "recovery":(12, 500, .015, 1500, .00),
}
SAMPLES=6
GIF=base64.b64decode("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7")
lock=threading.Lock(); slots=threading.BoundedSemaphore(32); overload_slots=threading.BoundedSemaphore(8)
counters={k:{"active":0,"peak":0,"requested":0,"served":0,"rejected":0,"write_error":0,"resource_ms":[],"first":None,"last":None} for k in STAGES}
class Server(ThreadingHTTPServer):
    daemon_threads=True
    request_queue_size=96
class Handler(BaseHTTPRequestHandler):
    protocol_version="HTTP/1.1"
    def log_message(self,*args): pass
    def do_GET(self):
        parts=urlsplit(self.path).path.strip("/").split("/")
        if len(parts)<3 or parts[0] not in STAGES:
            return self.reply(404,b"","text/plain")
        stage,run,kind=parts[:3]; assets, rows, delay, _, _=STAGES[stage]; c=counters[stage]
        if kind=="page" and len(parts)==3:
            markup="".join(f'<article>Record {i:05} &middot; synthetic result for local rendering</article>' for i in range(rows))
            images="".join(f'<img width="16" height="16" src="http://127.0.0.1:{servers[i%len(servers)].server_address[1]}/{stage}/{run}/resource/{i}">' for i in range(assets))
            data=('<!doctype html><meta charset=utf-8><title>Local '+stage+'</title><style>body{font:16px sans-serif}article{height:36px;border-bottom:1px solid #aaa}img{display:inline-block}</style><main>'+images+markup+'</main>').encode()
            return self.reply(200,data,"text/html")
        if kind!="resource" or len(parts)!=4:
            return self.reply(404,b"","text/plain")
        start=time.perf_counter()
        with lock:
            c["requested"]+=1
            if c["first"] is None:c["first"]=start
        pool=overload_slots if stage=="overload" else slots
        if not pool.acquire(timeout=.2 if stage=="overload" else .8):
            with lock:c["rejected"]+=1
            return self.reply(503,b"","text/plain")
        try:
            with lock:c["active"]+=1;c["peak"]=max(c["active"],c["peak"])
            time.sleep(delay)
            ok=self.reply(200,GIF,"image/gif")
            with lock:
                c["served"]+=int(ok);c["write_error"]+=int(not ok);c["resource_ms"].append((time.perf_counter()-start)*1000);c["last"]=time.perf_counter()
        finally:
            with lock:c["active"]-=1
            pool.release()
    def reply(self,status,data,mime):
        try:
            self.send_response(status);self.send_header("Content-Type",mime)
            self.send_header("Content-Length",str(len(data)));self.send_header("Cache-Control","no-store")
            self.send_header("Connection","close");self.end_headers();self.wfile.write(data);return True
        except OSError:return False

def percentile(values,q):
    return round(sorted(values)[min(len(values)-1,max(0,math.ceil(q*len(values))-1))],1) if values else None
servers=[Server(("127.0.0.1",0), Handler) for _ in range(6)]
for server in servers:threading.Thread(target=server.serve_forever,daemon=True).start()
# Explicit candidate, throwaway profile, no real user tabs, no internet navigation.
env=os.environ.copy()
env.update(SCARFARI_QA_PAGE_LOAD="1",SCARFARI_QA_PAGE_ADGUARD="1",SCARFARI_QA_OFFSCREEN_VIDEO="1",
           SCARFARI_ISOLATED_PREVIEW="1",SCARFARI_TEST_PROFILE="1",SCARFARI_PREVIEW_KEEP_SIGNIN="",
           SCARFARI_QA_PAGE_TIMEOUT_MS="15000")
env["PATH"]=str(app)+os.pathsep+env["PATH"]
env["SCARFARI_QA_PAGE_URLS"]=";".join(f"http://127.0.0.1:{servers[0].server_address[1]}/{stage}/{i}/page" for stage in STAGES for i in range(SAMPLES))
gate_spec={k:{"assets":v[0],"rows":v[1],"delay_ms":v[2]*1000,"load_p95_ms_max":v[3],"error_rate_max":v[4],"samples":SAMPLES,"expected_overload_rejections":k=="overload"} for k,v in STAGES.items()}
(output/"load-gates.json").write_text(json.dumps(gate_spec,indent=2),encoding="utf-8")
report=output/"local-page-load.txt"
start=time.perf_counter()
startup=subprocess.STARTUPINFO();startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW;startup.wShowWindow=0
try:
    process=subprocess.run([str(app/"Scarfari.exe"),"--blank-check",str(report)],cwd=app,env=env,timeout=600,startupinfo=startup,creationflags=subprocess.CREATE_NO_WINDOW)
    code=process.returncode
except subprocess.TimeoutExpired:
    code=124
finally:
    elapsed=time.perf_counter()-start
    for server in servers:server.shutdown();server.server_close()
lines=report.read_text(encoding="utf-8-sig").splitlines() if report.is_file() else []
summaries={}
for stage,spec in gate_spec.items():
    records=[]
    for line in lines:
        if not re.search(r"/"+stage+r"/\d+/page",line):continue
        try:obs=json.loads(line[line.index("{"):])
        except (ValueError,json.JSONDecodeError):obs={}
        records.append((line.startswith("PASS"),obs))
    loads=[x[1]["load"] for x in records if x[0] and x[1].get("load",0)>0]
    total=[x[1].get("img",0) for x in records]
    errors=sum(x[1].get("imgFailed",0) for x in records)
    failed=SAMPLES-sum(1 for p,_ in records if p)
    c=counters[stage];expected=spec["assets"]*SAMPLES
    resource_errors=max(expected-c["served"],errors)
    error_rate=resource_errors/expected if expected else 0
    p95=percentile(loads,.95)
    gate=failed==0 and len(loads)==SAMPLES and p95 is not None and p95<=spec["load_p95_ms_max"] and error_rate<=spec["error_rate_max"]
    if stage=="overload": gate=gate and c["rejected"]>0 and c["served"]>0 and c["write_error"]==0
    summaries[stage]={"gate":"PASS" if gate else "FAIL","completed":SAMPLES-failed,"pages":SAMPLES,"load_ms_p50":percentile(loads,.5),"load_ms_p95":p95,"load_ms_p99":percentile(loads,.99),"load_ms_max":max(loads,default=None),"ttfb_ms_p95":percentile([o.get("ttfb",0) for p,o in records if p],.95),"resource_p95_ms":percentile(c["resource_ms"],.95),"resource_expected":expected,"resource_requested":c["requested"],"resource_served":c["served"],"resource_error_rate":round(error_rate,5),"server_peak_concurrent":c["peak"],"server_rejected":c["rejected"],"server_write_error":c["write_error"],"resource_throughput_per_s":round(c["served"]/max(.001,c["last"]-c["first"]),2) if c["first"] is not None and c["last"] is not None else None,"dom_rows_per_page":spec["rows"],"intentional_overload":stage=="overload"}
result={"elapsed_sec":round(elapsed,2),"process_exit":code,"samples_per_stage":SAMPLES,"note":"p95/p99 nearest-rank; with six samples both are max. Throughput includes page navigation intervals. Desktop-only, bounded loopback resource fanout; not production-server load testing.","stages":summaries}
(output/"local-load-summary.json").write_text(json.dumps(result,indent=2),encoding="utf-8")
print(json.dumps(result,indent=2),flush=True)
raise SystemExit(0 if code==0 and all(v["gate"]=="PASS" for v in summaries.values()) else 1)

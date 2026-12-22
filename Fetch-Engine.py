"""Stage the Win64 runtime from one pinned upstream Buildbot archive."""
import concurrent.futures
import hashlib
import io
import json
import pathlib
import shutil
import struct
import sys
import urllib.request
import zipfile

URL = "https://s3-us-west-2.amazonaws.com/archives.webkit.org/win-x86_64-release/330941@main.zip"
SIZE = 499833347
ROOT = pathlib.Path(__file__).resolve().parent
OUT = ROOT / "runtime" / "engine"
REQUIRED = {"WebKit2.dll", "WebKitWebProcess.exe", "WebKitNetworkProcess.exe", "WebKitGPUProcess.exe"}

def get(lo, hi):
    for attempt in range(3):
        try:
            request = urllib.request.Request(URL, headers={"Range":f"bytes={lo}-{hi}"})
            with urllib.request.urlopen(request, timeout=40) as response:
                if response.status != 206 or response.headers.get("Content-Range") != f"bytes {lo}-{hi}/{SIZE}":
                    raise RuntimeError("Unexpected response for the pinned archive")
                data = response.read(hi-lo+2)
                if len(data) != hi-lo+1:
                    raise RuntimeError("Truncated archive range")
                return data
        except (OSError, RuntimeError):
            if attempt == 2:
                raise

class Remote(io.RawIOBase):
    def __init__(self, pool=None):
        self.pos = 0
        self.pool = pool
    def seekable(self): return True
    def tell(self): return self.pos
    def seek(self, offset, whence=0):
        self.pos = [0, self.pos, SIZE][whence]+offset
        if self.pos < 0: raise OSError("Negative seek")
        return self.pos
    def read(self, num=-1):
        end = SIZE if num < 0 else min(self.pos+num, SIZE)
        if self.pos >= end: return b""
        if self.pool is not None and end-self.pos > 1024*1024:
            ranges = [(s,min(s+1024*1024,end)-1) for s in range(self.pos,end,1024*1024)]
            data = b"".join(self.pool.map(lambda pair: get(*pair), ranges))
        else:
            data = get(self.pos,end-1)
        self.pos = end
        return data

def selected(z):
    result = []
    for entry in z.infolist():
        path = pathlib.PurePosixPath(entry.filename)
        if len(path.parts) != 2 or path.parts[0] != "bin": continue
        if path.name in REQUIRED or (path.suffix.lower() in (".dll",".pem",".crt") and not path.name.startswith(("MiniBrowser","Test"))):
            result.append(entry)
    if not REQUIRED <= {pathlib.PurePosixPath(x.filename).name for x in result}: raise RuntimeError("Archive runtime inventory changed")
    return result

def write(z, entry):
    name = pathlib.PurePosixPath(entry.filename).name
    target = OUT / name
    part = OUT / (name + ".part")
    with z.open(entry) as src, part.open("wb") as dst: shutil.copyfileobj(src,dst)
    with part.open("rb") as file: digest = hashlib.file_digest(file, "sha256").hexdigest()
    part.replace(target)
    return (name,digest)

def main():
    OUT.mkdir(parents=True,exist_ok=True)
    if len(sys.argv) == 2:
        with zipfile.ZipFile(sys.argv[1]) as archive:
            manifest = dict(write(archive, e) for e in selected(archive))
    else:
        # Pull only runtime members. zipfile checks CRC while decompressing.
        with zipfile.ZipFile(Remote()) as index:
            entries=selected(index)
        with concurrent.futures.ThreadPoolExecutor(max_workers=12) as chunks:
            # Fetch archives slices using the local header and the central-directory sizes.
            def member(entry):
                offset=entry.header_offset
                header=get(offset,offset+29)
                if header[:4]!=b"PK\x03\x04": raise RuntimeError("Invalid local header")
                name_size,extra_size=struct.unpack_from("<HH",header,26)
                start=offset+30+name_size+extra_size
                reader=Remote(chunks)
                reader.seek(start)
                payload=reader.read(entry.compress_size)
                if entry.compress_type==zipfile.ZIP_DEFLATED:
                    import zlib
                    data=zlib.decompress(payload,-15)
                elif entry.compress_type==zipfile.ZIP_STORED: data=payload
                else: raise RuntimeError("Unsupported ZIP compression")
                import binascii
                if len(data)!=entry.file_size or binascii.crc32(data)!=entry.CRC: raise RuntimeError("Archive member integrity check failed")
                name=pathlib.PurePosixPath(entry.filename).name
                part=OUT/(name+".part")
                part.write_bytes(data)
                part.replace(OUT/name)
                return name,hashlib.sha256(data).hexdigest()
            with concurrent.futures.ThreadPoolExecutor(max_workers=8) as files:
                manifest=dict(files.map(member,sorted(entries,key=lambda x:-x.compress_size)))
    (OUT.parent/"engine-sha256.json").write_text(json.dumps(dict(sorted(manifest.items())),indent=2)+"\n")
    print(f"Staged {len(manifest)} Windows runtime files.", flush=True)

if __name__=="__main__": main()

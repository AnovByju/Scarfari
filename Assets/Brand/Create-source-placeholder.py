import struct, zlib, pathlib, math
p=pathlib.Path(__file__).resolve().parent
w=h=128
def color(x,y):
 x=(x+.5-w/2)/(w/2); y=(y+.5-h/2)/(h/2)
 if x*x+y*y>0.91: return (0,0,0,0)
 bg=(24,27,34,255)
 if .72<x*x+y*y<.81:return (220,226,241,255)
 u=(x+y)/2; v=(x-y)/2
 if abs(u)<.68 and abs(v)<.16*(1-abs(u)/.68):return (239,85,85,255) if u<0 else (229,233,242,255)
 return bg
raw=b"".join(b"\x00"+bytes(v for x in range(w) for v in color(x,y)) for y in range(h))
def chunk(t,d):return struct.pack(">I",len(d))+t+d+struct.pack(">I",zlib.crc32(t+d)&0xffffffff)
png=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",w,h,8,6,0,0,0))+chunk(b"IDAT",zlib.compress(raw,9))+chunk(b"IEND",b"")
(p/"Scarfari.ico").write_bytes(struct.pack("<HHHBBBBHHII",0,1,1,w,h,0,0,1,32,len(png),22)+png)
(p/"Scarfari-source-placeholder.png").write_bytes(png)

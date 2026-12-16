# Gera o .ico multi-tamanho do app a partir do SVG do logo.
# Uso: pip install cairosvg pillow && python tools/make-icon.py src/LauncherApp.App/Assets/logo.svg src/LauncherApp.App/Assets/LauncherAPP.ico
# Tamanhos até 128 vão como BMP 32 bits (melhor compatibilidade com bandeja/atalhos); o de 256 vai como PNG.
import struct, io, sys, cairosvg
from PIL import Image
svg, out = sys.argv[1], sys.argv[2]
sizes=[16,20,24,32,40,48,64,96,128,256]
entries=[]
for s in sizes:
    im=Image.open(io.BytesIO(cairosvg.svg2png(url=svg,output_width=s,output_height=s))).convert("RGBA")
    if s>=256:
        b=io.BytesIO(); im.save(b,"PNG"); data=b.getvalue()
    else:
        px=im.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw","BGRA")
        rowmask=((s+31)//32)*4
        mask=bytes(rowmask*s)  # alpha used; AND mask all 0
        hdr=struct.pack("<IiiHHIIiiII",40,s,s*2,1,32,0,len(px)+len(mask),0,0,0,0)
        data=hdr+px+mask
    entries.append((s,data))
off=6+16*len(entries)
d=struct.pack("<HHH",0,1,len(entries)); body=b""
for s,data in entries:
    d+=struct.pack("<BBBBHHII",s%256,s%256,0,0,1,32,len(data),off+len(body)); body+=data
open(out,"wb").write(d+body)

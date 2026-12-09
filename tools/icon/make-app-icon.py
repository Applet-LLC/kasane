# かさねのアイコン（kasane/Resources/app.ico と about.png）を作る（2026-12-09）。
# 背景（app-icon-background.png。波の絵。以前のアイコンから、文字を消して作った）に、縁取りをつけた「か」を重ねる。
# 使い方: python tools/icon/make-app-icon.py（Pillow が要る。out/ に candidate.ico と new256.png ができる）。
# できた candidate.ico を kasane/Resources/app.ico に、new256.png を kasane/Resources/about.png と docs/manual/assets/about.png に置く。
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import os
here=os.path.dirname(os.path.abspath(__file__))
out=here+'/out/'
os.makedirs(out,exist_ok=True)
bg=Image.open(here+'/app-icon-background.png').convert('RGBA')
FONT='C:/Windows/Fonts/YuGothB.ttc'
NAVY=(24,36,96,255)
def make(size, ss=4):
    S=size*ss
    base=bg.resize((S,S),Image.LANCZOS)
    layer=Image.new('RGBA',(S,S),(0,0,0,0))
    d=ImageDraw.Draw(layer)
    fsize=int(S*(0.80 if size>=48 else 0.86))
    font=ImageFont.truetype(FONT,fsize,index=0)
    stroke=max(int(S*(0.045 if size>=48 else 0.06)),ss)   # 縁取り: 一辺の約 5.5%（小さいサイズでも 1px 以上）
    bbox=d.textbbox((0,0),'か',font=font,stroke_width=stroke)
    w=bbox[2]-bbox[0]; h=bbox[3]-bbox[1]
    x=(S-w)//2-bbox[0]; y=(S-h)//2-bbox[1]+int(S*0.01)
    d.text((x,y),'か',font=font,fill=(255,255,255,255),stroke_width=stroke,stroke_fill=NAVY)
    # 影（うっすら）で、明るい背景でも文字が浮く
    shadow=Image.new('RGBA',(S,S),(0,0,0,0))
    sd=ImageDraw.Draw(shadow); sd.text((x,y+int(S*0.012)),'か',font=font,fill=(0,0,0,90),stroke_width=stroke,stroke_fill=(0,0,0,90))
    shadow=shadow.filter(ImageFilter.GaussianBlur(max(1,S//90)))
    comp=Image.alpha_composite(base,shadow)
    comp=Image.alpha_composite(comp,layer)
    # 元のアイコンの角丸の形を保つ（背景のアルファを使う）
    a=base.getchannel('A')
    r,g,b,_=comp.split()
    comp=Image.merge('RGBA',(r,g,b,a))
    return comp.resize((size,size),Image.LANCZOS)
sizes=[16,20,24,32,40,48,64,128,256]
imgs={s:make(s) for s in sizes}
imgs[256].save(out+'new256.png')
sheet=Image.new('RGBA',(256+20+16*8+20+32*4+20,256),(255,255,255,255))
sheet.paste(imgs[256],(0,0),imgs[256])
for s,z,xo in [(16,8,276),(32,4,276+128+20)]:
    t=imgs[s].resize((s*z,s*z),Image.NEAREST); sheet.paste(t,(xo,0),t)
sheet.save(out+'new-sheet.png')
imgs[256].save(out+'candidate.ico',format='ICO',sizes=[(s,s) for s in sizes],append_images=[imgs[s] for s in sizes if s!=256])

# Nexus-page brand art for Sage: square logo, 16:9 main image, and a wide header.
import math, random, sys
import os
HERE=os.path.dirname(os.path.abspath(__file__))
exec(open(os.path.join(HERE,"owl_themes.py")).read().split("import os\nout=sys.argv")[0])   # owl(theme,S)
from PIL import Image, ImageDraw, ImageFont, ImageFilter
# fonts (SIL OFL): Rye and EB Garamond from github.com/google/fonts, saved as art/fonts/Rye.ttf and art/fonts/EBGaramond.ttf
RYE=os.path.join(HERE,"fonts","Rye.ttf"); GAR=os.path.join(HERE,"fonts","EBGaramond.ttf")
# the SAGE wordmark: Montserrat (SIL OFL, github.com/google/fonts), light weight, widely spaced
MONT=os.path.join(HERE,"fonts","Montserrat.ttf")
OUT=os.path.join(HERE,"brand"); os.makedirs(OUT, exist_ok=True)
BG=(24,22,20); PAPERC=(233,223,200); INKC=(58,40,24); RED=(178,52,44)

def gar(size, wght=500):
    f=ImageFont.truetype(GAR,size)
    try: f.set_variation_by_axes([wght])
    except Exception: pass
    return f

def paper(w,h,seed=3):
    im=Image.new("RGB",(w,h),PAPERC); px=im.load(); rnd=random.Random(seed)
    for _ in range(w*h//40):
        x,y=rnd.randrange(w),rnd.randrange(h); c=rnd.randint(-14,8); r,g,b=px[x,y]; px[x,y]=(max(0,r+c),max(0,g+c),max(0,b+c))
    v=Image.new("L",(w,h),0); dv=ImageDraw.Draw(v); dv.ellipse([-w*0.2,-h*0.3,w*1.2,h*1.3],fill=255); v=v.filter(ImageFilter.GaussianBlur(min(w,h)//5))
    dark=Image.new("RGB",(w,h),(196,178,140)); return Image.composite(im,dark,v)

def mont(size, wght=300):
    f=ImageFont.truetype(MONT,size)
    try: f.set_variation_by_axes([wght])
    except Exception: pass
    return f

def tracked_width(d,text,font,track):
    return sum(d.textlength(ch,font=font) for ch in text)+track*(len(text)-1)

def tracked(d,x,y,text,font,fill,track):
    """Draws text letter by letter with extra spacing (the minimalist wordmark)."""
    for ch in text:
        d.text((x,y),ch,font=font,fill=fill); x+=d.textlength(ch,font=font)+track
    return x

def center(d,cx,y,text,font,fill):
    w=d.textlength(text,font=font); d.text((cx-w/2,y),text,font=font,fill=fill)

def rule(d,x0,x1,y,col=INKC,w=3):
    d.line([(x0,y),(x1,y)],fill=col,width=w); cx=(x0+x1)/2
    d.polygon([(cx-10,y),(cx,y-8),(cx+10,y),(cx,y+8)],fill=col)

# 1) square logo
logo=owl("base_none" if False else "x",1024)   # base owl with branch (theme with no accessory)
logo.save(f"{OUT}/sage_logo_1024.png"); logo.resize((512,512),Image.LANCZOS).save(f"{OUT}/sage_logo_512.png")

# 2) main image 1920x1080 — journal page
W,H=1920,1080; im=paper(W,H); d=ImageDraw.Draw(im)
d.rectangle([28,28,W-29,H-29],outline=INKC,width=4); d.rectangle([42,42,W-43,H-43],outline=INKC,width=1)
o=owl("plain",620); im.paste(o,(110,230),o)
cx=1260
wf=mont(170,300); tw=tracked_width(d,"SAGE",wf,48); tracked(d,cx-tw/2,150,"SAGE",wf,INKC,48)
rule(d,860,1660,360)
center(d,cx,390,"Doctor · Advisor · Troubleshooter",gar(64,600),INKC)
center(d,cx,470,"a wise companion for Lenny's Mod Loader",gar(50,400),(110,80,50))
feats=["Finds the mod clashes behind graphical bugs and crashes","Warns before the gameconfig.xml \"FFFFFFFF\" crash","Load-order advice, sorting and shared community rules","Script plugin checks: clashes, hotkeys, missing files","Finds the culprit mod in a few rounds, with verified backups"]
f=gar(40,500); y=580
for t in feats:
    d.ellipse([880,y+15,894,y+29],fill=RED); d.text((914,y),t,font=f,fill=INKC); y+=62
center(d,cx,H-120,"Red Dead Redemption 2  ·  addon for LML  ·  doesn't modify LML",gar(34,500),(110,80,50))
im.save(f"{OUT}/sage_nexus_main_1920x1080.png")

# 3) header 1920x550 — the coloured Sage owl and name on the left, the cast of themed owls on the right.
#    Nexus crops headers to ~3.49:1 on narrow screens, so everything sits inside a 60 px safe margin.
W2,H2=1920,550; hd=paper(W2,H2,9); d=ImageDraw.Draw(hd)
d.rectangle([14,14,W2-15,H2-15],outline=INKC,width=3); d.rectangle([24,24,W2-25,H2-25],outline=INKC,width=1)
big=owl("plain",400); hd.paste(big,(70,75),big)
tx=520
wf=mont(140,300); xe=tracked(d,tx,62,"SAGE",wf,INKC,40)
pill=mont(30,500); vw=d.textlength("v0.2",font=pill); px0=int(xe+18)
d.rounded_rectangle([px0,118,px0+vw+34,160],radius=21,fill=RED); d.text((px0+17,121),"v0.2",font=pill,fill=PAPERC)
d.text((tx+6,232),"Doctor · Advisor · Troubleshooter",font=gar(48,600),fill=INKC)
d.text((tx+6,292),"a wise companion for Lenny's Mod Loader",font=gar(38,400),fill=(110,80,50))
d.line([(tx+6,352),(tx+640,352)],fill=INKC,width=2)
d.text((tx+6,368),"Red Dead Redemption 2  ·  free & open source",font=gar(30,500),fill=(110,80,50))
cast=[("doctor","Doctor"),("conflicts","Conflicts"),("graphics","Graphics"),("advisor","Advisor"),("plugins","Plugins"),("troubleshoot","Troubleshoot"),("backups","Backups"),("details","Details")]
sz=150; cols=4; x0=1218; gx=162; gy=210; y0=46
for i,(t,label) in enumerate(cast):
    cx=x0+(i%cols)*gx; cy=y0+(i//cols)*gy
    o=owl(t,sz); hd.paste(o,(cx,cy),o); center(d,cx+sz/2,cy+sz+4,label,gar(28,600),INKC)
hd.save(f"{OUT}/sage_nexus_header_1920x550.png")

# preview sheet
pv=Image.new("RGB",(1920,1080+550+40),BG); pv.paste(im,(0,0)); pv.paste(hd,(0,1120)); pv.resize((960,835)).save(f"{OUT}/preview.png")

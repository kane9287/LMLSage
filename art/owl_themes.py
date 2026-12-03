# Themed variants of the Sage owl (same base drawing as the app icon) for each part of the app.
import math, random, sys
from PIL import Image, ImageDraw, ImageFont
INK=(58,40,24,255); PAPER=(233,223,200,255); EDGE=(168,148,112,255)
# the owl's own colours (a tawny horned owl): body, chest, facial disc, eyes, beak, branch
BODY=(98,54,24,255); CHEST=(228,194,138,255); FACE=(238,216,174,255); IRIS=(250,184,30,255); BEAK=(232,150,40,255); WOOD=(140,102,60,255)
ACC={'doctor':(178,52,44,255),'details':(52,96,150,255),'conflicts':(150,110,30,255),'graphics':(40,130,120,255),
     'advisor':(70,60,140,255),'activity':(90,90,90,255),'troubleshoot':(120,80,40,255),'backups':(60,120,60,255),'plugins':(150,70,150,255),'settings':(90,90,110,255)}

def jl(d, pts, w, seed, passes=2, amp=1.4, col=INK):
    rnd=random.Random(seed)
    for p in range(passes):
        q=[(x+rnd.uniform(-amp,amp), y+rnd.uniform(-amp,amp)) for x,y in pts]
        d.line(q, fill=col, width=w if p==0 else max(1,w-2), joint="curve")

def arc(cx,cy,rx,ry,a0,a1,n=40):
    return [(cx+rx*math.cos(math.radians(a0+(a1-a0)*i/n)), cy+ry*math.sin(math.radians(a0+(a1-a0)*i/n))) for i in range(n+1)]

def base(d,k,P,W, branch=True, tufts=True):
    lower=arc(128,138,58,80,-15,195,48)
    top=[(78,74),(64,38),(102,62),(128,56),(154,62),(192,38),(178,74)] if tufts else [(78,74),(84,58),(102,52),(128,50),(154,52),(172,58),(178,74)]
    if branch: d.line(P([(52,226),(204,222)]),fill=WOOD,width=max(2,int(11*k)))        # the branch, under the feet
    d.polygon(P(top+lower),fill=BODY)                                                       # colour first, ink on top
    d.ellipse([84*k,150*k,172*k,222*k],fill=CHEST)
    d.ellipse([70*k,78*k,186*k,134*k],fill=FACE)
    jl(d,P(top+lower+[(78,74)]),W,1,amp=1.4*k)
    jl(d,P(arc(128,108,52,40,200,340,24)),max(1,int(4*k)),2,amp=1.2*k)
    for cx in (100,156):
        d.ellipse([(cx-22)*k,(104-22)*k,(cx+22)*k,(104+22)*k],fill=IRIS,outline=INK,width=W)
        d.ellipse([(cx-9)*k,(106-9)*k,(cx+9)*k,(106+9)*k],fill=INK)
        d.ellipse([(cx-6)*k,(99-3)*k,(cx)*k,(99+3)*k],fill=(255,250,236,255))              # catch-light
    d.polygon(P([(119,126),(128,146),(137,126)]),fill=BEAK)
    jl(d,P([(119,126),(128,146),(137,126)]),W,3,amp=0.8*k)
    rnd=random.Random(7)
    for row,y in enumerate((168,188,208)):
        for j in range(-2,3):
            x=128+j*20+(10 if row%2 else 0)
            if abs(x-128)>44-row*4: continue
            jl(d,P([(x-7,y),(x,y+8),(x+7,y)]),max(1,int(3*k)),10+row*5+j,passes=1,amp=0.6*k)
    if branch: jl(d,P([(52,226),(204,222)]),max(1,int(6*k)),4,amp=1.2*k)

def owl(theme,S=512,tile=True):
    k=S/256.0; im=Image.new("RGBA",(S,S),(0,0,0,0)); d=ImageDraw.Draw(im)
    if tile: d.rounded_rectangle([int(6*k),int(6*k),S-int(6*k),S-int(6*k)],radius=int(44*k),fill=PAPER,outline=EDGE,width=max(1,int(5*k)))
    W=max(1,int(7*k)); P=lambda pts:[(x*k,y*k) for x,y in pts]; A=ACC.get(theme,INK)
    def circ(cx,cy,r,fill=None,outline=INK,w=W): d.ellipse([(cx-r)*k,(cy-r)*k,(cx+r)*k,(cy+r)*k],fill=fill,outline=outline,width=w)
    tufts = theme not in ('advisor','troubleshoot')
    base(d,k,P,W,branch=theme not in ('conflicts','backups'),tufts=tufts)
    if theme=='doctor':
        # head mirror on a band + stethoscope round the neck
        jl(d,P(arc(128,72,46,12,195,345,24)),max(1,int(6*k)),20,amp=0.4*k,col=A)
        circ(128,56,17,fill=(214,222,228,255)); circ(128,56,7,fill=A,outline=None)
        w5=max(1,int(5*k))
        jl(d,P(arc(128,152,38,24,0,180,30)),w5,21,amp=0.4*k,col=A)
        jl(d,P([(166,152),(162,134)]),w5,23,amp=0.3*k,col=A); jl(d,P([(90,152),(94,134)]),w5,24,amp=0.3*k,col=A)
        circ(162,131,4,fill=A,outline=None); circ(94,131,4,fill=A,outline=None)
        jl(d,P([(128,176),(122,196),(132,206)]),w5,22,amp=0.4*k,col=A)
        circ(134,212,9,fill=(200,206,212,255),outline=A,w=max(1,int(4*k)))
    elif theme=='details':
        # speech balloon to the owl's right, full of "hoo hoo"
        Wb=max(1,int(5*k)); A=ACC['details']; BAL=(250,246,236,255)
        d.rounded_rectangle([190*k,82*k,248*k,158*k],radius=int(14*k),fill=BAL,outline=INK,width=Wb)
        # tail from the balloon straight to the beak, passing under the eye
        d.polygon([(195*k,126*k),(195*k,142*k),(139*k,137*k)],fill=BAL); d.rectangle([186*k,128*k,197*k,140*k],fill=BAL)
        jl(d,P([(192,126),(139,137),(192,142)]),Wb,90,passes=1,amp=0.3*k)
        try:
            import os
            fp=os.path.join(os.path.dirname(os.path.abspath(__file__)),"fonts","EBGaramond.ttf")
            for (x,y,size,txt,col,wt) in ((197,86,15,"hoo",INK,700),(214,102,13,"hoo",A,600),(197,118,12,"hoo hoo",INK,500),(203,134,14,"hoo?",(120,96,70,255),600)):
                f=ImageFont.truetype(fp,int(size*k))
                try: f.set_variation_by_axes([wt])
                except Exception: pass
                d.text((x*k,y*k),txt,font=f,fill=col)
        except Exception:
            pass
    elif theme=='conflicts':
        # balance scales in front of the body
        jl(d,P([(128,160),(128,232)]),W,31,amp=0.4*k,col=A); jl(d,P([(70,176),(186,176)]),W,32,amp=0.4*k,col=A)
        for cx,dy in ((70,0),(186,10)):
            jl(d,P([(cx,176),(cx-20,206+dy)]),max(1,int(3*k)),33,amp=0.3*k,col=A); jl(d,P([(cx,176),(cx+20,206+dy)]),max(1,int(3*k)),34,amp=0.3*k,col=A)
            d.chord([(cx-26)*k,(192+dy)*k,(cx+26)*k,(222+dy)*k],0,180,fill=A)
        jl(d,P([(104,234),(152,234)]),W,35,amp=0.4*k,col=A)
    elif theme=='graphics':
        # painter's palette with colour dots + a sun behind the head
        d.ellipse([150*k,170*k,236*k,226*k],fill=(222,206,170,255),outline=INK,width=max(1,int(4*k)))
        circ(214,206,7,fill=PAPER,outline=INK,w=max(1,int(3*k)))
        for (x,y),c in zip(((166,186),(186,178),(206,184),(176,206)),((200,60,50,255),(230,180,40,255),(50,110,190,255),(60,150,80,255))): circ(x,y,7,fill=c,outline=None)
        jl(d,P([(60,230),(112,172)]),max(1,int(6*k)),41,amp=0.4*k); circ(114,170,6,fill=A,outline=None)
    elif theme=='advisor':
        # mortarboard + open book
        d.polygon(P([(128,22),(198,44),(128,66),(58,44)]),fill=INK)
        d.rectangle([100*k,50*k,156*k,66*k],fill=INK)
        jl(d,P([(196,44),(206,74)]),max(1,int(3*k)),50,amp=0.3*k,col=A); circ(206,78,5,fill=A,outline=None)
        d.polygon(P([(76,196),(128,206),(128,236),(76,226)]),fill=(244,238,222,255),outline=INK); d.polygon(P([(128,206),(180,196),(180,226),(128,236)]),fill=(244,238,222,255),outline=INK)
        for y in (206,214,222): jl(d,P([(86,y),(118,y+5)]),max(1,int(2*k)),51,passes=1,amp=0.2*k,col=A); jl(d,P([(138,y+5),(170,y)]),max(1,int(2*k)),52,passes=1,amp=0.2*k,col=A)
    elif theme=='activity':
        # quill and a scroll
        d.rounded_rectangle([150*k,176*k,226*k,232*k],radius=int(6*k),fill=(244,238,222,255),outline=INK,width=max(1,int(3*k)))
        for y in (190,202,214): jl(d,P([(160,y),(214,y)]),max(1,int(2*k)),60+y,passes=1,amp=0.3*k,col=A)
        d.polygon(P([(52,150),(70,140),(110,206),(104,212)]),fill=(250,250,245,255),outline=INK); jl(d,P([(106,208),(116,226)]),max(1,int(3*k)),61,amp=0.2*k)
    elif theme=='troubleshoot':
        # deerstalker cap + magnifier
        d.chord([70*k,30*k,186*k,110*k],180,360,fill=A,outline=INK,width=max(1,int(4*k)))
        d.polygon(P([(70,70),(48,78),(70,82)]),fill=A,outline=INK); d.polygon(P([(186,70),(208,78),(186,82)]),fill=A,outline=INK)
        for x in (100,128,156): jl(d,P([(x,34),(x,70)]),max(1,int(2*k)),70+x,passes=1,amp=0.3*k)
        circ(196,196,24,outline=INK,w=max(1,int(7*k))); jl(d,P([(178,214),(150,240)]),max(1,int(10*k)),71,amp=0.3*k)
    elif theme=='backups':
        # owl guarding a small chest
        d.rectangle([84*k,182*k,172*k,234*k],fill=(170,120,70,255),outline=INK,width=max(1,int(4*k)))
        d.rectangle([84*k,182*k,172*k,198*k],fill=(150,100,55,255),outline=INK,width=max(1,int(4*k)))
        d.rectangle([120*k,192*k,136*k,210*k],fill=A,outline=INK,width=max(1,int(3*k)))
    elif theme=='plugins':
        # an electrical plug on a cable, resting on the branch
        Wp=max(1,int(4*k))
        jl(d,P([(150,236),(168,226),(182,214),(190,204)]),max(1,int(6*k)),110,amp=0.4*k,col=A)
        d.rounded_rectangle([186*k,184*k,222*k,216*k],radius=int(6*k),fill=A,outline=INK,width=Wp)
        for y in (191,207):
            d.rectangle([222*k,(y-3)*k,240*k,(y+3)*k],fill=(200,200,205,255),outline=INK,width=max(1,int(2*k)))
    elif theme=='settings':
        # gear on the branch
        cx,cy,r=196,200,22
        pts=[]
        for i in range(16):
            a=math.radians(i*22.5); rr=r+8 if i%2==0 else r
            pts.append((cx+rr*math.cos(a),cy+rr*math.sin(a)))
        d.polygon(P(pts),fill=A,outline=INK); circ(cx,cy,8,fill=PAPER,outline=INK,w=max(1,int(3*k)))
    return im

import os
out=sys.argv[1] if len(sys.argv)>1 else os.path.join(os.path.dirname(os.path.abspath(__file__)),"themes")
os.makedirs(out, exist_ok=True)
sheet=Image.new("RGBA",(9*140,150),(28,28,30,255))
for i,t in enumerate(ACC):
    im=owl(t)
    im.resize((96,96),Image.LANCZOS).save(f"{out}/owl_{t}.png")
    im.resize((256,256),Image.LANCZOS).save(f"{out}/owl_{t}_256.png")
    sm=im.resize((128,128),Image.LANCZOS); sheet.paste(sm,(i*140+6,10),sm)
sheet.save(f"{out}/sheet.png")

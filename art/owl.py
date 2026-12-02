# Original horned-owl mark in a pencil/ink "field journal" style. Drawn from primitives (no reference image).
import math, random
from PIL import Image, ImageDraw, ImageFilter
INK=(58,40,24,255); PAPER=(233,223,200,255); EDGE=(168,148,112,255)

def jitter_line(d, pts, w, seed, passes=2, amp=1.6, col=INK):
    rnd=random.Random(seed)
    for p in range(passes):
        q=[(x+rnd.uniform(-amp,amp), y+rnd.uniform(-amp,amp)) for x,y in pts]
        d.line(q, fill=col, width=w if p==0 else max(1,w-2), joint="curve")

def arc_pts(cx,cy,rx,ry,a0,a1,n=40):
    return [(cx+rx*math.cos(math.radians(a0+(a1-a0)*i/n)), cy+ry*math.sin(math.radians(a0+(a1-a0)*i/n))) for i in range(n+1)]

def owl(S, detail=True):
    k=S/256.0
    im=Image.new("RGBA",(S,S),(0,0,0,0)); d=ImageDraw.Draw(im)
    r=int(44*k)
    d.rounded_rectangle([int(6*k),int(6*k),S-int(6*k),S-int(6*k)], radius=r, fill=PAPER, outline=EDGE, width=max(1,int(5*k)))
    W=max(1,int(7*k)) if detail else max(1,int(round(S/11)))
    P=lambda pts:[(x*k,y*k) for x,y in pts]
    # body: one teardrop contour from left tuft round to right tuft
    body=[(78,74),(66,40),(100,64)] + arc_pts(128,80,30,12,200,340,12)[1:-1] + [(156,64),(190,40),(178,74)] \
         + arc_pts(128,140,58,78,-20,200,40)[::-1] + [(78,74)]
    # fix ordering of the lower arc so the path closes smoothly
    lower=arc_pts(128,138,58,80,-15,195,48)
    path=[(78,74),(64,38),(102,62),(128,56),(154,62),(192,38),(178,74)] + lower[::-1][:0] + list(reversed(lower))[::-1]
    path=[(78,74),(64,38),(102,62),(128,56),(154,62),(192,38),(178,74)] + lower + [(78,74)]
    jitter_line(d, P(path), W, 1, passes=2 if detail else 1, amp=1.4*k if detail else 0)
    # facial disc
    if detail:
        jitter_line(d, P(arc_pts(128,108,52,40,200,340,24)), max(1,int(4*k)), 2)
    # eyes
    for i,cx in enumerate((100,156)):
        er=22 if detail else 26
        d.ellipse([ (cx-er)*k,(104-er)*k,(cx+er)*k,(104+er)*k ], outline=INK, width=W)
        pr=9 if detail else 11
        d.ellipse([ (cx-pr)*k,(106-pr)*k,(cx+pr)*k,(106+pr)*k ], fill=INK)
    # beak
    jitter_line(d, P([(119,126),(128,146),(137,126)]), W, 3, passes=2 if detail else 1, amp=0.8*k if detail else 0)
    if detail:
        # chest: journal-style feather ticks
        rnd=random.Random(7)
        for row,y in enumerate((168,188,208)):
            for j in range(-2,3):
                x=128+j*20+(10 if row%2 else 0)
                if abs(x-128)>44-row*4: continue
                jitter_line(d, P([(x-7,y),(x,y+8),(x+7,y)]), max(1,int(3*k)), 10+row*5+j, passes=1, amp=0.6*k)
        # branch
        jitter_line(d, P([(52,226),(204,222)]), max(1,int(6*k)), 4, passes=2, amp=1.2*k)
    return im

big=owl(256); big.save("owl_256.png")
sizes={}
for s in (256,128,64,48,32,24,16):
    sizes[s]= owl(s, detail=s>=48) if s>=48 else owl(s*8, detail=False).resize((s,s), Image.LANCZOS)
sizes[256].save("sage.ico", sizes=[(s,s) for s in (16,24,32,48,64,128,256)], append_images=[sizes[s] for s in (16,24,32,48,64,128)])
prev=Image.new("RGBA",(560,280),(28,28,30,255))
prev.paste(sizes[256],(10,10),sizes[256]); x=280
for s in (128,64,48,32,24,16): prev.paste(sizes[s],(x,140-s//2),sizes[s]); x+=s+12
prev.save("owl_preview.png")
# small toolbar mark (owl only, no tile) for the app
mark=Image.new("RGBA",(64,64),(0,0,0,0)); md=ImageDraw.Draw(mark)
o=owl(512, detail=False).resize((64,64),Image.LANCZOS)
o.save("src_owl_mark.png")
print("ok")

def owl_small(S):
    k=S/256.0; im=Image.new("RGBA",(S,S),(0,0,0,0)); d=ImageDraw.Draw(im)
    d.rounded_rectangle([0,0,S-1,S-1], radius=int(40*k), fill=PAPER)
    W=max(1,int(round(S/18)))
    P=lambda pts:[(x*k,y*k) for x,y in pts]
    # egg-shaped body with tall ear tufts
    body=[(70,92),(62,22),(104,62),(152,62),(194,22),(186,92)] + arc_pts(128,148,60,90,-5,185,34) + [(70,92)]
    d.line(P(body), fill=INK, width=W, joint="curve")
    # big touching eye rings + pupils
    for cx in (101,155):
        d.ellipse([(cx-27)*k,(108-27)*k,(cx+27)*k,(108+27)*k], outline=INK, width=W)
        d.ellipse([(cx-10)*k,(110-10)*k,(cx+10)*k,(110+10)*k], fill=INK)
    # beak
    d.polygon(P([(118,140),(138,140),(128,160)]), fill=INK)
    # two wing strokes
    d.line(P([(92,170),(112,206)]), fill=INK, width=W); d.line(P([(164,170),(144,206)]), fill=INK, width=W)
    return im

for s in (32,24,16):
    sizes[s]=owl_small(s*8).resize((s,s), Image.LANCZOS)
sizes[256].save("sage.ico", sizes=[(s,s) for s in (16,24,32,48,64,128,256)], append_images=[sizes[s] for s in (16,24,32,48,64,128)])
prev=Image.new("RGBA",(420,140),(28,28,30,255)); x=10
for s in (64,48,32,24,16):
    im=sizes[s]; big=im.resize((s*2,s*2),Image.NEAREST) if s<=32 else im
    prev.paste(big,(x,70-big.size[1]//2),big); x+=big.size[0]+16
prev.save("owl_small.png")
# toolbar mark: 20px owl (no tile background), ink drawn in light parchment for dark UIs
m=owl_small(160); px=m.load()
for yy in range(m.size[1]):
    for xx in range(m.size[0]):
        r,g,b,a=px[xx,yy]
        px[xx,yy]=(233,223,200,255) if (r,g,b)==INK[:3] or (a>0 and r<150) else (0,0,0,0)
m.resize((20,20),Image.LANCZOS).save("owl_mark.png")
print("ok2")

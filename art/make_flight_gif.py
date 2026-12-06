# The start-up flight as animated GIFs (for the Nexus page / README): the owl glides in, loops once and lands.
#   art/owl_flight.gif        transparent background (square canvas)
#   art/owl_flight_paper.gif  on the journal-paper colour of the Nexus header
# …and a stationary loop: the owl hovers in place, flapping, bobbing gently (seamless, endless).
#   art/owl_hover.gif         transparent        art/owl_hover_paper.gif  on paper
import math, os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
exec(open(os.path.join(HERE, "owl_themes.py")).read().split("import os\nout=sys.argv")[0])   # owl(), flying()
W, H, BOX = 480, 480, 150
sprites = [flying(i, 512).resize((BOX, BOX), Image.LANCZOS) for i in range(3)]
perch = owl("plain", 512).resize((BOX, BOX), Image.LANCZOS)
cx, cy, R = W / 2, H / 2 - 10, 120
start, bottom, land = (-BOX / 2, H * 0.78), (cx, cy + R), (cx, H - BOX / 2 - 8)
ease = lambda t: t * t * (3 - 2 * t)
def where(t):
    if t < 0.3: u = ease(t / 0.3); return (start[0] + (bottom[0] - start[0]) * u, start[1] + (bottom[1] - start[1]) * u), -8
    if t < 0.78:
        u = (t - 0.3) / 0.48; a = math.pi / 2 - u * 2 * math.pi
        return (cx + R * math.cos(a), cy + R * math.sin(a)), -u * 360
    u = ease((t - 0.78) / 0.22); return (bottom[0] + (land[0] - bottom[0]) * u, bottom[1] + (land[1] - bottom[1]) * u), -10 * (1 - u)
def frames(bg):
    out, N = [], 48
    for i in range(N):
        t = i / (N - 1); (x, y), tilt = where(t)
        sp = sprites[[0, 1, 2, 1][i % 4]]
        sp = sp.rotate(tilt, resample=Image.BICUBIC, expand=False)
        im = Image.new("RGBA", (W, H), bg); im.alpha_composite(sp, (int(x - BOX / 2), int(y - BOX / 2))); out.append(im)
    for _ in range(14):   # perched for a moment before the loop restarts
        im = Image.new("RGBA", (W, H), bg); im.alpha_composite(perch, (int(land[0] - BOX / 2), int(land[1] - BOX / 2))); out.append(im)
    return out
def save(fr, path, transparent, durs=None):
    # one palette for every frame (so the transparent index is the same everywhere)
    rgbs = []
    for f in fr:
        if transparent:
            a = f.split()[3]; rgb = Image.new("RGB", f.size, (255, 0, 255)); rgb.paste(f.convert("RGB"), mask=a.point(lambda v: 255 if v > 110 else 0))
        else: rgb = f.convert("RGB")
        rgbs.append(rgb)
    sheet = Image.new("RGB", (W, H * 8)); 
    for k, i in enumerate(range(0, len(rgbs), max(1, len(rgbs) // 8))):
        if k < 8: sheet.paste(rgbs[i], (0, k * H))
    master = sheet.quantize(colors=255, method=Image.MEDIANCUT)
    pal = [r.quantize(palette=master, dither=Image.Dither.NONE) for r in rgbs]
    durs = durs or ([40] * 48 + [70] * 14)
    kw = dict(save_all=True, append_images=pal[1:], duration=durs, loop=0, disposal=2, optimize=False)
    if transparent:
        flat = master.getpalette()[:765]
        idx = min(range(255), key=lambda i: (flat[3*i]-255)**2 + flat[3*i+1]**2 + (flat[3*i+2]-255)**2)
        kw["transparency"] = idx
    pal[0].save(path, **kw)
save(frames((0, 0, 0, 0)), os.path.join(HERE, "owl_flight.gif"), True)
save(frames((233, 223, 200, 255)), os.path.join(HERE, "owl_flight_paper.gif"), False)
# stationary loop
HW = 300
def hover(bg):
    out = []
    seq = [0, 0, 1, 2, 2, 1]   # wings up, down
    N = 24
    for i in range(N):
        t = i / N
        y = HW / 2 + 10 * math.sin(2 * math.pi * t) - 4
        sp = sprites[seq[i % len(seq)]].resize((200, 200), Image.LANCZOS).rotate(3 * math.sin(2 * math.pi * t), resample=Image.BICUBIC)
        im = Image.new("RGBA", (HW, HW), bg); im.alpha_composite(sp, (HW // 2 - 100, int(y - 100))); out.append(im)
    return out
_W, _H = W, H
W = H = HW
save(hover((0, 0, 0, 0)), os.path.join(HERE, "owl_hover.gif"), True, [55] * 24)
save(hover((233, 223, 200, 255)), os.path.join(HERE, "owl_hover_paper.gif"), False, [55] * 24)
W, H = _W, _H
print("art/owl_hover.gif and art/owl_hover_paper.gif written")
print("art/owl_flight.gif and art/owl_flight_paper.gif written")

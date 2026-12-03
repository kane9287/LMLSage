# App icon (assets/sage.ico) and the 20-px toolbar mark (assets/owl_mark.png), from the coloured Sage owl.
import os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
exec(open(os.path.join(HERE, "owl_themes.py")).read().split("import os\nout=sys.argv")[0])   # owl(theme,S,tile)
A = os.path.join(HERE, "..", "assets")
big = owl("plain", 1024)
sizes = {s: big.resize((s, s), Image.LANCZOS) for s in (16, 24, 32, 48, 64, 128, 256)}
sizes[256].save(os.path.join(A, "sage.ico"), sizes=[(s, s) for s in sizes], append_images=[sizes[s] for s in (16, 24, 32, 48, 64, 128)])
owl("plain", 400, tile=False).crop((40, 40, 360, 360)).resize((20, 20), Image.LANCZOS).save(os.path.join(A, "owl_mark.png"))
print("icon and mark written")

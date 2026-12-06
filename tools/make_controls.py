# Builds rules/game-controls.json: RDR2's input actions (INPUT_*), their hashes, default keyboard/mouse keys,
# default controller buttons and the contexts they work in.
# Source: femga/rdr3_discoveries, Controls/README.md (https://github.com/femga/rdr3_discoveries).
# Usage: python tools/make_controls.py README.md > rules/game-controls.json
import html, json, re, sys
VK = {"Shift": 0x10, "Control": 0x11, "Alt": 0x12, "Space": 0x20, "Enter": 0x0D, "Numpad Enter": 0x10D, "Backspace": 0x08,
      "Esc": 0x1B, "Tab": 0x09, "Arrow Up": 0x26, "Arrow Down": 0x28, "Arrow Left": 0x25, "Arrow Right": 0x27,
      "Page Up": 0x21, "Page Down": 0x22, "Home": 0x24, "End": 0x23, "Delete": 0x2E, "Insert": 0x2D, "Capslock": 0x14,
      "Right Shift": 0xA1, "Left Shift": 0xA0, "Right Control": 0xA3, "Left Control": 0xA2,
      "‑": 0xBD, "-": 0xBD, "=": 0xBB, "[": 0xDB, "]": 0xDD, ";": 0xBA, "'": 0xDE, ",": 0xBC, ".": 0xBE, "/": 0xBF, "\\": 0xDC, "`": 0xC0,
      "Mouse_Left_Click": 0x01, "Mouse_Right_Click": 0x02, "Mouse_Scroll_Click": 0x04, "Mouse_Button_1": 0x05, "Mouse_Button_2": 0x06,
      "Mouse_Scroll_Up": 0x100, "Mouse_Scroll_Down": 0x101}
for i in range(1, 25): VK["F%d" % i] = 0x6F + i
for i in range(10): VK["Numpad %d" % i] = 0x60 + i; VK[str(i)] = 0x30 + i
for c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ": VK[c] = ord(c)
src = open(sys.argv[1], encoding="utf-8").read()
out, unknown = {}, set()
for line in src.splitlines():
    m = re.match(r"^\|?\s*(0x[0-9A-Fa-f]{6,8})\s*\|", line.strip())
    if not m: continue
    p = [x.strip() for x in line.strip().strip("|").split("|")]
    if len(p) < 4: continue
    h, name, kb, pad = p[:4]; ctx = p[4] if len(p) > 4 else ""
    keys = []
    for tok in re.split(r"<br>", html.unescape(kb)):
        tok = tok.strip()
        if not tok or "UNUSED" in tok or tok.startswith("Mouse_Move"): continue
        if tok in VK: keys.append(VK[tok])
        else: unknown.add(tok)
    contexts = [c.strip() for c in re.split(r"<br>", ctx) if c.strip()]
    pads = [x.strip() for x in re.split(r"<br>", html.unescape(pad)) if x.strip() and "UNUSED" not in x]
    e = out.setdefault(name, {"name": name, "hash": "0x%08X" % int(h, 16), "keys": [], "pad": [], "contexts": []})
    for k in keys:
        if k not in e["keys"]: e["keys"].append(k)
    for x in pads:
        if x not in e["pad"]: e["pad"].append(x)
    for c in contexts:
        if c not in e["contexts"]: e["contexts"].append(c)
if unknown: sys.stderr.write("unmapped keyboard names: " + ", ".join(sorted(unknown)) + "\n")
print(json.dumps({"format": 1, "source": "https://github.com/femga/rdr3_discoveries/blob/master/Controls/README.md",
                  "controls": sorted(out.values(), key=lambda e: e["name"])}, indent=0, ensure_ascii=False))

"""Crop regions of an atlas onto a dark bg at 2x for inspection, and print a colour histogram of each.
  python -I art/crop.py ATLAS OUT x,y,w,h [x,y,w,h ...]"""
import sys
from collections import Counter
from PIL import Image
im = Image.open(sys.argv[1]).convert("RGBA"); out = sys.argv[2]
crops = []
for spec in sys.argv[3:]:
    x, y, w, h = map(int, spec.split(","))
    c = im.crop((x, y, x + w, y + h)); crops.append(c)
    px = [p[:3] for p in c.getdata() if p[3] > 200]
    q = Counter((r // 24 * 24, g // 24 * 24, b // 24 * 24) for r, g, b in px).most_common(6)
    print(spec, ["#%02x%02x%02x %d" % (*k, v) for k, v in q])
W = max(c.width for c in crops) * 2; H = sum(c.height * 2 + 8 for c in crops)
sheet = Image.new("RGBA", (W, H), (60, 60, 80, 255)); y = 0
for c in crops:
    sheet.alpha_composite(c.resize((c.width * 2, c.height * 2), Image.LANCZOS), (0, y)); y += c.height * 2 + 8
sheet.save(out)

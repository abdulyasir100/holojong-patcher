"""List sprite-ish regions in an atlas (alpha islands) and draw a numbered overlay.
  python -I art/boxes.py ATLAS.png OUT_overlay.png"""
import sys, cv2, numpy as np
from PIL import Image, ImageDraw
src, out = sys.argv[1], sys.argv[2]
im = Image.open(src).convert("RGBA"); a = np.array(im)[:, :, 3]
mask = cv2.dilate((a > 8).astype(np.uint8), np.ones((7, 7), np.uint8))
n, _, stats, _ = cv2.connectedComponentsWithStats(mask)
boxes = sorted([tuple(map(int, s[:4])) for s in stats[1:] if s[4] > 400], key=lambda b: (b[1] // 60, b[0]))
ov = Image.new("RGBA", im.size, (40, 40, 60, 255)); ov.alpha_composite(im); d = ImageDraw.Draw(ov)
for i, (x, y, w, h) in enumerate(boxes):
    d.rectangle([x, y, x + w, y + h], outline=(255, 0, 80), width=2); d.text((x + 3, y + 2), str(i), fill=(255, 255, 0))
    print(i, x, y, w, h)
ov.save(out)

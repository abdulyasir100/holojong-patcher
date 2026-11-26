"""Repaint Japanese text baked into a UI atlas with English, from a JSON spec.
  python -I art/repaint.py art/specs/UIA_Home.json [--install DIR]

Spec: {"source": dumped atlas png, "targets": [runtime texture file names], "styles": {...},
       "edits": [{"erase": {...}, "text": "A\nB", "box": [x,y,w,h], "style": name, "rotate": deg, "italic": 0.2}]}
erase: {"clear": [[x,y],...]}                       -> polygon becomes transparent
       {"inpaint": [x,y,w,h], "capsule": [x0,y0,x1,y1], "ring": [[color,width],...]}
                                                     -> pill body is inpainted, its border ring redrawn, outside the pill cleared
Writes translations/en/Texture/<target>.png (one per target) and art/out/<atlas>_preview.png (before | after).
"""
import argparse, json, shutil
from pathlib import Path
import cv2, numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
FONT = ROOT / "art/fonts/Fredoka.ttf"
OUT = ROOT / "translations/en/Texture"

def rgb(c): c = c.lstrip("#"); return tuple(int(c[i:i + 2], 16) for i in (0, 2, 4))

def font(size, weight=700, width=100):
    f = ImageFont.truetype(str(FONT), size); f.set_variation_by_axes([weight, width]); return f

def dilate(mask, r):
    if r <= 0: return mask
    k = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * r + 1, 2 * r + 1)); return cv2.dilate(mask, k)

def fill_layer(shape, colors, mode):
    h, w = shape
    if len(colors) == 1: return np.full((h, w, 3), rgb(colors[0]), np.float32)
    a, b = np.array(rgb(colors[0]), np.float32), np.array(rgb(colors[1]), np.float32)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    t = {"v": yy / max(h - 1, 1), "h": xx / max(w - 1, 1)}.get(mode, (xx / max(w - 1, 1) + (1 - yy / max(h - 1, 1))) / 2)
    return a + (b - a) * t[..., None]

def render(text, st, size=160):
    """Text with fill + outline + rim + drop shadow, rendered big (downscaled later for clean edges)."""
    f = font(size, st.get("weight", 700), st.get("width", 100))
    lines = text.split("\n")
    lh = int(size * st.get("line", 0.95))
    widths = [f.getbbox(l)[2] - f.getbbox(l)[0] for l in lines]
    ow, rw = st.get("outline", ["#000", 0])[1] * size // 100, st.get("rim", ["#fff", 0])[1] * size // 100
    sd = st.get("shadow", ["#000", 0, 0]); sx, sy = sd[1] * size // 100, sd[2] * size // 100
    pad = ow + rw + max(abs(sx), abs(sy)) + 8 + sum(l[1] + max(abs(l[2]), abs(l[3])) for l in st.get("layers", [])) * size // 100
    W, H = max(widths) + 2 * pad, lh * len(lines) + size // 4 + 2 * pad
    m = Image.new("L", (W, H)); d = ImageDraw.Draw(m)
    for i, l in enumerate(lines):
        x0 = {"left": pad, "right": W - pad - widths[i]}.get(st.get("align"), (W - widths[i]) // 2)
        d.text((x0 - f.getbbox(l)[0], pad + i * lh), l, font=f, fill=255)
    mask = np.array(m)
    ys, xs = np.nonzero(mask); fill = fill_layer((ys.max() - ys.min() + 1, W), st["fill"], st.get("grad", "v"))
    fill_full = np.zeros((H, W, 3), np.float32); fill_full[ys.min():ys.max() + 1] = fill
    out = np.zeros((H, W, 4), np.float32)
    def put(alpha, color):
        a = alpha.astype(np.float32)[..., None] / 255.0
        col = np.broadcast_to(np.array(rgb(color), np.float32), (H, W, 3)) if isinstance(color, str) else color
        out[..., :3] = col * a + out[..., :3] * (1 - a); out[..., 3:] = 255 * a + out[..., 3:] * (1 - a)
    if "layers" in st:
        for color, wd, dx, dy in st["layers"]:
            put(np.roll(np.roll(dilate(mask, wd * size // 100), dy * size // 100, 0), dx * size // 100, 1), color)
    else:
        rim = dilate(mask, ow + rw)
        if sx or sy: put(np.roll(np.roll(rim, sy, 0), sx, 1), sd[0])
        if rw: put(rim, st["rim"][0])
        if ow: put(dilate(mask, ow), st["outline"][0])
    put(mask, fill_full)
    return Image.fromarray(out.clip(0, 255).astype(np.uint8), "RGBA"), Image.fromarray(mask, "L")

def transform(pair, italic=0.0, rotate=0.0):
    def one(im):
        if italic:
            w, h = im.size; dx = int(abs(italic) * h)
            im = im.transform((w + dx, h), Image.AFFINE, (1, italic, -dx if italic > 0 else 0, 0, 1, 0), Image.BICUBIC)
        return im.rotate(rotate, Image.BICUBIC, expand=True) if rotate else im
    im, m = one(pair[0]), one(pair[1]); bb = im.getbbox()
    return im.crop(bb), m.crop(bb)

def mask_offset(src, base, mask):
    """Where the original mask sprite sits over its base sprite: match mask alpha against the base's white fill."""
    b = np.array(src.crop((base[0], base[1], base[0] + base[2], base[1] + base[3])))
    m = np.array(src.crop((mask[0], mask[1], mask[0] + mask[2], mask[1] + mask[3])))[..., 3].astype(np.float32)
    white = ((b[..., :3].min(axis=2) > 200) & (b[..., 3] > 200)).astype(np.float32)
    r = cv2.matchTemplate(white, m, cv2.TM_CCORR_NORMED); _, score, _, (dx, dy) = cv2.minMaxLoc(r)
    return dx, dy, score

def place_masked(atlas, src, ed, st):
    """Base sprite (outlined text) + mask sprite (fill shapes) that the game overlays: keep them aligned."""
    base, mask = ed["base"], ed["mask"]
    dx, dy, score = mask_offset(src, base, mask); print(f"  {ed['text']!r}: mask offset ({dx},{dy}) score {score:.2f}")
    im, m = transform(render(ed["text"], st), ed.get("italic", 0), ed.get("rotate", 0))
    fb = m.getbbox(); fw, fh = fb[2] - fb[0], fb[3] - fb[1]
    s = min(base[2] / im.width, base[3] / im.height, mask[2] * 0.99 / fw, mask[3] * 0.99 / fh)
    im = im.resize((max(1, int(im.width * s)), max(1, int(im.height * s))), Image.LANCZOS)
    m = m.resize(im.size, Image.LANCZOS); fb = m.getbbox()
    # centre the fill inside the mask window (in base coordinates), keep the whole label inside the base rect
    ox = int(dx + (mask[2] - (fb[2] - fb[0])) / 2 - fb[0]); oy = int(dy + (mask[3] - (fb[3] - fb[1])) / 2 - fb[1])
    ox = min(max(ox, 0), base[2] - im.width); oy = min(max(oy, 0), base[3] - im.height)
    a = np.array(atlas)
    a[base[1]:base[1] + base[3], base[0]:base[0] + base[2]] = 0
    a[mask[1]:mask[1] + mask[3], mask[0]:mask[0] + mask[2]] = 0
    atlas = Image.fromarray(a, "RGBA"); atlas.alpha_composite(im, (base[0] + ox, base[1] + oy))
    mw = Image.new("L", (base[2], base[3])); mw.paste(m, (ox, oy))
    mw = mw.crop((dx, dy, dx + mask[2], dy + mask[3]))
    white = Image.new("RGBA", mw.size, (255, 255, 255, 0)); white.putalpha(mw)
    atlas.alpha_composite(white, (mask[0], mask[1]))
    return atlas

def erase(atlas, e):
    a = np.array(atlas)
    if "clear" in e:
        m = Image.new("L", atlas.size); ImageDraw.Draw(m).polygon([tuple(p) for p in e["clear"]], fill=255)
        a[np.array(m) > 0] = 0
    if "pill" in e:  # capsule button: measure it, inpaint the body, rebuild the border from its own clean top edge
        x, y, w, h = e["pill"]; bx, by, bw, bh = e["bounds"]
        al = a[by:by + bh, bx:bx + bw, 3] > 128
        lefts = [np.argmax(r) if r.any() else bw for r in al]; cy = int(np.argmin(lefts)); x0 = lefts[cy]
        x1 = bw - 1 - min(np.argmax(r[::-1]) if r.any() else bw for r in al[cy - 3:cy + 4])
        col = e.get("probe_x", x1 - (bh // 3)); y0 = int(np.argmax(al[:, col])); r = cy - y0
        cap = Image.new("L", atlas.size)
        ImageDraw.Draw(cap).rounded_rectangle([bx + x0, by + y0, bx + x1, by + cy + r], radius=r, fill=255)
        cap = np.array(cap); dist = cv2.distanceTransform((cap > 0).astype(np.uint8), cv2.DIST_L2, 5)
        ringw = e.get("ring", 12)
        prof = a[by + y0:by + y0 + ringw + 1, bx + col].copy()  # edge profile, outermost first
        region = np.zeros(a.shape[:2], bool); region[y:y + h, x:x + w] = True
        hole = region & (dist > ringw)
        # body is a vertical gradient: fill each hole row with the median of that row's clean body pixels
        clean = (dist > ringw) & ~hole & (a[..., :3].max(axis=2) < 170)  # skip icons/sparkles (bright)
        last = None
        for yy in range(y, y + h):
            row = clean[yy]
            if row.any(): last = np.median(a[yy, row, :3], axis=0)
            if last is not None: a[yy, hole[yy], :3] = last
        edge = region & (dist > 0) & (dist <= ringw)
        a[edge] = prof[np.clip(dist[edge].astype(int) - 1, 0, ringw)]
        a[region & (dist == 0)] = 0
        a[region & (dist > ringw), 3] = 255
    if "fill" in e:  # flat/gradient body: inpaint a rect that lies inside it
        x, y, w, h = e["fill"]; hole = np.zeros(a.shape[:2], np.uint8); hole[y:y + h, x:x + w] = 255
        a[..., :3] = cv2.inpaint(np.ascontiguousarray(a[..., :3]), hole, 15, cv2.INPAINT_TELEA)
    if "inpaint" in e:
        x, y, w, h = e["inpaint"]; x0, y0, x1, y1 = e["capsule"]
        def capsule(shrink):
            m = Image.new("L", atlas.size)
            ImageDraw.Draw(m).rounded_rectangle([x0 + shrink, y0 + shrink, x1 - shrink, y1 - shrink], radius=(y1 - y0) // 2 - shrink, fill=255)
            return np.array(m) > 0
        region = np.zeros(a.shape[:2], bool); region[y:y + h, x:x + w] = True
        ring = sum(wd for _, wd in e.get("ring", []))
        body = capsule(ring)
        hole = (region & body).astype(np.uint8) * 255
        a[..., :3] = cv2.inpaint(np.ascontiguousarray(a[..., :3]), hole, 9, cv2.INPAINT_TELEA)
        s = 0  # border ring, outermost first, only inside the edit region
        for color, wd in e.get("ring", []):
            band = capsule(s) & ~capsule(s + wd) & region
            a[band, :3] = rgb(color); a[band, 3] = 255; s += wd
        outside = region & ~capsule(0); a[outside] = 0
    return Image.fromarray(a, "RGBA")

def main():
    ap = argparse.ArgumentParser(); ap.add_argument("spec"); ap.add_argument("--install"); a = ap.parse_args()
    spec = json.loads(Path(a.spec).read_text(encoding="utf-8"))
    src = Image.open(spec["source"]).convert("RGBA"); atlas = src.copy()
    for ed in spec["edits"]:
        if "base" in ed: atlas = place_masked(atlas, src, ed, spec["styles"][ed["style"]]); continue
        if "erase" in ed: atlas = erase(atlas, ed["erase"])
        if "text" not in ed: continue
        im, _ = transform(render(ed["text"], spec["styles"][ed["style"]]), ed.get("italic", 0), ed.get("rotate", 0))
        x, y, w, h = ed["box"]; s = min(w / im.width, h / im.height)
        im = im.resize((max(1, int(im.width * s)), max(1, int(im.height * s))), Image.LANCZOS)
        atlas.alpha_composite(im, (x + (w - im.width) // 2, y + (h - im.height) // 2))
    OUT.mkdir(parents=True, exist_ok=True)
    for t in spec["targets"]:
        atlas.save(OUT / t)
        if a.install: Path(a.install).mkdir(parents=True, exist_ok=True); shutil.copy2(OUT / t, Path(a.install) / t)
    bg = Image.new("RGBA", (src.width * 2 + 16, src.height), (40, 40, 60, 255))
    bg.alpha_composite(src, (0, 0)); bg.alpha_composite(atlas, (src.width + 16, 0))
    (ROOT / "art/out").mkdir(parents=True, exist_ok=True)
    pv = ROOT / f"art/out/{Path(a.spec).stem}_preview.png"; bg.save(pv); print("wrote", [str(OUT / t) for t in spec["targets"]], "preview", pv)

if __name__ == "__main__":
    main()

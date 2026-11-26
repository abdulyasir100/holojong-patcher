"""Static Fredoka weights for WPF (no variable-font support) + the patcher icon.  python -I tools/make_assets.py"""
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from PIL import Image, ImageDraw, ImageFont
ROOT = Path(__file__).resolve().parent.parent; OUT = ROOT / "patcher/Assets"; OUT.mkdir(parents=True, exist_ok=True)
for name, w in (("Fredoka-SemiBold", 600), ("Fredoka-Bold", 700)):
    f = instantiateVariableFont(TTFont(ROOT / "art/fonts/Fredoka.ttf"), {"wght": w, "wdth": 100}, updateFontNames=True)
    f.save(OUT / f"{name}.ttf")
# icon: a mahjong tile with "EN", in the game's purple/cyan
S = 256; im = Image.new("RGBA", (S, S)); d = ImageDraw.Draw(im)
d.rounded_rectangle([28, 10, 228, 246], 44, fill="#5b46f0")                 # tile back/side
d.rounded_rectangle([28, 10, 228, 222], 44, fill="#ffffff", outline="#2a2338", width=10)
d.rounded_rectangle([54, 36, 202, 196], 26, fill="#e9fbfb")
font = ImageFont.truetype(str(OUT / "Fredoka-Bold.ttf"), 104)
d.text((128, 118), "EN", font=font, anchor="mm", fill="#5b46f0", stroke_width=6, stroke_fill="#ffffff")
for x, y in ((206, 34), (50, 214)):                                          # four-point sparkles
    d.polygon([(x, y - 18), (x + 5, y - 5), (x + 18, y), (x + 5, y + 5), (x, y + 18), (x - 5, y + 5), (x - 18, y), (x - 5, y - 5)], fill="#86f2f4")
im.save(OUT / "app.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
im.save(OUT / "app.png")
print("ok", sorted(p.name for p in OUT.iterdir()))

"""Spec for the tile faces with a small digit in the top-left corner of every number tile (like Mahjong Soul's tile index).
  python -I art/tile_digits.py            -> art/specs/MahjongHai.json, then: python -I art/repaint.py art/specs/MahjongHai.json
Positions come from the dumped sheet's own .sprites.tsv (y counted from the bottom), so a new sheet hash only needs SHEET changed.
Tile names end in 1x sou, 2x pin, 3x man; x0 is the red five. Honours 01-07 = East South West North White Green Red."""
import json
from pathlib import Path

SHEET = "sactx-0-2048x2048-DXT5_BC3-MahjongHai_09_0_00001-2f0de4ec"
DUMP = Path("F:/HoloMahjong-lab/BepInEx/HoloMahjongEN-dump")
# The game shows only the middle of each 256x256 face (about x 40..216: a tile is narrower than it is tall), so the digit sits
# inside that window, with a light edge to stay readable over the art it touches (9-pin, 9-sou). Tune after a look in a match.
# Hand tiles are 3D: the top rows of the picture land on the tile's bevelled edge and smear (seen 2026-12-01), so stay below y 24.
INSET, BOX = (52, 14), (28, 34)

HONOURS = {"01": ("E", "ink"), "02": ("S", "ink"), "03": ("W", "ink"), "04": ("N", "ink"), "05": ("W", "black"), "06": ("G", "green"), "07": ("R", "red")}
OUTLINE = ["#efefef", 9]

edits, seen = [], set()   # the dump appends to the .tsv on every run: each sprite once
for line in (DUMP / f"{SHEET}.sprites.tsv").read_text(encoding="utf-8").splitlines():
    name, x, y, w, h = line.split("\t")[:5]
    kind = name.rsplit("_", 1)[-1]
    if not kind.isdigit() or name in seen: continue
    seen.add(name)
    text, style = HONOURS.get(kind) or (("5", "red") if kind[1] == "0" else (kind[1], "ink"))
    edits.append({"text": text, "style": style,
                  "box": [int(x) + INSET[0], 2048 - int(y) - int(h) + INSET[1], BOX[0] + (12 if text == "W" else 0), BOX[1]], "note": name})   # W is wide: the fit would shrink it
spec = {"source": str(DUMP / f"{SHEET}.png").replace("\\", "/"), "targets": [SHEET + ".png"],
        "styles": {k: {"fill": [c], "weight": 700, "outline": OUTLINE} for k, c in {"ink": "#2a2a3c", "red": "#c81e28", "green": "#0f6e36", "black": "#000000"}.items()},
        "edits": sorted(edits, key=lambda e: e["note"])}
out = Path(__file__).resolve().parent / "specs/MahjongHai.json"
out.write_text(json.dumps(spec, indent=1), encoding="utf-8"); print(out, len(edits), "digits")

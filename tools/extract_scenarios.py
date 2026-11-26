"""Pull Utage scenario CSVs (TextAssets) out of the game's downloaded bundle cache. Read-only.
  python -I tools/extract_scenarios.py [name-regex]      (default: tutorial_intro)
Writes source/scenarios/<name>.csv (source/ is gitignored: game data never goes in git)."""
import re, sys
from pathlib import Path
import UnityPy

CACHE = Path.home() / "AppData/LocalLow/Unity/Aiming Inc__HoloMahjong"
OUT = Path(__file__).resolve().parent.parent / "source/scenarios"
want = re.compile(sys.argv[1] if len(sys.argv) > 1 else "tutorial_intro", re.I)
OUT.mkdir(parents=True, exist_ok=True); found = 0
for data in CACHE.rglob("__data"):
    try: env = UnityPy.load(str(data))
    except Exception as e: print("skip", data.parent.name, e); continue
    for obj in env.objects:
        if obj.type.name != "TextAsset": continue
        ta = obj.read(); name = getattr(ta, "m_Name", "") or getattr(ta, "name", "")
        if not want.search(name): continue
        text = ta.m_Script if hasattr(ta, "m_Script") else ta.script
        if isinstance(text, (bytes, bytearray)): text = text.decode("utf-8", "replace")
        (OUT / f"{name}.csv").write_text(text, encoding="utf-8"); found += 1
print(found, "scenario files ->", OUT)

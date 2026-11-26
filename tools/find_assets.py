"""List assets whose name matches a regex across the bundle cache and the game's own .assets files. Read-only.
  python -I -X utf8 tools/find_assets.py REGEX"""
import re, sys
from pathlib import Path
import UnityPy
want = re.compile(sys.argv[1], re.I)
roots = [Path.home() / "AppData/LocalLow/Unity/Aiming Inc__HoloMahjong", Path("F:/HoloMahjong-lab/HoloMahjong_Data")]
for root in roots:
    files = list(root.rglob("__data")) + [p for p in root.glob("*.assets")] + [p for p in root.glob("level*")]
    for f in files:
        try: env = UnityPy.load(str(f))
        except Exception: continue
        for o in env.objects:
            try: name = o.peek_name() or ""
            except Exception: name = ""
            if want.search(name): print(o.type.name, repr(name), o.byte_size, f)

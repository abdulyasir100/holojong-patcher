"""Find which assets contain a UTF-8 string (raw object bytes), across the bundle cache + game .assets. Read-only.
  python -I -X utf8 tools/grep_assets.py "text" [more ...]"""
import sys
from pathlib import Path
import UnityPy
needles = [s.encode("utf-8") for s in sys.argv[1:]]
roots = [Path.home() / "AppData/LocalLow/Unity/Aiming Inc__HoloMahjong", Path("F:/HoloMahjong-lab/HoloMahjong_Data")]
for root in roots:
    for f in list(root.rglob("__data")) + list(root.glob("*.assets")) + list(root.glob("level*")):
        try: env = UnityPy.load(str(f))
        except Exception: continue
        for o in env.objects:
            try: raw = o.get_raw_data()
            except Exception: continue
            for n in needles:
                if n in raw:
                    try: name = o.peek_name()
                    except Exception: name = "?"
                    print(o.type.name, repr(name), len(raw), "|", n.decode(), "|", f)

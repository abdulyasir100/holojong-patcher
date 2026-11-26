"""Dump movie_chapter_master and inspect the bundle holding tutorial_Movie. Read-only.  python -I -X utf8 tools/peek_movie.py"""
from pathlib import Path
import UnityPy
OUT = Path(__file__).resolve().parent.parent / "source/movie"; OUT.mkdir(parents=True, exist_ok=True)
env = UnityPy.load("F:/HoloMahjong-lab/HoloMahjong_Data/resources.assets")
for o in env.objects:
    if o.type.name == "TextAsset" and o.peek_name() == "movie_chapter_master":
        t = o.read(); s = t.m_Script; s = s.decode("utf-8", "replace") if isinstance(s, (bytes, bytearray)) else s
        (OUT / "movie_chapter_master.txt").write_text(s, encoding="utf-8"); print(s[:1500])
b = Path.home() / "AppData/LocalLow/Unity/Aiming Inc__HoloMahjong/be1c648f3aa6517a293860f97e603e50/38e6d0a918094042768b5789081ad490/__data"
env = UnityPy.load(str(b))
print("files in bundle:", {k: (type(v).__name__, getattr(v, "size", None) or len(getattr(v, "bytes", b"") or b"")) for k, v in env.files.items()})
for f in env.files.values():
    for k, v in getattr(f, "files", {}).items(): print("  inner:", k, type(v).__name__, len(v.bytes) if hasattr(v, "bytes") else "")
for o in env.objects:
    if o.peek_name() == "tutorial_Movie":
        try: print("tree:", o.read_typetree())
        except Exception as e: print("no typetree:", e, o.get_raw_data()[:200])

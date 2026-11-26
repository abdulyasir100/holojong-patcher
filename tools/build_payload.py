"""Build patcher/payload.zip: BepInEx + XUnity.AutoTranslator (pinned, sha256-checked) + our plugin, pack and art.
  python -I tools/build_payload.py
The zip mirrors the game folder; the patcher extracts it there and records every file for uninstall."""
import hashlib, urllib.request, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
VENDOR = ROOT / "vendor"
PINS = {  # name: (url, sha256)
    "bepinex.zip": ("https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip",
                    "5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4"),
    "xat.zip": ("https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.3.1/XUnity.AutoTranslator-BepInEx-IL2CPP-5.6.3.1.zip",
                "f1d4d3151a061edfcda815e4472fe1f1de8756bdc23708c9b5ebb9bfe736fb1f"),
}
OURS = [  # (source, path in game folder)
    ("probe/bin/Release/net6.0/HoloMahjongEN.dll", "BepInEx/plugins/HoloMahjongEN.dll"),
    ("translations/en/Text/HoloMahjongEN.txt", "BepInEx/Translation/en/Text/HoloMahjongEN.txt"),
    ("translations/en/Text/HoloMahjongEN_resizer.txt", "BepInEx/Translation/en/Text/HoloMahjongEN_resizer.txt"),
    ("release/config/AutoTranslatorConfig.ini", "BepInEx/config/AutoTranslatorConfig.ini"),
    ("release/config/dev.venomaru.holomahjong-en.cfg", "BepInEx/config/dev.venomaru.holomahjong-en.cfg"),
    ("release/config/BepInEx.cfg", "BepInEx/config/BepInEx.cfg"),
    ("release/NOTICES.txt", "BepInEx/HoloMahjongEN/NOTICES.txt"),
]

def vendor(name):
    url, sha = PINS[name]; p = VENDOR / name
    if not p.exists():
        VENDOR.mkdir(exist_ok=True); print("downloading", url); urllib.request.urlretrieve(url, p)
    got = hashlib.sha256(p.read_bytes()).hexdigest()
    if got != sha: raise SystemExit(f"{name}: sha256 {got} != pinned {sha}")
    return p

def main():
    out = ROOT / "patcher/payload.zip"; seen = set()
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        def add(arc, data):
            if arc in seen: return
            seen.add(arc); z.writestr(arc, data)
        for src, arc in OURS: add(arc, (ROOT / src).read_bytes())           # ours win over vendor files
        for lic in sorted((ROOT / "release/licenses").glob("*.txt")):   # LGPL/MIT/OFL texts travel with the binaries and fonts
            add(f"BepInEx/HoloMahjongEN/licenses/{lic.name}", lic.read_bytes())
        for tsv in sorted((ROOT / "translations/en/Movie").glob("*.tsv")):
            add(f"BepInEx/Translation/en/Movie/{tsv.name}", tsv.read_bytes())
        for png in sorted((ROOT / "translations/en/Texture").glob("*.png")):
            add(f"BepInEx/plugins/HoloMahjongEN/textures/{png.name}", png.read_bytes())
        for name in PINS:
            with zipfile.ZipFile(vendor(name)) as v:
                for i in v.infolist():
                    if not i.is_dir(): add(i.filename, v.read(i))
    print(f"{out} {out.stat().st_size / 1e6:.1f} MB, {len(seen)} files")
    assert "winhttp.dll" in seen and "BepInEx/plugins/HoloMahjongEN.dll" in seen and "BepInEx/core/BepInEx.Unity.IL2CPP.dll" in seen

if __name__ == "__main__":
    main()

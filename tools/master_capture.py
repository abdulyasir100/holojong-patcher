"""Turn the dumped master data into translator input (CSV with speaker context), skipping what players never read.
  python -I -X utf8 tools/master_capture.py   -> source/master/capture.csv  (Command,Arg1,Text; Arg1 = speaker)"""
import csv, re, sys
sys.path.insert(0, str(__import__("pathlib").Path(__file__).resolve().parent))
import master_strings as m

SKIP_TABLES = {95, 96}                 # chat filter word lists (NG / OK words): never displayed
SKIP_FIELDS = {"Params"}               # script parameters
SKIP_PREFIX = ("【翻訳不要】",)          # the developers' own "no translation needed" mark

def main():
    tabs = m.tables()
    names = {str(r["Code"]): r["Name"] for r in tabs[15]}   # character code -> name (CharacterMaster)
    def speaker(r):
        if "CharacterCode" in r: return names.get(str(r["CharacterCode"]))
        if "EventCode" in r and "TalkText" in r: return names.get(str(r["EventCode"])[:4])
        return None
    seen, rows = set(), []
    for t, tab in enumerate(tabs):
        if t in SKIP_TABLES or not isinstance(tab, list): continue
        for r in tab:
            if not isinstance(r, dict): continue
            for k, v in r.items():
                if k in SKIP_FIELDS or not isinstance(v, str) or not m.JP.search(v) or v.startswith(SKIP_PREFIX) or v in seen: continue
                seen.add(v); sp = speaker(r) if k in ("TalkText", "JukeboxVoiceText") else None
                rows.append(("Chara" if sp else "", sp or "", v.replace("\n", "\\n")))
    with open(m.M / "capture.csv", "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f); w.writerow(["Command", "Arg1", "Text"]); w.writerows(rows)
    print(len(rows), "strings ->", m.M / "capture.csv", "|", sum(1 for r in rows if r[1]), "with speaker")

if __name__ == "__main__":
    main()

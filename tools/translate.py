"""Translate captured XUnity.AutoTranslator lines (ja -> en) with the claude CLI,
enforcing glossary.tsv (romaji mahjong terms, official talent names).

  python -I tools/translate.py CAPTURE.txt [CAPTURE2.txt ...] [--install DIR] [--model opus]
  python -I tools/translate.py --selftest

Lines that pass the checks go to translations/en/Text/HoloMahjongEN.txt.
Lines that fail go to translations/review/failed.tsv. Nothing is written to the game unless --install is given.
"""
import argparse, concurrent.futures as cf, csv, json, re, shutil, subprocess, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "translations/en/Text/HoloMahjongEN.txt"
FAILED = ROOT / "translations/review/failed.tsv"
KEPT = ROOT / "translations/review/kept.tsv"  # lines the model left as-is (player names etc.), never re-sent
JP = re.compile(r"[ぁ-ゟァ-ヺ㐀-鿿ｦ-ﾟ]")  # kana + CJK; excludes ・ and ー, which English text uses as bullets/dashes
KATA = re.compile(r"[ァ-ヺー]")
TAG = re.compile(r"<[^>]+>|\{\d+\}")

# --- XUnity text file format -------------------------------------------------
def unesc(s): return re.sub(r"\\(.)", lambda m: {"n": "\n", "r": "\r", "t": "\t"}.get(m[1], m[1]), s)
def esc(s): return s.replace("\\", "\\\\").replace("=", "\\=").replace("\r", "\\r").replace("\n", "\\n")

def read_xat(path):
    out = {}
    for line in Path(path).read_text(encoding="utf-8-sig").splitlines():
        if not line.strip() or line.startswith("//"): continue
        m = re.match(r"((?:\\.|[^\\=])*)=(.*)", line)
        if m: out[unesc(m[1])] = unesc(m[2])
    return out

def read_capture(path):
    """XUnity capture file -> {text: None}, or a Utage scenario CSV -> {line text: speaker} (story lines get speaker context)."""
    if Path(path).suffix.lower() != ".csv": return {k: None for k in read_xat(path)}
    out = {}
    with open(path, encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f):
            text = (row.get("Text") or "").strip()
            if not text: continue
            speaker = row.get("Arg1") if row.get("Command") in ("Chara", "Talk", "", None) else None
            out[text.replace("\\n", "\n")] = speaker or None
    return out

def write_xat(path, d):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("".join(f"{esc(k)}={esc(v)}\n" for k, v in sorted(d.items())), encoding="utf-8")

# --- glossary ----------------------------------------------------------------
ENFORCED = {"name", "unit", "yaku", "points", "call"}  # owner rule: romaji only for yaku/points/calls; "term" rows are hints

def load_rows(path=ROOT / "glossary.tsv"):
    return [l.split("\t") for l in path.read_text(encoding="utf-8").splitlines() if l and not l.startswith("#")]

def load_glossary(path=ROOT / "glossary.tsv"):
    rows = [r for r in load_rows(path) if r[0] and r[2] != "ban"]
    return sorted(((r[0], r[1], r[2]) for r in rows), key=lambda r: -len(r[0]))  # longest first

def load_banned(path=ROOT / "glossary.tsv"):
    words = [r[1] for r in load_rows(path) if r[2] == "ban"]
    return re.compile(r"\b(" + "|".join(map(re.escape, words)) + r")\b", re.I) if words else None

def terms_in(src, gloss, min_len=1):
    """Glossary terms in src, longest match wins (ロボ子さん masks ロボ子)."""
    taken, found = [False] * len(src), []
    for ja, en, *_ in gloss:
        if len(ja) < min_len: continue
        whole_word = all(KATA.match(c) for c in ja)  # katakana term inside a longer katakana word (ポンコツ) is not the term
        for m in re.finditer(re.escape(ja), src):
            if whole_word and any(KATA.match(src[i]) for i in (m.start() - 1, m.end()) if 0 <= i < len(src)): continue
            if not any(taken[m.start():m.end()]):
                taken[m.start():m.end()] = [True] * len(ja)
                found.append((ja, en, *_))
    return list(dict.fromkeys(found))

BANNED = None

def problems(src, dst, gloss):
    global BANNED
    if BANNED is None: BANNED = load_banned() or re.compile(r"(?!)")
    p = []
    b = BANNED.search(dst)
    if b: p.append(f"banned romaji '{b[0]}': use plain English")
    if not dst.strip(): p.append("empty")
    if JP.search(dst): p.append("japanese left in output")
    # ponytail: 1-char terms (白 中 子 親 役 ...) are too ambiguous to enforce; they're prompt hints only
    for ja, en, *k in terms_in(src, gloss, min_len=2):
        if k and k[0] not in ENFORCED: continue
        if not any(alt.lower() in dst.lower() for alt in en.split("|")): p.append(f"glossary: {ja} must be '{en}'")
    if sorted(TAG.findall(src)) != sorted(TAG.findall(dst)): p.append("tags/placeholders changed")
    return p

# --- model -------------------------------------------------------------------
SYSTEM = """You translate the Japanese UI and dialogue of "hololive Mahjong" (a riichi mahjong game starring hololive talents) into natural English.
MUST-OBEY rules:
1. Romaji ONLY for yaku names, points and calls, exactly as in the glossary (Riichi, Ron, Tsumo, Pon, Chii, Kan, Tenpai, Ippatsu, Ittsu, Pinfu, Han, Fu, Dora, Mangan, Yakuman ...).
   Everything else is plain English a newcomer understands: winds and dragons (East, North, Red Dragon), suits (Characters, Dots, Bamboo), game length (East-Only Game, East-South Game), player count (3-Player, 4-Player), waits, rules. Never write Tonpuusen, Hanchan, Sanma, Haku, Manzu and similar.
2. Character names use the official English name from the glossary, exactly. Never translate or reinterpret a name.
3. The talents are women: use she/her. Keep each character's playful tone, keep ♪ and ～ flourishes and line breaks where they help.
   Story lines name their speaker: write in that talent's voice and keep signature catchphrases recognisable in romaji (Iroha's "de gozaru", Pekora's "peko", Miko's "nye" ...).
4. UI labels (buttons, tabs, titles) stay short, Title Case, about as long as the Japanese.
5. Keep <tags> and {0} placeholders unchanged. Keep "N" or digits that stand for numbers.
Reply with ONLY a JSON object mapping each input id to its English text. No commentary."""

SPEAKERS = {}  # line text -> speaker (from scenario CSVs)

def ask(batch, gloss, model):
    hints = sorted({t for s in batch.values() for t in terms_in(s, gloss)})
    who = {i: SPEAKERS[s] for i, s in batch.items() if SPEAKERS.get(s)}
    hints = sorted(set(hints) | {t for sp in who.values() for t in terms_in(sp, gloss)})
    def line(ja, en, kind):
        alt = en.replace("|", " (or: ") + (")" if "|" in en else "")
        return f"{ja} = {alt}" + ("" if kind in ENFORCED else "  [plain English; adapt wording]")
    prompt = ("Glossary (ja = en):\n" + "\n".join(line(*h) for h in hints) + "\n\n" if hints else "") \
        + ("Speakers (id: who says it):\n" + "\n".join(f"{i}: {s}" for i, s in who.items()) + "\n\n" if who else "") \
        + "Translate:\n" + json.dumps(batch, ensure_ascii=False, indent=0)
    exe = shutil.which("claude") or "claude"
    r = subprocess.run([exe, "-p", "--model", model, "--tools", "", "--strict-mcp-config",
                        "--no-session-persistence", "--system-prompt", SYSTEM],
                       input=prompt, capture_output=True, text=True, encoding="utf-8", timeout=600)
    m = re.search(r"\{.*\}", r.stdout, re.S)
    if not m: raise RuntimeError(f"no JSON from claude: {r.stdout[:300]} {r.stderr[:300]}")
    return json.loads(m[0])

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("captures", nargs="*")
    ap.add_argument("--model", default="opus")
    ap.add_argument("--batch", type=int, default=40)
    ap.add_argument("--jobs", type=int, default=3, help="parallel claude calls")
    ap.add_argument("--install", help="copy the result into this XUnity Text dir")
    ap.add_argument("--selftest", action="store_true")
    a = ap.parse_args()
    if a.selftest: return selftest()

    gloss = load_glossary()
    done = read_xat(OUT) if OUT.exists() else {}
    kept = set(unesc(l) for l in KEPT.read_text(encoding="utf-8").splitlines()) if KEPT.exists() else set()
    for c in a.captures:  # the plugin lists player-made text (nicknames, comments) in skip.txt beside the captures
        sk = Path(c).with_name("skip.txt")
        if sk.exists(): kept |= {unesc(l) for l in sk.read_text(encoding="utf-8").splitlines() if l}
    caps = {}
    for c in a.captures: caps.update(read_capture(c))
    SPEAKERS.update({k: v for k, v in caps.items() if v})
    todo = sorted({k for k in caps if JP.search(k) and k not in done and k not in kept})
    print(f"{len(done)} done, {len(todo)} to translate")
    batches = [dict((str(i), s) for i, s in enumerate(todo[n:n + a.batch])) for n in range(0, len(todo), a.batch)]
    failed = []
    with cf.ThreadPoolExecutor(a.jobs) as ex:
        for batch, fut in [(b, ex.submit(ask, b, gloss, a.model)) for b in batches]:
            try: res = fut.result()
            except Exception as e:
                failed += [(s, "", f"batch error: {e}") for s in batch.values()]; continue
            for i, src in batch.items():
                dst = str(res.get(i, ""))
                if dst == src: kept.add(src); continue  # names / user content the model chose not to translate
                p = problems(src, dst, gloss)
                if p: failed.append((src, dst, "; ".join(p)))
                else: done[src] = dst
            write_xat(OUT, done)  # save progress per batch
            print(f"  batch ok, {len(done)} done, {len(failed)} failed", flush=True)
    FAILED.parent.mkdir(parents=True, exist_ok=True)
    FAILED.write_text("".join(f"{esc(s)}\t{esc(d)}\t{why}\n" for s, d, why in failed), encoding="utf-8")
    KEPT.write_text("".join(esc(s) + "\n" for s in sorted(kept)), encoding="utf-8")
    if a.install:
        shutil.copy2(OUT, Path(a.install) / OUT.name)
        print(f"installed -> {a.install}")
        # AutoTranslator also loads its capture (OutputFile) as translations, and Passthrough wrote "ja=ja" there:
        # drop every key the pack now translates, or that stale line wins over our English.
        for c in a.captures:
            if Path(c).suffix.lower() == ".csv": continue
            cap = read_xat(c); left = {k: v for k, v in cap.items() if k not in done}
            if len(left) != len(cap): write_xat(Path(c), left); print(f"pruned {len(cap) - len(left)} translated keys from {c}")
    print(f"total {len(done)} translated, {len(failed)} need review ({FAILED})")

def selftest():
    g = load_glossary()
    names = [t[:2] for t in terms_in("ロボ子さんだよ", g)]
    assert ("ロボ子さん", "Robocosan") in names and ("ロボ子", "Roboco") not in names
    assert any("banned" in p for p in problems("東風戦", "Tonpuusen", g)) and problems("東風戦", "East-Only Game", g) == []
    assert problems("三麻", "3-Player", g) == [] and any("banned" in p for p in problems("三麻", "Sanma", g))
    assert problems("中", "Red Dragon", g) == [] and problems("赤井はあと", "Akai Haato", g) == []  # Aka ban must not hit Akai
    assert problems("ロンしてみよう", "Try calling Ron!", g) == []
    assert any("Ron" in p for p in problems("ロンしてみよう", "Try winning!", g))
    assert any("japanese" in p for p in problems("赤井はあと", "Akai はあと", g))
    assert problems("赤井はあと", "Akai is next", g)  # the Google failure must be caught
    assert problems("<b>リーチ</b>", "Riichi", g) == ["tags/placeholders changed"]
    assert problems("ポンコツの名", "known as a klutz", g) == []  # ポン inside ポンコツ
    assert any("Pon" in p for p in problems("ポンする", "call it", g))
    assert problems("・持ち時間：無制限", "・Time Limit: Unlimited", g) == []  # ・ is not Japanese text
    assert problems("和了する", "win", g) == [] and problems("和了する", "Agari", g) != []  # owner: Agari banned
    s = "a=b\\c\nd"; assert unesc(esc(s)) == s
    print("selftest ok")

if __name__ == "__main__":
    sys.exit(main())

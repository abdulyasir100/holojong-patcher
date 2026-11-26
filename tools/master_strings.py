"""Extract every Japanese string from the dumped master-data blob (MasterMemory: one MessagePack table after another,
each LZ4-compressed as ext 99). Read-only.  python -I -X utf8 tools/master_strings.py
Writes source/master/strings.tsv: table_no, field, text (field = map key when records are maps)."""
import re
from pathlib import Path
import lz4.block, msgpack

ROOT = Path(__file__).resolve().parent.parent; M = ROOT / "source/master"
JP = re.compile(r"[ぁ-ヺ㐀-鿿]")

def ext(code, data):
    if code == 99:   # Lz4Block: msgpack int (uncompressed size) + raw LZ4 block
        u = msgpack.Unpacker(raw=False, strict_map_key=False); u.feed(data); n = next(u); off = u.tell()
        return msgpack.unpackb(lz4.block.decompress(data[off:], uncompressed_size=n), raw=False, strict_map_key=False, ext_hook=ext)
    return msgpack.ExtType(code, data)

def walk(o, field, out):
    if isinstance(o, str):
        if JP.search(o): out.append((field, o))
    elif isinstance(o, dict):
        for k, v in o.items(): walk(v, k if isinstance(k, str) else field, out)
    elif isinstance(o, (list, tuple)):
        for i, v in enumerate(o): walk(v, field if field else f"#{i}", out)

def tables():
    data = (M / "master.bin").read_bytes()
    u = msgpack.Unpacker(raw=False, strict_map_key=False, ext_hook=ext, max_buffer_size=len(data) + 1); u.feed(data)
    return list(u)

def main():
  rows, t = [], 0
  for t, table in enumerate(tables()):
    found = []; walk(table, "", found)
    rows += [(t, f, s) for f, s in found]
    if found: print(f"table {t}: {len(table) if hasattr(table, '__len__') else '?'} records, {len(found)} jp strings, e.g. {found[0][1][:40]!r}")
  with open(M / "strings.tsv", "w", encoding="utf-8") as f:
    for r in rows: f.write("\t".join([str(r[0]), r[1], r[2].replace("\n", "\\n").replace("\t", " ")]) + "\n")
  print(t + 1, "tables,", len(rows), "jp strings,", len({r[2] for r in rows}), "unique")

if __name__ == "__main__":
    main()

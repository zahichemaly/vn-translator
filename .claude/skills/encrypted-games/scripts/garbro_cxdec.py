# GARbro's KiriKiri cxdec games (Formats.dat; GARbro: MIT, https://github.com/morkt/GARbro, see THIRD-PARTY-NOTICES.md).
#
# GARbro downloads its database to %LOCALAPPDATA%\mørkt\GARbro\Formats.dat. Control blocks are written as the plugin
# stores them (GARbro keeps them inverted).
#
# Usage:
#   python -I -X utf8 garbro_cxdec.py <Formats.dat> <word> [<word>...]        titles and .exe names containing a word
#   python -I -X utf8 garbro_cxdec.py <Formats.dat> --dump "<title>" <out.json>   one game, for cxdec_search.cs
#   python -I -X utf8 garbro_cxdec.py <Formats.dat> --export src/Vnt.KiriKiri/Xp3/KnownCxdecBlocks.json
#
# --export writes vnt's built-in list: the plain CxEncryption games whose control block GARbro stores itself, because
# their plugin doesn't hold it as it is (Nikuniku). vnt works out the others' keys from their plugin.
import base64
import json
import os
import struct
import sys
import zlib

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "new-game-bringup", "scripts"))
from nrbf import Obj, Reader  # noqa: E402

if len(sys.argv) < 3:
    sys.exit("see the comment at the top for the usage")

raw = open(sys.argv[1], "rb").read()
if raw[:8] != b"GARbroDB":
    sys.exit(f"{sys.argv[1]} isn't GARbro's database")
db_version = struct.unpack_from("<I", raw, 8)[0]
print("database version", hex(db_version))
reader = Reader(zlib.decompress(raw[12:]))
reader.read_all()


def get(v):
    return reader.resolve(v)


pairs = []
for o in reader.objects.values():
    if isinstance(o, Obj) and o.cls.startswith("System.Collections.Generic.KeyValuePair`2[[System.String"):
        f = {k: get(v) for k, v in o.fields.items()}
        if isinstance(f.get("key"), str):
            pairs.append((f["key"], f.get("value")))

# GARbro's map from executable names to game titles.
exe_names = {}
for key, value in pairs:
    if isinstance(value, str) and key.lower().endswith(".exe"):
        exe_names.setdefault(value, []).append(key)


def scheme_of(value):
    """A plain CxEncryption with a stored block, as vnt's JSON fields, or None."""
    if not (isinstance(value, Obj) and value.cls.endswith("KiriKiri.CxEncryption")):
        return None
    fields = {k.split("+")[-1]: get(v) for k, v in value.fields.items()}
    block = fields.get("ControlBlock")
    if not block:
        return None
    return {
        "mask": fields["m_mask"] & 0xFFFFFFFF,
        "offset": fields["m_offset"] & 0xFFFFFFFF,
        "prolog": list(fields["PrologOrder"]),
        "odd": list(fields["OddBranchOrder"]),
        "even": list(fields["EvenBranchOrder"]),
        "block": [(~w) & 0xFFFFFFFF for w in block],
    }


if sys.argv[2] == "--dump":
    title, output = sys.argv[3], sys.argv[4]
    value = next((v for k, v in pairs if k == title), None)
    doc = scheme_of(value)
    if doc is None:
        sys.exit(f"{title} isn't a plain CxEncryption with a stored control block in the database")
    json.dump(doc, open(output, "w"))
    print({k: v for k, v in doc.items() if k != "block"}, "->", output)
elif sys.argv[2] == "--export":
    # Games that share the same keys (one developer's titles) become one entry with all their names.
    output = sys.argv[3]
    by_keys = {}
    for title, value in pairs:
        doc = scheme_of(value)
        if doc is None:
            continue
        block = base64.b64encode(struct.pack("<1024I", *doc["block"])).decode("ascii")
        key = (doc["mask"], doc["offset"], tuple(doc["prolog"]), tuple(doc["odd"]), tuple(doc["even"]), block)
        entry = by_keys.setdefault(key, {
            "games": [],
            "mask": doc["mask"],
            "offset": doc["offset"],
            "prolog": doc["prolog"],
            "odd": doc["odd"],
            "even": doc["even"],
            "controlBlock": block,
        })
        entry["games"].append({"title": title, "exe": sorted(set(exe_names.get(title, [])))})
    schemes = list(by_keys.values())
    for entry in schemes:
        entry["games"].sort(key=lambda g: g["title"])
    schemes.sort(key=lambda s: s["games"][0]["title"])
    document = {
        "source": f"GARbro's game database (Formats.dat, version {db_version:#x}), MIT, https://github.com/morkt/GARbro",
        "note": "Written by .claude/skills/encrypted-games/scripts/garbro_cxdec.py --export; don't edit by hand. "
                "Games whose cxdec control block GARbro stores itself, grouped by keys; controlBlock is base64, as the "
                "plugin would store it.",
        "schemes": schemes,
    }
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        json.dump(document, f, ensure_ascii=False, indent=1)
        f.write("\n")
    games = sum(len(s["games"]) for s in schemes)
    print(f"{len(schemes)} sets of keys for {games} games, {os.path.getsize(output):,} bytes written to {output}")
else:
    words = [w.lower() for w in sys.argv[2:]]
    for key, value in pairs:
        shown = value if isinstance(value, str) else (value.cls.split(".")[-1] if isinstance(value, Obj) else type(value).__name__)
        if any(w in key.lower() or (isinstance(value, str) and w in value.lower()) for w in words):
            print(f"{key!r} -> {shown}")

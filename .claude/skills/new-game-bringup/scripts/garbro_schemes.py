# Writes vnt's list of known Shiina Rio games (src/Vnt.ShiinaRio/Warc/KnownSchemes.json) from GARbro's game
# database, Formats.dat (GARbro: MIT, https://github.com/morkt/GARbro; see THIRD-PARTY-NOTICES.md). Only what vnt
# can't find in a game's own executable is kept: the extra steps of engine 2.49 and later (variant, seed, table and
# sizes) and the decode tables. The pictures and regions vnt reads from the executable are left out.
#
# Formats.dat is "GARbroDB", a 4-byte version, then zlib data holding .NET binary serialization (read by nrbf.py).
# GARbro downloads it to %LOCALAPPDATA%\mørkt\GARbro\Formats.dat.
#
# Usage: python -I -X utf8 garbro_schemes.py <Formats.dat> <output .json>
import base64
import hashlib
import json
import os
import struct
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from nrbf import Obj, Reader  # noqa: E402

# What vnt learned from games that GARbro's database lacks, merged into the matching scheme. Each is checked on the
# game's own files (dev-docs/games/<game>.md). GARbro calls UshimitsuCrypt's seed m_key; KnownSchemes.cs reads both.
FINDINGS = {
    # Libra: GARbro has no decode table for this game; the one 49 of its games share decodes all 51 flagged
    # scripts of LIBRAES_T.WAR.
    "Libra of the Vampire Princess": {"decodeTableOf": "Bloody Rondo"},
}

source, output = sys.argv[1], sys.argv[2]
raw = open(source, "rb").read()
if raw[:8] != b"GARbroDB":
    raise SystemExit(f"{source} isn't GARbro's database")
db_version = struct.unpack_from("<I", raw, 8)[0]
reader = Reader(zlib.decompress(raw[12:]))
reader.read_all()


def get(v):
    return reader.resolve(v)


def fields(obj):
    """An object's fields by plain name: backing fields and base-class prefixes removed, the most derived kept."""
    out = {}
    for k, v in obj.fields.items():
        name = k.split("+")[-1].replace("<", "").replace(">k__BackingField", "")
        out.setdefault(name, get(v))
    return out


# GARbro's map from executable names to game titles: string pairs whose key is an .exe name.
exe_names = {}
for o in reader.objects.values():
    if isinstance(o, Obj) and o.cls.startswith("System.Collections.Generic.KeyValuePair`2[[System.String"):
        f = {k: get(v) for k, v in o.fields.items()}
        key, value = f.get("key"), f.get("value")
        if isinstance(key, str) and isinstance(value, str) and key.lower().endswith(".exe"):
            exe_names.setdefault(value, []).append(key)

tables = {}


def table_id(data):
    tid = hashlib.sha1(data).hexdigest()[:12]
    tables[tid] = base64.b64encode(data).decode("ascii")
    return tid


schemes = []
for o in reader.objects.values():
    if not (isinstance(o, Obj) and o.cls.endswith("ShiinaRio.EncryptionScheme")):
        continue
    f = fields(o)
    decode = f.get("DecodeBin")
    extra = f.get("ExtraCrypt")
    if not isinstance(decode, (bytes, bytearray)) and not isinstance(extra, Obj):
        continue
    entry = {
        "title": f.get("Name"),
        "version": f.get("Version"),
        "helper": [w & 0xFFFFFFFF for w in (f.get("HelperKey") or [])],
        "exe": sorted(set(exe_names.get(f.get("Name"), []))),
    }
    if isinstance(decode, (bytes, bytearray)):
        entry["decodeTable"] = table_id(bytes(decode))
    if isinstance(extra, Obj):
        fe = fields(extra)
        step = {"variant": extra.cls.split(".")[-1]}
        for name, value in sorted(fe.items()):
            # The variant's own table (a picture) is called DecodeTable in GARbro; "table" keeps it apart from the
            # game's decode table.
            key = "table" if name == "DecodeTable" else name[0].lower() + name[1:]
            if isinstance(value, (bytes, bytearray)):
                step[key] = table_id(bytes(value))
            elif isinstance(value, bool):
                step[key] = value
            elif isinstance(value, int):
                step[key] = value & 0xFFFFFFFF
        entry["extra"] = step
    schemes.append(entry)

by_title = {s["title"]: s for s in schemes}
for title, finding in FINDINGS.items():
    scheme = by_title[title]
    if "decodeTableOf" in finding and "decodeTable" not in scheme:
        scheme["decodeTable"] = by_title[finding["decodeTableOf"]]["decodeTable"]
        scheme["decodeTableFrom"] = "vnt"

schemes.sort(key=lambda s: (s["title"] or "", s["version"] or 0))
document = {
    "source": f"GARbro's game database (Formats.dat, version {db_version:#x}), MIT, https://github.com/morkt/GARbro",
    "note": "Written by .claude/skills/new-game-bringup/scripts/garbro_schemes.py; don't edit by hand.",
    "schemes": schemes,
    "tables": dict(sorted(tables.items())),
}
with open(output, "w", encoding="utf-8", newline="\n") as f:
    json.dump(document, f, ensure_ascii=False, indent=1)
    f.write("\n")
with_extra = [s for s in schemes if "extra" in s]
print(f"{len(schemes)} schemes ({len(with_extra)} with extra steps), {len(tables)} tables, "
      f"{os.path.getsize(output):,} bytes written to {output}")

"""
Read-only check of a KiriKiri XP3 archive: is it encrypted, do extracted files match it, and does the encryption
fit the cxdec pattern that vnt's patch key relies on.

Usage:
  python -I xp3_check.py <archive.xp3> [<extracted folder>] [--sample N]

  <archive.xp3>        for example the game's data.xp3
  <extracted folder>   files another tool extracted from it, laid out by their paths in the archive

Reports:
  - the index: header version, entries, flags, extra chunks, the decoy entry
  - a sample of entries checked against their Adler-32 (the index stores the checksum of the decrypted file),
    which tells plain archives from encrypted ones
  - with a folder: per top-level folder, how many files match their archive entry (path, size, Adler-32), differ,
    or aren't in the archive; script files in the archive without an extracted copy
  - for an encrypted archive with matching files: whether every encrypted-XOR-plain key stream is "one constant
    byte per part of the file, plus at most two single bytes per part below 64 KiB" (cxdec), and the largest
    originals vnt can use as the patch key's donor
"""
import collections
import os
import struct
import sys
import zlib

sys.stdout.reconfigure(encoding="utf-8")

MAGIC = b"XP3\r\n \n\x1a\x8bg\x01"
SCRIPT_EXTENSIONS = {".scn", ".ks", ".tjs", ".txt", ".csv", ".func"}


def read_index(f):
    f.seek(0)
    if f.read(11) != MAGIC:
        raise ValueError("not an XP3 archive")
    offset = struct.unpack("<Q", f.read(8))[0]
    header = 1
    if offset == 0x17:
        header = 2
        f.seek(0x17 + 9)
        offset = struct.unpack("<Q", f.read(8))[0]
    f.seek(offset)
    method = f.read(1)[0]
    if method & 7 == 1:
        packed, _ = struct.unpack("<QQ", f.read(16))
        return header, True, zlib.decompress(f.read(packed))
    size = struct.unpack("<Q", f.read(8))[0]
    return header, False, f.read(size)


def chunks(data):
    pos = 0
    while pos + 12 <= len(data):
        tag = data[pos:pos + 4].decode("latin-1")
        size = struct.unpack_from("<Q", data, pos + 4)[0]
        yield tag, data[pos + 12:pos + 12 + size]
        pos += 12 + size


def entries(index):
    for tag, body in chunks(index):
        if tag != "File":
            continue
        entry = {"segments": [], "extra": []}
        for sub, b in chunks(body):
            if sub == "info":
                flags, size, packed, name_length = struct.unpack_from("<IQQH", b, 0)
                entry.update(flags=flags, size=size, name=b[22:22 + name_length * 2].decode("utf-16-le", "replace"))
            elif sub == "segm":
                entry["segments"] = [struct.unpack_from("<IQQQ", b, i) for i in range(0, len(b), 28)]
            elif sub == "adlr":
                entry["adler"] = struct.unpack_from("<I", b, 0)[0]
            else:
                entry["extra"].append(sub)
        yield entry


def stored_bytes(f, entry):
    """The file's bytes after decompression: for an encrypted archive, the encrypted contents."""
    out = bytearray()
    for flags, offset, _, packed in entry["segments"]:
        f.seek(offset)
        raw = f.read(packed)
        out += zlib.decompress(raw) if flags & 7 == 1 else raw
    return bytes(out)


def adler(data):
    return zlib.adler32(data) & 0xFFFFFFFF


def fits_cxdec(key_stream):
    """Whether the key stream is one constant byte per part, plus at most two single bytes per part below 64 KiB."""
    if not key_stream:
        return True, 0
    candidates = {0, len(key_stream)}
    candidates.update(i for i in range(1, len(key_stream)) if key_stream[i] != key_stream[i - 1])
    if len(candidates) > 64:
        return False, None
    for split in sorted(candidates):
        parts = [(0, key_stream[:split]), (split, key_stream[split:])]
        outliers = []
        for start, part in parts:
            if part:
                common = collections.Counter(part).most_common(1)[0][0]
                outliers += [start + i for i, b in enumerate(part) if b != common]
        if len(outliers) <= 4 and all(p < 65536 for p in outliers):
            return True, split
    return False, None


def main(archive, folder, sample):
    with open(archive, "rb") as f:
        header, compressed, index = read_index(f)
        files = list(entries(index))
        decoys = [e for e in files if e.get("name", "").startswith("$$$")]
        real = [e for e in files if e not in decoys and e.get("size", 0) > 0]
        print(f"{os.path.basename(archive)}: header v{header}, {'compressed' if compressed else 'raw'} index, "
              f"{len(files):,} entries ({len(decoys)} decoy)")
        print(f"  flags: {dict(collections.Counter(hex(e.get('flags', 0)) for e in files))}; "
              f"extra chunks: {dict(collections.Counter(t for e in files for t in e['extra']))}")
        print(f"  extensions: {dict(collections.Counter(os.path.splitext(e['name'])[1].lower() for e in real).most_common(12))}")

        picks = sorted(real, key=lambda e: e["size"])[: sample // 2] + sorted(real, key=lambda e: -e["size"])[: sample - sample // 2]
        failed = 0
        for e in picks:
            try:
                if adler(stored_bytes(f, e)) != e.get("adler"):
                    failed += 1
            except zlib.error:
                failed += 1
        verdict = "encrypted" if failed * 2 > len(picks) else "not encrypted" if failed == 0 else "partly unreadable"
        print(f"  checksum sample: {failed} of {len(picks)} failed -> {verdict}")

        if folder is None:
            return
        by_path = {e["name"].replace("\\", "/").lower(): e for e in real}
        stats = collections.Counter()
        matched = []
        for root, _, names in os.walk(folder):
            for name in names:
                full = os.path.join(root, name)
                rel = os.path.relpath(full, folder).replace("\\", "/")
                top = rel.split("/")[0] if "/" in rel else "(root)"
                e = by_path.get(rel.lower())
                if e is None:
                    stats[(top, "not in the archive")] += 1
                    continue
                data = open(full, "rb").read()
                if len(data) == e["size"] and adler(data) == e.get("adler"):
                    stats[(top, "matches")] += 1
                    matched.append((e, full))
                else:
                    stats[(top, "DIFFERS")] += 1
        print(f"extracted folder {folder}:")
        for (top, state), count in sorted(stats.items()):
            print(f"  {top:<20} {state:<20} {count:,}")
        extracted = {e["name"].lower() for e, _ in matched}
        missing = [e["name"] for e in real if os.path.splitext(e["name"])[1].lower() in SCRIPT_EXTENSIONS
                   and e["name"].lower() not in extracted]
        print(f"  script files in the archive without a matching extracted copy: {len(missing)} {missing[:10]}")

        if verdict != "encrypted" or not matched:
            return
        fit = misfit = 0
        examples = []
        for e, full in matched:
            if e["size"] > 8 * 1024 * 1024:
                continue
            plain = open(full, "rb").read()
            encrypted = stored_bytes(f, e)
            ok, _ = fits_cxdec(bytes(a ^ b for a, b in zip(encrypted, plain)))
            if ok:
                fit += 1
            else:
                misfit += 1
                examples.append(e["name"])
        print(f"cxdec pattern: {fit:,} files fit, {misfit:,} don't" + (f" (e.g. {examples[:5]})" if examples else ""))
        donors = sorted(matched, key=lambda m: -m[0]["size"])[:5]
        print("largest originals (patch-key donors): "
              + ", ".join(f"{e['name']} ({e['size']:,} bytes, hash {e['adler']:#010x})" for e, _ in donors))


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    sample_size = 40
    if "--sample" in sys.argv:
        sample_size = int(sys.argv[sys.argv.index("--sample") + 1])
        args = [a for a in args if a != str(sample_size)]
    if not 1 <= len(args) <= 2:
        print(__doc__)
        sys.exit(2)
    main(args[0], args[1] if len(args) == 2 else None, sample_size)

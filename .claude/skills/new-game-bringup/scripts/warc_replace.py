# Probe: a copy of a WARC 1.7 archive (Shiina Rio) with one entry replaced, stored without encryption.
# For in-game checks before vnt can write WARC archives (dev-docs/PHASE-8-SHIINA-RIO.md, milestone 8.0).
#
# The copy keeps the original's data block byte for byte, appends the new entry after it, and writes a new index
# encrypted with the engine's built-in key. Only the replaced entry's row changes (offset, sizes, flags), so
# leftover rows and every other entry stay exactly as they were.
#
# Usage: python -I -X utf8 warc_replace.py <original.WAR> <output.WAR> <ENTRY NAME> <new file> [--zlib]
#   default: stored raw (flags 0x00000002); --zlib: YPK without the KMKM mask (flags 0x00000003)
import os
import struct
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from warc_index import NAME_SIZE, encrypt_index, read_index, read_index_plain  # noqa: E402

TAGS = {0x314859: "YH1", 0x4B5059: "YPK", 0x5A4C59: "YLZ"}


def tag_of(stored):
    sig, usize = struct.unpack_from("<II", stored, 0)
    return (sig ^ ((usize ^ 0x82AD82) & 0xFFFFFF)) & 0xFFFFFF


def build_entry(plain, use_zlib):
    if use_zlib:
        tag = (0x4B5059 ^ ((len(plain) ^ 0x82AD82) & 0xFFFFFF)) & 0xFFFFFF  # byte 3 = 0: no KMKM mask
        return struct.pack("<II", tag, len(plain)) + zlib.compress(plain, 9), 0x00000003
    if len(plain) >= 8 and tag_of(plain) in TAGS:
        raise SystemExit("The new file's first 8 bytes look like a compression tag; it can't be stored raw.")
    return plain, 0x00000002


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    use_zlib = "--zlib" in sys.argv
    original, output, entry_name, new_file = args
    version, off, size, raw, plain = read_index_plain(original)
    if version != 170:
        raise SystemExit(f"Only WARC 1.7 is handled; this is {version}.")

    # The encryptor must give back the original index from its own decrypted bytes.
    if encrypt_index(plain, off, version) != raw:
        raise SystemExit("Re-encrypting the original index doesn't reproduce it; the cipher is wrong.")

    head8 = plain[:8]
    rows = bytearray(zlib.decompressobj().decompress(plain[8:]))
    step = NAME_SIZE + 0x18
    wanted = entry_name.upper().encode("cp932")
    target = None
    for p in range(0, len(rows) - step + 1, step):
        if rows[p : p + NAME_SIZE].split(b"\0", 1)[0].upper() == wanted:
            target = p
            break
    if target is None:
        raise SystemExit(f"{entry_name} isn't in {original}.")

    new_plain = open(new_file, "rb").read()
    stored, flags = build_entry(new_plain, use_zlib)
    with open(original, "rb") as f:
        head = f.read(12)
        body = f.read(off - 12)  # every entry, leftovers included, byte for byte
    entry_offset = off
    index_offset = entry_offset + len(stored)
    o, s, u, t, fl = struct.unpack_from("<IIIqI", rows, target + NAME_SIZE)
    struct.pack_into("<IIIqI", rows, target + NAME_SIZE, entry_offset, len(stored), len(new_plain), t, flags)
    index_plain = head8 + zlib.compress(bytes(rows), 9)
    index_bytes = encrypt_index(index_plain, index_offset, version)

    with open(output, "wb") as f:
        f.write(head[:8] + struct.pack("<I", index_offset ^ 0xF182AD82))
        f.write(body)
        f.write(stored)
        f.write(index_bytes)

    # Read the copy back: the same rows, apart from the replaced one.
    before = read_index(original)[4]
    after = read_index(output)[4]
    changed = [i for i, (x, y) in enumerate(zip(before, after)) if x != y]
    if len(before) != len(after) or len(changed) != 1:
        raise SystemExit(f"The copy's index differs in {len(changed)} rows instead of 1.")
    with open(output, "rb") as f:
        f.seek(entry_offset)
        if f.read(len(stored)) != stored:
            raise SystemExit("The new entry didn't land where its row says.")
    print(f"{output}: {entry_name} replaced ({len(new_plain)} bytes, flags 0x{flags:08X}, "
          f"was 0x{fl:08X}); {len(after)} rows, index at 0x{index_offset:X}")


if __name__ == "__main__":
    main()

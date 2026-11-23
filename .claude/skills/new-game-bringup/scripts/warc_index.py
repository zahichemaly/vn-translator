# Probe: list the entries of a WARC 1.7 archive (Shiina Rio), using only the public key string.
# Usage: python -I -X utf8 warc_index.py <file.WAR> [more.WAR ...]
import math
import struct
import sys
import zlib

KEY = b"Crypt Type 20011002 - Copyright(C) 2000 Y.Yamada/STUDIO " + bytes([0x82, 0xE6, 0x82, 0xB5, 0x82, 0xAD, 0x82, 0xF1])
NAME_SIZE = 0x20
MAX_INDEX = (NAME_SIZE + 0x18) * 16384
VERSION = 170
M32 = 0xFFFFFFFF


class Rng:
    def __init__(self, seed):
        self.v = seed & M32

    def next(self):
        self.v = (1566083941 * self.v + 1) & M32
        return self.v


def helper1(a):
    if a < 0:
        return -helper1(-a)
    if a < 18.0:
        v0 = a
        v1 = a
        v2 = -(a * a)
        j = 3
        while j < 1000:
            v1 *= v2 / (j * (j - 1))
            v0 += v1 / j
            if v0 == v2:
                break
            j += 2
        return v0
    flags = 0
    v0_l = 0.0
    v1 = 0.0
    div = 1 / a
    v1_h = 2.0
    v0_h = 2.0
    v1_l = 0.0
    v0 = 0.0
    i = 0
    while True:
        v0 += div
        i += 1
        div *= i / a
        if v0 < v0_h:
            v0_h = v0
        else:
            flags |= 1
        v1 += div
        i += 1
        div *= i / a
        if v1 < v1_h:
            v1_h = v1
        else:
            flags |= 2
        v0 -= div
        i += 1
        div *= i / a
        if v0 > v0_l:
            v0_l = v0
        else:
            flags |= 4
        v1 -= div
        i += 1
        div *= i / a
        if v1 > v1_l:
            v1_l = v1
        else:
            flags |= 8
        if flags == 0xF:
            break
    return ((math.pi - math.cos(a) * (v0_l + v0_h)) - (math.sin(a) * (v1_l + v1_h))) / 2.0


def helper2(rng, a):
    if a > 1.0:
        v0 = math.sqrt(a * 2 - 1)
        while True:
            v1 = 1 - rng.next() / 4294967296.0
            v2 = 2.0 * rng.next() / 4294967296.0 - 1.0
            if v1 * v1 + v2 * v2 > 1.0:
                continue
            v2 /= v1
            v3 = v2 * v0 + a - 1.0
            if v3 <= 0:
                continue
            v1 = (a - 1.0) * math.log(v3 / (a - 1.0)) - v2 * v0
            if v1 < -50.0:
                continue
            if rng.next() / 4294967296.0 <= math.exp(v1) * (v2 * v2 + 1.0):
                break
    else:
        v0 = math.exp(1.0) / (a + math.exp(1.0))
        while True:
            v1 = rng.next() / 4294967296.0
            v2 = rng.next() / 4294967296.0
            if v1 < v0:
                v3 = math.pow(v2, 1.0 / a)
                v1 = math.exp(-v3)
            else:
                v3 = 1.0 - math.log(v2)
                v1 = math.pow(v3, a - 1.0)
            if not (rng.next() / 4294967296.0 >= v1):
                break
    return int(v3 * 256.0) & M32


def sbyte(x):
    x &= 0xFF
    return x - 256 if x >= 128 else x


def key_cipher(data, encrypt=False):
    # The cipher keyed by the built-in string, over the first 1 KB. For the index the length equals MAX_INDEX, so
    # there is no image factor (fac = 0). Bytes 0 and 1 are never changed, so both directions see the same a and b.
    length = len(data)
    eff = min(length, 1024)
    rng = Rng(length)
    a = sbyte(data[0]) ^ sbyte(length)
    b = sbyte(data[1]) ^ sbyte(length // 2)
    rng.v ^= int(helper1(a) * 100000000.0) & M32
    token = 0.0
    if a | b:
        token = math.acos(a / math.sqrt(a * a + b * b))
        token = token / math.pi * 180.0
    if b < 0:
        token = 360.0 - token
    x = (0 + (helper2(rng, token) & 0xFF)) % len(KEY)
    n = 0
    for i in range(2, eff):
        if encrypt:
            k = KEY[n] ^ KEY[x]
            d = data[i]
            x = d % len(KEY)
            d ^= k
            d = ((d << 1) | (d >> 7)) & 0xFF
            d ^= int(rng.next() / 16777216.0) & 0xFF
        else:
            d = data[i]
            d ^= int(rng.next() / 16777216.0) & 0xFF
            d = ((d >> 1) | (d << 7)) & 0xFF
            d ^= KEY[n] ^ KEY[x]
            x = d % len(KEY)
        n += 1
        data[i] = d
        if n >= len(KEY):
            n = 0


def decrypt_index(data):
    key_cipher(data, encrypt=False)


def xor_index(buf, off, version):
    # XOR every 32-bit word with the index offset and, from WARC 1.7, every byte with the inverted version.
    words = struct.unpack_from("<%dI" % (len(buf) // 4), buf)
    out = bytearray(struct.pack("<%dI" % len(words), *[w ^ off for w in words]))
    if version >= 170:
        key = (~version) & 0xFF
        for i in range(len(out)):
            out[i] ^= key
    return out


def encrypt_index(plain, off, version):
    # The bytes to write at `off`: the inverse of read_index_plain.
    buf = bytearray(MAX_INDEX)
    buf[: len(plain)] = plain
    buf = xor_index(buf, off, version)
    key_cipher(buf, encrypt=True)
    return bytes(buf[: len(plain)])


def read_index_plain(path):
    # The decrypted index block: 8 header bytes, then the zlib-compressed rows. Also the raw bytes as stored.
    with open(path, "rb") as f:
        head = f.read(12)
        if head[:7] != b"WARC 1.":
            raise ValueError("not WARC")
        version = 100 + (head[7] - 0x30) * 10
        off = struct.unpack_from("<I", head, 8)[0] ^ 0xF182AD82
        f.seek(0, 2)
        size = f.tell()
        f.seek(off)
        raw = f.read(min(MAX_INDEX, size - off))
    buf = bytearray(MAX_INDEX)
    buf[: len(raw)] = raw
    decrypt_index(buf)
    out = xor_index(buf, off, version)
    return version, off, size, raw, bytes(out[: len(raw)])


def read_index(path):
    version, off, size, raw, out = read_index_plain(path)
    head8 = bytes(out[:8])
    index = zlib.decompressobj().decompress(bytes(out[8:]))
    entries = []
    step = NAME_SIZE + 0x18
    for p in range(0, len(index) - step + 1, step):
        name = index[p : p + NAME_SIZE].split(b"\0", 1)[0].decode("cp932", "replace")
        o, s, u, t, fl = struct.unpack_from("<IIIqI", index, p + NAME_SIZE)
        entries.append((name, o, s, u, t, fl))
    return version, off, size, head8, entries


if __name__ == "__main__":
    for path in sys.argv[1:]:
        version, off, size, head8, entries = read_index(path)
        flags = {}
        exts = {}
        for e in entries:
            flags[e[5]] = flags.get(e[5], 0) + 1
            ext = e[0].rsplit(".", 1)[-1].lower() if "." in e[0] else ""
            exts[ext] = exts.get(ext, 0) + 1
        print(f"{path}: WARC {version}, index at 0x{off:X} of 0x{size:X}, head8 {head8.hex()}, {len(entries)} entries")
        print("  flags:", {hex(k): v for k, v in flags.items()})
        print("  extensions:", exts)
        for e in entries[:8]:
            print(f"  {e[0]!r} off=0x{e[1]:X} size={e[2]} unpacked={e[3]} flags=0x{e[5]:08X}")

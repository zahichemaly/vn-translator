# Probe: KAGEX .pimg layered pictures, read on their own, independent of vnt's code.
# Usage:
#   python -I -X utf8 pimg_survey.py survey <folder>              layers, groups, pictures and their TLG kinds per .pimg
#   python -I -X utf8 pimg_survey.py hashes <folder>              every picture's name, size and SHA-256 (of its RGBA)
#   python -I -X utf8 pimg_survey.py png <file.pimg> <out>        writes the pictures as PNG files to look at
#   python -I -X utf8 pimg_survey.py compare <raw> <originals>    checks vnt's PNGs (store/originals) against this probe's decoding
#   python -I -X utf8 pimg_survey.py kinds <folder>               counts TLG kinds, channels, stored and LZSS planes, MDF files
#
# <folder>: .pimg files anywhere under it, such as a project's raw/ after `vnt unpack`. Decoding is slow in Python:
# Tsukikage's 299 pictures (22 million pixels) take a few minutes.
#
# Layout (dev-docs/games/tsukikage.md, "Menu pictures"): a PSB file whose root has width, height, a "layers" list and
# one key "<layer_id>.tlg" per layer with a picture, a resource holding a TLG5 picture. A layer has layer_id (-1 when
# it has no picture), name, group_layer_id (the layer_id of a group: layer_type 2), left, top, width, height, opacity,
# visible, and same_image when it shows another layer's picture. Pictures are named like vnt names them
# (PimgImage.Pictures in src/Vnt.KiriKiri/Pimg/PimgImage.cs; keep them in sync): the group names and the layer's,
# joined by "/", with characters Windows doesn't allow as "_", and " (<layer_id>)" after names that would repeat.
#
# TLG5: "TLG5.0\0raw\x1a", channels (3 or 4), width, height, rows per block, one size per block; then per block and
# channel (blue, green, red, alpha) a mark (0: compressed), a size and the data. LZSS: a flag byte before every 8
# items (lowest bit first; 1 = copy: 12-bit window position, 4-bit length - 3, 15 meaning 18 + the next byte), with a
# 4 KiB window that starts as zeros and runs on through every plane. Each value is a difference from the pixel to the
# left, then from the pixel above; blue and red also less green.
#
# The PSB reader is its own too (not the .scn probe's), so this file runs alone.
import glob
import hashlib
import os
import struct
import sys
import zlib
from itertools import accumulate
from operator import add

sys.stdout.reconfigure(encoding="utf-8")

TLG0 = b"TLG0.0\0sds\x1a"
TLG5 = b"TLG5.0\0raw\x1a"
DEVICES = {"CON", "PRN", "AUX", "NUL"} | {f"COM{i}" for i in range(1, 10)} | {f"LPT{i}" for i in range(1, 10)}


def _uint(d, p, n):
    return int.from_bytes(d[p:p + n], "little")


def _uarray(d, p):
    cw = d[p] - 0x0C
    count = _uint(d, p + 1, cw)
    p += 1 + cw
    iw = d[p] - 0x0C
    p += 1
    return [_uint(d, p + i * iw, iw) for i in range(count)], p + count * iw


def read_psb(path):
    """(root, resources) of a .pimg: the value tree (resources as ("resource", index)), and each resource's bytes."""
    d = open(path, "rb").read()
    if d[:4] == b"mdf\0":
        d = zlib.decompress(d[8:])
    assert d[:4] == b"PSB\0", path
    _, o_names, o_strings, o_string_data, o_res_offsets, o_res_lengths, o_res_data, o_root = struct.unpack_from("<8I", d, 8)
    offsets, p = _uarray(d, o_names)
    tree, p = _uarray(d, p)
    tails, _ = _uarray(d, p)
    names = []
    for tail in tails:
        node, chars = tree[tail], []
        while node != 0:
            parent = tree[node]
            chars.append(node - offsets[parent])
            node = parent
        names.append(bytes(reversed(chars)).decode("utf-8"))
    string_offsets, _ = _uarray(d, o_strings)

    def value(p):
        t = d[p]
        if t == 1:
            return None
        if t in (2, 3):
            return t == 3
        if 4 <= t <= 12:
            return int.from_bytes(d[p + 1:p + 1 + t - 4], "little", signed=True) if t > 4 else 0
        if 0x0D <= t <= 0x14:
            return _uarray(d, p)[0]
        if 0x15 <= t <= 0x18:
            start = o_string_data + string_offsets[_uint(d, p + 1, t - 0x14)]
            return d[start:d.index(b"\0", start)].decode("utf-8")
        if 0x19 <= t <= 0x1C:
            return ("resource", _uint(d, p + 1, t - 0x18))
        if t == 0x1D:
            return 0.0
        if t == 0x1E:
            return struct.unpack_from("<f", d, p + 1)[0]
        if t == 0x1F:
            return struct.unpack_from("<d", d, p + 1)[0]
        if t == 0x20:
            items, base = _uarray(d, p + 1)
            return [value(base + x) for x in items]
        if t == 0x21:
            keys, p2 = _uarray(d, p + 1)
            items, base = _uarray(d, p2)
            return {names[k]: value(base + x) for k, x in zip(keys, items)}
        raise ValueError(f"unknown PSB type {t:#x} at {p}")

    res_offsets, _ = _uarray(d, o_res_offsets)
    res_lengths, _ = _uarray(d, o_res_lengths)
    return value(o_root), [d[o_res_data + o:o_res_data + o + n] for o, n in zip(res_offsets, res_lengths)]


def safe(name):
    s = "".join("_" if ord(c) < 32 or c in '<>:"|?*/\\' else c for c in name).strip()
    if len(s) > 64:
        s = s[:63 if 0xD800 <= ord(s[63]) <= 0xDBFF else 64].rstrip()
    if s in ("", ".", ".."):
        return "_"
    if s.endswith("."):
        s = s[:-1] + "_"
    return "_" + s if s.split(".")[0].rstrip().upper() in DEVICES else s


def pictures(root):
    """[(name, key, layer)] for each picture, in the order of the layers list; layer is None for a key no layer uses."""
    layers = [l for l in root["layers"] if isinstance(l, dict)]
    by_id = {}
    for l in layers:
        if isinstance(l.get("layer_id"), int) and l["layer_id"] >= 0:
            by_id.setdefault(l["layer_id"], l)
    keys = {k[:-4]: k for k, v in root.items() if k.lower().endswith(".tlg") and isinstance(v, tuple) and v[0] == "resource"}
    found = []
    for l in layers:
        lid = l.get("layer_id")
        if l.get("layer_type") == 2 or not isinstance(lid, int) or lid < 0 or str(lid) not in keys:
            continue
        path, seen, cur = [l.get("name", "")], set(), l
        while isinstance(cur.get("group_layer_id"), int) and cur["group_layer_id"] not in seen and cur["group_layer_id"] in by_id:
            seen.add(cur["group_layer_id"])
            cur = by_id[cur["group_layer_id"]]
            path.insert(0, cur.get("name", ""))
        found.append(("/".join(safe(p) for p in path), keys.pop(str(lid)), l, str(lid)))
    for k in sorted(keys):
        found.append((safe(k), keys[k], None, k))
    counts = {}
    for name, _, _, _ in found:
        counts[name.lower()] = counts.get(name.lower(), 0) + 1
    named, used = [], set()
    for name, key, layer, lid in found:
        if counts[name.lower()] > 1:
            name = f"{name} ({lid})"
        unique, n = name, 2
        while unique.lower() in used:
            unique, n = f"{name} ~{n}", n + 1
        used.add(unique.lower())
        named.append((unique, key, layer))
    return named


def unslide(src, out):
    """Appends the decompressed plane to out, which holds the window's starting zeros and every plane before."""
    i, n = 0, len(src)
    while i < n:
        flags = src[i]
        i += 1
        for bit in range(8):
            if i >= n:
                break
            if flags >> bit & 1:
                b0, b1 = src[i], src[i + 1]
                i += 2
                pos, length = b0 | (b1 & 0x0F) << 8, (b1 >> 4) + 3
                if length == 18:
                    length += src[i]
                    i += 1
                p = len(out)
                q = p - ((p - pos) % 4096 or 4096)
                if p - q >= length:
                    out += out[q:q + length]
                else:
                    pattern = out[q:p]
                    out += (pattern * (length // len(pattern) + 1))[:length]
            else:
                out.append(src[i])
                i += 1


def tlg(data):
    """(width, height, RGBA) of a TLG5 picture, or of one in a TLG0 wrapper."""
    if data[:11] == TLG0:
        data = data[15:15 + struct.unpack_from("<I", data, 11)[0]]
    if data[:11] != TLG5:
        raise ValueError(f"not a TLG5 picture: {bytes(data[:11])!r}")
    colors = data[11]
    w, h, bh = struct.unpack_from("<3I", data, 12)
    pos = 24 + ((h - 1) // bh + 1) * 4
    stream = bytearray(4096)
    rgba = bytearray(w * h * 4)
    acc = lambda a, b: (a + b) & 255  # noqa: E731
    above = bytes(w * 4)
    for top in range(0, h, bh):
        rows = min(bh, h - top)
        planes = []
        for _ in range(colors):
            mark = data[pos]
            size = struct.unpack_from("<I", data, pos + 1)[0]
            chunk = data[pos + 5:pos + 5 + size]
            pos += 5 + size
            if mark:
                planes.append(bytes(chunk))
            else:
                start = len(stream)
                unslide(chunk, stream)
                planes.append(bytes(stream[start:]))
                assert len(planes[-1]) == rows * w, "a plane has the wrong size"
        for row in range(rows):
            o = row * w
            b, g, r = planes[0][o:o + w], planes[1][o:o + w], planes[2][o:o + w]
            sb = list(accumulate(map(add, b, g), acc, initial=0))[1:]
            sg = list(accumulate(g, acc, initial=0))[1:]
            sr = list(accumulate(map(add, r, g), acc, initial=0))[1:]
            line = bytearray(w * 4)
            line[0::4] = bytes(map(acc, sr, above[0::4]))
            line[1::4] = bytes(map(acc, sg, above[1::4]))
            line[2::4] = bytes(map(acc, sb, above[2::4]))
            if colors == 4:
                sa = list(accumulate(planes[3][o:o + w], acc, initial=0))[1:]
                line[3::4] = bytes(map(acc, sa, above[3::4]))
            else:
                line[3::4] = b"\xff" * w
            y = top + row
            rgba[y * w * 4:(y + 1) * w * 4] = line
            above = line
    return w, h, rgba


def pimg_files(folder):
    return sorted(glob.glob(os.path.join(folder, "**", "*.pimg"), recursive=True), key=str.lower)


def survey(folder):
    total = 0
    for path in pimg_files(folder):
        root, resources = read_psb(path)
        layers = [l for l in root["layers"] if isinstance(l, dict)]
        named = pictures(root)
        kinds = {}
        for _, key, _ in named:
            kind = bytes(resources[root[key][1]][:11]).replace(b"\0", b".").replace(b"\x1a", b"~").decode("latin-1")
            kinds[kind] = kinds.get(kind, 0) + 1
        groups = sum(1 for l in layers if l.get("layer_type") == 2)
        empty = sum(1 for l in layers if l.get("layer_type") != 2 and l.get("layer_id") == -1)
        same = sum(1 for l in layers if "same_image" in l)
        print(f"{os.path.relpath(path, folder)}: {root.get('width')}x{root.get('height')}, {len(layers)} layers "
              f"({groups} groups, {empty} without a picture, {same} showing another's), {len(named)} pictures, "
              f"{len(resources)} resources, {kinds}")
        for name, key, layer in named:
            where = f"@{layer['left']},{layer['top']} {layer['width']}x{layer['height']}" if layer else "(no layer)"
            print(f"    {name}  {key} {where}")
        total += len(named)
    print(f"{total} pictures")


def hashes(folder):
    for path in pimg_files(folder):
        root, resources = read_psb(path)
        for name, key, _ in pictures(root):
            w, h, rgba = tlg(resources[root[key][1]])
            print(f"{os.path.relpath(path, folder)}/{name}  {w}x{h}  {hashlib.sha256(rgba).hexdigest()[:16]}")


def write_png(path, w, h, rgba):
    raw = b"".join(b"\0" + bytes(rgba[y * w * 4:(y + 1) * w * 4]) for y in range(h))

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def png(path, out):
    root, resources = read_psb(path)
    for name, key, _ in pictures(root):
        w, h, rgba = tlg(resources[root[key][1]])
        write_png(os.path.join(out, *name.split("/")) + ".png", w, h, rgba)


def read_png(path):
    """RGBA of an 8-bit RGBA PNG without interlacing, as vnt writes them."""
    data = open(path, "rb").read()
    at, idat = 8, b""
    while at < len(data):
        length, kind = struct.unpack_from(">I4s", data, at)
        body = data[at + 8:at + 8 + length]
        if kind == b"IHDR":
            w, h, depth, ctype, _, _, interlace = struct.unpack(">IIBBBBB", body)
            assert (depth, ctype, interlace) == (8, 6, 0), path
        elif kind == b"IDAT":
            idat += body
        at += 12 + length
    raw, stride = zlib.decompress(idat), w * 4
    out, prev = bytearray(), bytearray(stride)
    for y in range(h):
        f, line = raw[y * (stride + 1)], bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        if f == 2:
            line = bytearray(map(lambda a, b: (a + b) & 255, line, prev))
        elif f:
            for i in range(stride):
                a, b, c = (line[i - 4] if i >= 4 else 0), prev[i], (prev[i - 4] if i >= 4 else 0)
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                p = [0, a, b, (a + b) >> 1, a if pa <= pb and pa <= pc else b if pb <= pc else c][f]
                line[i] = (line[i] + p) & 0xFF
        out += line
        prev = line
    return w, h, out


def compare(raw, originals):
    total = bad = 0
    for path in pimg_files(raw):
        relative = os.path.relpath(path, raw)
        root, resources = read_psb(path)
        for name, key, _ in pictures(root):
            w, h, mine = tlg(resources[root[key][1]])
            vnt = os.path.join(originals, relative, *name.split("/")) + ".png"
            total += 1
            if not os.path.exists(vnt):
                bad += 1
                print("missing:", relative, name)
                continue
            pw, ph, theirs = read_png(vnt)
            same = (w, h) == (pw, ph) and all(
                mine[i + 3] == theirs[i + 3] and (mine[i + 3] == 0 or mine[i:i + 3] == theirs[i:i + 3])
                for i in range(0, len(mine), 4))
            if not same:
                bad += 1
                print("differs:", relative, name)
    print(f"{total - bad} of {total} pictures match")


def kinds(folder):
    """Counts the files' MDF compression, the pictures' TLG kinds and channels, and how their planes are stored."""
    found, channels, marks, mdf = {}, {}, {}, {}
    count = lambda table, key: table.__setitem__(key, table.get(key, 0) + 1)  # noqa: E731
    for path in pimg_files(folder):
        with open(path, "rb") as f:
            count(mdf, f.read(3) == b"mdf")
        root, resources = read_psb(path)
        for _, key, _ in pictures(root):
            data = bytes(resources[root[key][1]])
            if data[:11] == TLG0:
                count(found, "TLG0 wrapper")
                data = data[15:15 + struct.unpack_from("<I", data, 11)[0]]
            count(found, data[:6].decode("latin-1"))
            if data[:11] != TLG5:
                continue
            colors = data[11]
            count(channels, colors)
            _, h, bh = struct.unpack_from("<3I", data, 12)
            pos = 24 + ((h - 1) // bh + 1) * 4
            for _ in range((h - 1) // bh + 1):
                for _ in range(colors):
                    count(marks, "stored" if data[pos] else "LZSS")
                    pos += 5 + struct.unpack_from("<I", data, pos + 1)[0]
    print("files MDF-compressed:", mdf)
    print("pictures:", found)
    print("channels:", channels)
    print("planes:", marks)


if __name__ == "__main__":
    command = sys.argv[1] if len(sys.argv) > 1 else ""
    if command == "survey":
        survey(sys.argv[2])
    elif command == "hashes":
        hashes(sys.argv[2])
    elif command == "png":
        png(sys.argv[2], sys.argv[3])
    elif command == "compare":
        compare(sys.argv[2], sys.argv[3])
    elif command == "kinds":
        kinds(sys.argv[2])
    else:
        print(open(__file__, encoding="utf-8").read().split("\nimport")[0])
        sys.exit(2)

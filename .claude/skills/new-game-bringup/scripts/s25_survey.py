# Probe: Shiina Rio .S25 images, read on their own, independent of vnt's code.
# Usage:
#   python -I -X utf8 s25_survey.py survey <folder>              frames, sizes, incremental frames, packet methods, layout
#   python -I -X utf8 s25_survey.py count <folder>               pictures per file (non-empty frames with a size), and the total
#   python -I -X utf8 s25_survey.py select <game> <raw>          the interface pictures to offer, and their frames (raw: vnt's raw/)
#   python -I -X utf8 s25_survey.py png <file.S25> <out> [slot]  writes frames as PNG files to look at
#   python -I -X utf8 s25_survey.py compare <raw> <originals>    checks vnt's PNGs (store/originals) against this probe's decoding
#
# Layout (dev-docs/games/libra.md, "Interface pictures"): "S25\0", the slot count, one 4-byte offset per slot (0 = empty).
# A frame: width, height, x, y, flags (bit 31: incremental), then one offset per row. A row: a 2-byte length, a padding
# byte when that leaves an odd offset, then packets at even offsets: 2 bytes (method in bits 13-15, bytes to skip in
# bits 11-12, count in bits 0-10, or 0 and a 4-byte count), then data. Method 2: BGR pixels, 3: one BGR repeated,
# 4: ABGR pixels, 5: one ABGR repeated, others: transparent. In incremental frames, each byte of methods 2 and 4 is
# stored as the difference from the pixel before, and the engine undoes that once per reference to the row in the file.
import glob
import os
import struct
import sys
import zlib
from collections import Counter


def slots_of(data):
    count = struct.unpack_from('<i', data, 4)[0]
    return list(struct.unpack_from(f'<{count}I', data, 8))


def frame_header(data, offset):
    return struct.unpack_from('<iiiiI', data, offset)


def rows_of(data, offset):
    h = frame_header(data, offset)[1]
    return list(struct.unpack_from(f'<{h}I', data, offset + 20)) if h > 0 else []


def row_bytes(data, offset):
    length = struct.unpack_from('<H', data, offset)[0]
    start = offset + 2
    if start & 1:
        start += 1
        length -= 1
    return bytearray(data[start:start + length])


def packets(row, width):
    at, left = 0, width
    while left > 0 and at + 2 <= len(row):
        if at & 1:
            at += 1
        header = struct.unpack_from('<H', row, at)[0]
        at += 2 + ((header >> 11) & 3)
        method, count = header >> 13, header & 0x7FF
        if count == 0:
            count = struct.unpack_from('<i', row, at)[0]
            at += 4
        count = min(max(count, 0), left)
        left -= count
        yield method, count, at
        at += {2: 3 * count, 3: 3, 4: 4 * count, 5: 4}.get(method, 0)


def references(data):
    refs = Counter()
    for offset in slots_of(data):
        if offset:
            refs.update(rows_of(data, offset))
    return refs


def decode(data, offset, refs):
    """RGBA bytes of the frame at offset."""
    w, h, _, _, flags = frame_header(data, offset)
    out = bytearray(w * h * 4)
    for y, r in enumerate(rows_of(data, offset)):
        row = row_bytes(data, r)
        if flags & 0x80000000:
            for method, count, pos in list(packets(row, w)):
                size = {2: 3, 4: 4}.get(method)
                for _ in range(refs[r] if size else 0):
                    for i in range(pos + size, min(len(row), pos + count * size)):
                        row[i] = (row[i] + row[i - size]) & 0xFF
        x = y * w * 4
        for method, count, pos in packets(row, w):
            for i in range(count):
                if method == 2:
                    b, g, r_, a = row[pos + 3 * i], row[pos + 3 * i + 1], row[pos + 3 * i + 2], 255
                elif method == 3:
                    b, g, r_, a = row[pos], row[pos + 1], row[pos + 2], 255
                elif method == 4:
                    a, b, g, r_ = row[pos + 4 * i:pos + 4 * i + 4]
                elif method == 5:
                    a, b, g, r_ = row[pos:pos + 4]
                else:
                    x += 4
                    continue
                out[x:x + 4] = bytes((r_, g, b, a))
                x += 4
    return w, h, out


def pictures(data):
    """(slot, offset) of each picture: non-empty slots with a size, each frame once."""
    seen = set()
    for slot, offset in enumerate(slots_of(data)):
        if offset and offset not in seen:
            seen.add(offset)
            w, h = frame_header(data, offset)[:2]
            if w > 0 and h > 0:
                yield slot, offset


def write_png(path, w, h, rgba):
    raw = b''.join(b'\0' + bytes(rgba[y * w * 4:(y + 1) * w * 4]) for y in range(h))

    def chunk(kind, body):
        return struct.pack('>I', len(body)) + kind + body + struct.pack('>I', zlib.crc32(kind + body) & 0xFFFFFFFF)

    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(raw, 6)) + chunk(b'IEND', b''))


def read_png(path):
    """RGBA of an 8-bit RGBA PNG without interlacing, as vnt writes them."""
    data = open(path, 'rb').read()
    at, idat = 8, b''
    while at < len(data):
        length, kind = struct.unpack_from('>I4s', data, at)
        body = data[at + 8:at + 8 + length]
        if kind == b'IHDR':
            w, h, depth, ctype, _, _, interlace = struct.unpack('>IIBBBBB', body)
            assert (depth, ctype, interlace) == (8, 6, 0), path
        elif kind == b'IDAT':
            idat += body
        at += 12 + length
    raw, stride = zlib.decompress(idat), w * 4
    out, prev = bytearray(), bytearray(stride)
    for y in range(h):
        f, line = raw[y * (stride + 1)], bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for i in range(stride):
            a, b, c = (line[i - 4] if i >= 4 else 0), prev[i], (prev[i - 4] if i >= 4 else 0)
            pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
            p = [0, a, b, (a + b) >> 1, a if pa <= pb and pa <= pc else b if pb <= pc else c][f]
            line[i] = (line[i] + p) & 0xFF
        out += line
        prev = line
    return w, h, out


def survey(folder):
    for path in sorted(glob.glob(os.path.join(folder, '*.S25'))):
        data = open(path, 'rb').read()
        if data[:4] != b'S25\0':
            continue
        refs = references(data)
        frames = list(pictures(data))
        incremental = sum(1 for _, o in frames if frame_header(data, o)[4] & 0x80000000)
        methods, align = Counter(), Counter()
        for _, o in frames:
            w = frame_header(data, o)[0]
            if frame_header(data, o)[4] & 0x80000000:
                continue
            for r in set(rows_of(data, o)):
                start = r + 2 + ((r + 2) & 1)
                for method, _, pos in packets(row_bytes(data, r), w):
                    methods[method] += 1
                    align[(method, (start + pos) % 4)] += 1
        sizes = Counter(frame_header(data, o)[:2] for _, o in frames)
        print(f"{os.path.basename(path):18} {len(data) // 1024:7}K slots={len(slots_of(data)):5} pictures={len(frames):5} "
              f"incremental={incremental:4} shared rows={sum(1 for n in refs.values() if n > 1):5} methods={dict(methods)} "
              f"sizes={', '.join(f'{w}x{h}*{n}' for (w, h), n in sizes.most_common(3))}")
        misaligned = sum(n for (m, a), n in align.items() if m in (3, 4, 5) and a)
        if misaligned:
            print(f'  {misaligned} packets of methods 3-5 with data not aligned to 4')


def count(folder):
    total = 0
    for path in sorted(glob.glob(os.path.join(folder, '*.S25'))):
        n = len(list(pictures(open(path, 'rb').read())))
        print(f'{os.path.basename(path):18} {n:5}')
        total += n
    print('total', total)


EXCLUDED = ('TH', 'GAIJI', 'DUMMY')


def offered(name):
    stem = name.rsplit('.', 1)[0].upper()
    return not (stem.startswith(EXCLUDED) or stem == 'RUBY' or stem.endswith('BLACK') or stem.endswith('WHITE'))


def select(game, raw):
    """The interface pictures vnt should offer: the .S25 files of the data archive (*_D.WAR), and those the .SCN
    system scripts in raw/ load by name (string operand 10, 'd\\title2.s25'), minus thumbnails, glyphs and fills.
    Counts their frames in the copies in raw/."""
    import re
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import warc_index
    data_archive = [p for p in glob.glob(os.path.join(game, '*.WAR')) if os.path.basename(p).upper().endswith('_D.WAR')]
    wanted = set()
    for archive in data_archive:
        for entry in warc_index.read_index(archive)[4]:
            if entry[0] and ord(entry[0][0]) < 0x80 and entry[0].upper().endswith('.S25'):
                wanted.add(entry[0].upper())
    for scn in glob.glob(os.path.join(raw, '*.SCN')):
        for m in re.finditer(rb'\x10([\x21-\x7e]+?\.[sS]25)\x00', open(scn, 'rb').read()):
            wanted.add(m.group(1).decode().split('\\')[-1].upper())
    total = 0
    for name in sorted(n for n in wanted if offered(n)):
        path = os.path.join(raw, name)
        if not os.path.exists(path):
            print(f'{name:18}  not in the game')  # named by a script but not shipped
            continue
        n = len(list(pictures(open(path, 'rb').read())))
        print(f'{name:18} {n:5}')
        total += n
    print('total', total)


def png(path, out, slots):
    data = open(path, 'rb').read()
    refs = references(data)
    os.makedirs(out, exist_ok=True)
    base = os.path.splitext(os.path.basename(path))[0]
    for slot, offset in pictures(data):
        if slots and slot not in slots:
            continue
        w, h, rgba = decode(data, offset, refs)
        write_png(os.path.join(out, f'{base}_{slot:04}.png'), w, h, rgba)


def compare(raw, originals):
    total = bad = 0
    for name in sorted(os.listdir(originals)):
        data = open(os.path.join(raw, name), 'rb').read()
        refs = references(data)
        for slot, offset in pictures(data):
            w, h, mine = decode(data, offset, refs)
            pw, ph, theirs = read_png(os.path.join(originals, name, f'{slot:04}.png'))
            same = (w, h) == (pw, ph) and all(
                mine[i + 3] == theirs[i + 3] and (mine[i + 3] == 0 or mine[i:i + 3] == theirs[i:i + 3])
                for i in range(0, len(mine), 4))
            total += 1
            if not same:
                bad += 1
                print('differs:', name, slot)
    print(f'{total - bad} of {total} pictures match')


if __name__ == '__main__':
    command = sys.argv[1]
    if command == 'survey':
        survey(sys.argv[2])
    elif command == 'count':
        count(sys.argv[2])
    elif command == 'select':
        select(sys.argv[2], sys.argv[3])
    elif command == 'png':
        png(sys.argv[2], sys.argv[3], {int(s) for s in sys.argv[4:]})
    elif command == 'compare':
        compare(sys.argv[2], sys.argv[3])

# Probe: tables a Shiina Rio game looks speakers up in by name, independent of vnt's code
# (dev-docs/games/nukitashi.md, "Faces looked up by speaker name").
# The folder holds every file of the game, extracted (`vnt unpack --all`, then the project's raw/ folder).
#
# Usage:
#   python -I -X utf8 rio_name_tables.py tables <folder>
#     Every file that isn't a script, picture or sound and holds speaker names of the .TXT scripts' 【】 lines (or the
#     part before '/'), with where each name is. The known tables are also read record by record:
#     FAUTOTBL.BIN (faces: two lists, a 4-byte number and a name of 32 or 40 bytes) and WINTBL.BIN (standing pictures:
#     records of 404 bytes, a picture and 10 names of 36 bytes).
#   python -I -X utf8 rio_name_tables.py faces <folder>
#     How the scripts use $FACE with $FACE_AUTO,1, by FAUTOTBL.BIN's speakers: for each message, whether a $FACE came
#     right before it, and whether the face set then is the speaker's, another speaker's or none.
import collections
import os
import re
import struct
import sys

MEDIA = ('.TXT', '.SCN', '.S25', '.OGG', '.OGV', '.WAV', '.PNG', '.JPG', '.BMP', '.MPG', '.WMV', '.TTF', '.OTF')


def scripts(folder):
    for name in sorted(os.listdir(folder)):
        if name.upper().endswith('.TXT'):
            yield name, open(os.path.join(folder, name), 'rb').read().decode('cp932', 'replace')


def speakers(folder):
    counts = collections.Counter()
    for _, text in scripts(folder):
        for m in re.finditer(r'^【([^】]*)】', text, re.M):
            counts[m.group(1)] += 1
            if '/' in m.group(1):
                counts[m.group(1).split('/')[0]] += 0
    return counts


def cstr(data, offset, size):
    return data[offset:offset + size].split(b'\0')[0].decode('cp932', 'replace')


def strings(data):
    for m in re.finditer(rb'[^\x00]{2,}', data):
        try:
            yield m.start(), m.group().decode('cp932')
        except UnicodeDecodeError:
            pass


def face_table(data):
    """FAUTOTBL.BIN: (faces, speakers, offset of the first speaker's name)."""
    first = struct.unpack_from('<I', data, 4)[0]
    faces, names = [], []
    i = 0
    while cstr(data, 8 + 36 * i, 32):
        faces.append(cstr(data, 8 + 36 * i, 32))
        i += 1
    i = 0
    while first + 44 * i + 40 <= len(data) and cstr(data, first + 44 * i, 40):
        names.append(cstr(data, first + 44 * i, 40))
        i += 1
    return faces, names, first


def picture_table(data):
    """WINTBL.BIN: (picture, [speakers], two numbers) per record, without the empty one."""
    for r in range(len(data) // 404):
        rec = data[404 * r:404 * (r + 1)]
        picture = cstr(rec, 0, 36)
        if picture:
            yield picture, [n for n in (cstr(rec, 36 + 36 * i, 36) for i in range(10)) if n], struct.unpack_from('<2i', rec, 396)


def tables(folder):
    known = speakers(folder)
    print(f"{len(known)} speaker names in the .TXT scripts, with the parts of A/B names before the slash")
    for name in sorted(os.listdir(folder)):
        if name.upper().endswith(MEDIA):
            continue
        data = open(os.path.join(folder, name), 'rb').read()
        found = [(o, s) for o, s in strings(data) if s in known]
        if not found:
            continue
        print(f'\n{name}: {len(data)} bytes, {len(found)} speaker names ({len({s for _, s in found})} different)')
        if name.upper() == 'FAUTOTBL.BIN':
            faces, names, first = face_table(data)
            print(f'  header {struct.unpack_from("<2I", data, 0)}, first speaker name at {first:#x}')
            for face, speaker in zip(faces, names):
                print(f'  {face:10} {speaker} ({known.get(speaker, 0)} lines)')
            print(f'  {len(faces)} faces, {len(names)} speakers')
        elif name.upper() == 'WINTBL.BIN':
            records = list(picture_table(data))
            for picture, names, numbers in records:
                print(f'  {picture:12} {numbers} {" ".join(names)}')
            print(f'  {len(records)} pictures, {sum(len(n) for _, n, _ in records)} names')
        else:
            for offset, s in found[:40]:
                print(f'  {offset:#07x} {s}')


def faces(folder):
    data = open(os.path.join(folder, 'FAUTOTBL.BIN'), 'rb').read()
    face_names, names, _ = face_table(data)
    owner = dict(zip(names, face_names))
    stats = collections.Counter()
    for _, text in scripts(folder):
        face, fresh, auto, speaker = None, False, False, None
        for line in text.splitlines():
            if line.startswith('$FACE_AUTO'):
                auto = line.split(',')[1].strip() == '1'
            elif line.startswith('$FACE,') or line == '$FACE':
                m = re.match(r'\$FACE,f\\([A-Za-z]+)_', line)
                face, fresh = (m.group(1).upper() if m else None), True
            elif line.startswith('【'):
                speaker = line[1:line.index('】')]
            elif line and not line.startswith(('$', ';', '_')):
                want = owner.get(speaker.split('/')[0]) if speaker else None
                kind = 'narration' if speaker is None else ('table speaker' if want else 'other speaker')
                state = 'none' if face is None else ('own' if face == want else 'other')
                stats[(auto, kind, ('after $FACE ' if fresh else 'no $FACE ') + state)] += 1
                fresh, speaker = False, None
    for key in sorted(stats, key=str):
        print(f'$FACE_AUTO {"on " if key[0] else "off"}  {key[1]:14} {key[2]:20} {stats[key]}')


if __name__ == '__main__':
    if len(sys.argv) != 3 or sys.argv[1] not in ('tables', 'faces'):
        sys.exit(__doc__ or 'usage: rio_name_tables.py tables|faces <folder>')
    {'tables': tables, 'faces': faces}[sys.argv[1]](sys.argv[2])

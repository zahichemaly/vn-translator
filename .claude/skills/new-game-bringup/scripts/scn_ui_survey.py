# Probe: the interface text in Shiina Rio compiled scripts (.SCN), independent of vnt's code.
# Usage: python -I -X utf8 scn_ui_survey.py <file.SCN> [more.SCN ...]
#
# Prints each distinct Japanese string found where the game shows text (dev-docs/games/nukitashi.md, "Interface text"):
#   80 07  a message box: the text and its title, string operands (10, the bytes, 00)
#   AC 08  a menu bar item: the fourth operand
#   D1 02, D3 02  text copied or added to a buffer for a message or menu item: the second operand
#   《選択肢》  the label of choices in the text history, in data between zeros
# leaving out the engine's name, registry paths, font names, tables starting with "_", and errors only developers see.
import re
import struct
import sys

SIZES = {0x04: 5, 0x84: 5, 0x08: 3, 0x0A: 3, 0x0C: 3, 0x0E: 3, 0x88: 3, 0x8A: 3, 0x8C: 3, 0x8E: 3}
ZERO_ENDED = {0x10, 0x11, 0x12, 0x92}
DEVELOPERS = re.compile(r'(エラー|オーバー)\s*(\(\d+\)|:\d+)?$')


def string_at(data, at):
    if at >= len(data) or data[at] != 0x10:
        return None
    end = data.find(b'\0', at + 1)
    return None if end < 0 else (at + 1, end)


def skip(data, at, n):
    for _ in range(n):
        if at >= len(data):
            return None
        t = data[at]
        if t in SIZES:
            at += SIZES[t]
        elif t in ZERO_ENDED:
            end = data.find(b'\0', at + 1)
            if end < 0:
                return None
            at = end + 1
        else:
            return None
    return at


def text(data, span):
    try:
        s = data[span[0]:span[1]].decode('cp932')
    except UnicodeDecodeError:
        return None
    return s if s and all(c >= ' ' for c in s) else None


def shown(s):
    return (isinstance(s, str) and any('぀' <= c <= 'ヿ' or '一' <= c <= '鿿' for c in s)
            and not s.startswith('_') and '\\' not in s and '椎名里緒' not in s
            and not s.endswith('ゴシック') and not s.endswith('明朝'))


def developers(s):
    return s.startswith('$') or 'ERROR' in s or DEVELOPERS.search(s) is not None


def survey(data):
    found = []
    for at in range(len(data) - 2):
        op = struct.unpack_from('<H', data, at)[0]
        if op == 0x0780:
            first = string_at(data, at + 2)
            second = first and string_at(data, first[1] + 1)
            if first and second:
                message = text(data, first)
                if message is not None and developers(message):
                    continue
                for span, use in ((first, 'message box'), (second, 'message box title')):
                    s = text(data, span)
                    if shown(s) and not developers(s):
                        found.append((span[0], s, use))
        elif op == 0x08AC:
            where = skip(data, at + 2, 3)
            span = string_at(data, where) if where is not None else None
            s = text(data, span) if span else None
            if shown(s) and not developers(s):
                found.append((span[0], s, 'menu item'))
        elif op in (0x02D1, 0x02D3):
            where = skip(data, at + 2, 1)
            span = string_at(data, where) if where is not None else None
            s = text(data, span) if span else None
            if shown(s) and not developers(s):
                found.append((span[0], s, 'text'))
    label = b'\0' + '《選択肢》'.encode('cp932') + b'\0'
    at = data.find(label)
    while at >= 0:
        found.append((at + 1, '《選択肢》', 'choice label'))
        at = data.find(label, at + 1)
    return sorted(set(found))


if __name__ == '__main__':
    total = 0
    for path in sys.argv[1:]:
        found = survey(open(path, 'rb').read())
        distinct = []
        for _, s, use in found:
            if s not in [d[0] for d in distinct]:
                distinct.append((s, use, len(s.encode('cp932'))))
        print(f'== {path}: {len(distinct)} distinct in {len(found)} places')
        for s, use, room in distinct:
            print(f'  {room:4}  {use:18} {s}')
        total += len(distinct)
    print('total', total)

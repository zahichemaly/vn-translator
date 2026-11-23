"""
Read-only survey of KiriKiri .scn scenarios (PSB): what vnt needs to know about a new game's text.

Usage:
  python -I -X utf8 scn_survey.py <folder>          survey every .scn file under the folder (for example a
                                                    project's raw/ folder after `vnt unpack`)
  python -I -X utf8 scn_survey.py --diff <a> <b>    list the values that differ between two .scn files (for
                                                    example raw/… against build/files/… after `vnt repack`)

The formatting-code pattern mirrors ScnText.ControlCode in src/Vnt.KiriKiri/Scn/ScnText.cs; keep them in sync.
"""
import collections
import os
import re
import struct
import sys
import zlib

sys.stdout.reconfigure(encoding="utf-8")


class Null:
    def __repr__(self):
        return "null"


NULL = Null()


def _uint(d, p, n):
    return int.from_bytes(d[p:p + n], "little")


def _sint(d, p, n):
    return int.from_bytes(d[p:p + n], "little", signed=True) if n else 0


def _uarray(d, p):
    count_width = d[p] - 0x0C
    count = _uint(d, p + 1, count_width)
    p += 1 + count_width
    item_width = d[p] - 0x0C
    p += 1
    return [_uint(d, p + i * item_width, item_width) for i in range(count)], p + count * item_width


def load(data):
    """(version, root value) of a PSB file, unwrapping the mdf (zlib) wrapper if present."""
    if data[:4] == b"mdf\0":
        data = zlib.decompress(data[8:])
    if data[:4] != b"PSB\0":
        raise ValueError(f"not a PSB file (starts with {data[:4]!r})")
    d = data
    _, o_names, o_strings, o_string_data, _, _, _, o_root = struct.unpack_from("<8I", d, 8)
    offsets, p = _uarray(d, o_names)
    tree, p = _uarray(d, p)
    tails, p = _uarray(d, p)
    names = []
    for tail in tails:
        node, chars = tree[tail], []
        while node != 0:
            parent = tree[node]
            chars.append(node - offsets[parent])
            node = parent
        names.append(bytes(reversed(chars)).decode("utf-8"))
    string_offsets, _ = _uarray(d, o_strings)

    def string(index):
        start = o_string_data + string_offsets[index]
        return d[start:d.index(b"\0", start)].decode("utf-8")

    def value(p):
        t = d[p]
        if t == 0x01:
            return NULL
        if t in (0x02, 0x03):
            return t == 0x03
        if 0x04 <= t <= 0x0C:
            return _sint(d, p + 1, t - 4)
        if 0x0D <= t <= 0x14:
            return _uarray(d, p)[0]
        if 0x15 <= t <= 0x18:
            return string(_uint(d, p + 1, t - 0x14))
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
        if 0x22 <= t <= 0x25:
            return ("extra resource", _uint(d, p + 1, t - 0x21))
        raise ValueError(f"unknown PSB type {t:#x} at {p}")

    return struct.unpack_from("<H", d, 4)[0], value(o_root)


CODE = re.compile(r"""\\.|%f[^;]*;|%[bise].|%\d+;?|%;|%[BSrCRL]|\#[0-9A-Fa-f]{6,8};|%p-?\d*;?|%[dawt]\d*;?|%D\$[^;]*;|%D\d+;?|\$[^;]*;|&[^;]*;""")
RUBY = re.compile(r"\[[^\]]*\]")
NEWLINE_ESCAPE = "\\n"


def scn_files(folder):
    for root, _, files in os.walk(folder):
        for name in sorted(files):
            if name.lower().endswith(".scn"):
                yield os.path.join(root, name)


def text_entries(texts):
    """(layout, list holding the text, text index, display index, name) for each message, like ScnScriptFormat."""
    for item in texts:
        if not isinstance(item, list):
            continue
        optional = lambda v: isinstance(v, str) or v is NULL  # noqa: E731
        if len(item) >= 3 and optional(item[0]) and optional(item[1]) and isinstance(item[2], str):
            yield "v1", item, 2, 1, item[0]
            continue
        for index in (1, 2):
            if index < len(item) and isinstance(item[index], list) and item[index] and all(
                    isinstance(e, list) and len(e) >= 2 and optional(e[0]) and isinstance(e[1], str) for e in item[index]):
                for entry in item[index]:
                    yield "v2", entry, 1, 0, item[0]
                break


def survey(folder):
    files = list(scn_files(folder))
    print(f"{len(files)} .scn files under {folder}")
    versions, root_keys, scene_keys = collections.Counter(), collections.Counter(), collections.Counter()
    layouts, lengths = collections.Counter(), collections.Counter()
    codes, code_samples = collections.Counter(), {}
    speakers = collections.Counter()
    without_scenes, scripts_with_text = [], 0
    dialogue = choices = titles = display_names = chars = 0
    real_newlines = escaped_newlines = files_real = files_escaped = 0
    ruby, ruby_sample = 0, None
    copies_same = copies_differ = 0
    copy_sample = None
    for path in files:
        version, root = load(open(path, "rb").read())
        versions[version] += 1
        if not isinstance(root, dict):
            without_scenes.append(os.path.basename(path))
            continue
        root_keys[tuple(sorted(root))] += 1
        if not isinstance(root.get("scenes"), list):
            without_scenes.append(os.path.basename(path))
            continue
        file_real = file_escaped = 0
        file_units = 0
        for scene in root["scenes"]:
            if not isinstance(scene, dict):
                continue
            scene_keys.update(scene.keys())
            if isinstance(scene.get("title"), str) and scene["title"]:
                titles += 1
                file_units += 1
            for layout, entry, ti, di, name in text_entries(scene.get("texts") or []):
                text = entry[ti]
                dialogue += 1
                file_units += 1
                chars += len(text)
                layouts[layout] += 1
                lengths[(layout, len(entry))] += 1
                display = entry[di] if isinstance(entry[di], str) and entry[di] else None
                if display:
                    display_names += 1
                speakers[display or (name if isinstance(name, str) and name else "(narration)")] += 1
                file_real += text.count("\n")
                file_escaped += text.count(NEWLINE_ESCAPE)
                for match in CODE.finditer(text):
                    if match.group() == NEWLINE_ESCAPE:
                        continue
                    kind = re.sub(r"\d+", "N", match.group()) if not match.group().startswith("%f") else match.group()
                    codes[kind] += 1
                    code_samples.setdefault(kind, text[:100])
                for match in RUBY.finditer(text):
                    ruby += 1
                    ruby_sample = ruby_sample or text[:100]
                copy_indexes = (7, 8) if layout == "v1" else (2, 3)
                copies = [entry[i] for i in copy_indexes if i < len(entry) and isinstance(entry[i], str)]
                if len(copies) == 2:
                    if copies[0] == copies[1]:
                        copies_same += 1
                    else:
                        copies_differ += 1
                        copy_sample = copy_sample or (text[:60], copies[0][:60], copies[1][:60])
            for select in scene.get("selects") or []:
                if isinstance(select, dict) and isinstance(select.get("text"), str):
                    choices += 1
                    file_units += 1
        real_newlines += file_real
        escaped_newlines += file_escaped
        files_real += 1 if file_real else 0
        files_escaped += 1 if file_escaped else 0
        scripts_with_text += 1 if file_units else 0

    print(f"PSB versions: {dict(versions)}")
    print(f"root key sets: {root_keys.most_common(4)}")
    print(f"files without scenes (no text): {without_scenes}")
    print(f"scene keys: {dict(scene_keys)}")
    print(f"scripts with text: {scripts_with_text}")
    print(f"dialogue lines: {dialogue:,}  choices: {choices:,}  non-empty titles: {titles:,}  characters: {chars:,}")
    print(f"text layouts: {dict(layouts)}; entry lengths: {dict(sorted(lengths.items()))}")
    print(f"display names set on {display_names:,} lines")
    print(f"line breaks: {real_newlines:,} newline characters in {files_real} files, "
          f"{escaped_newlines:,} \\n escapes in {files_escaped} files")
    print(f"speech/search copies: {copies_same:,} identical, {copies_differ:,} different"
          + (f" (e.g. text {copy_sample[0]!r} speech {copy_sample[1]!r} search {copy_sample[2]!r})" if copy_sample else ""))
    print(f"ruby readings: {ruby}" + (f" (e.g. {ruby_sample!r})" if ruby_sample else ""))
    print("formatting codes (N = a number):")
    for kind, count in codes.most_common(30):
        print(f"  {kind!r:<24} {count:>6}  e.g. {code_samples[kind]!r}")
    print("speakers (top 30):")
    for speaker, count in speakers.most_common(30):
        print(f"  {speaker:<20} {count:>6}")


def diff(a, b):
    _, left = load(open(a, "rb").read())
    _, right = load(open(b, "rb").read())
    found = []

    def walk(x, y, path):
        if len(found) >= 60:
            return
        if type(x) is not type(y):
            found.append((path, x, y))
        elif isinstance(x, dict):
            if x.keys() != y.keys():
                found.append((path, sorted(x), sorted(y)))
            else:
                for key in x:
                    walk(x[key], y[key], f"{path}.{key}")
        elif isinstance(x, list):
            if len(x) != len(y):
                found.append((path, f"{len(x)} items", f"{len(y)} items"))
            else:
                for i, (p, q) in enumerate(zip(x, y)):
                    walk(p, q, f"{path}[{i}]")
        elif x != y and not (x is NULL and y is NULL):
            found.append((path, x, y))

    walk(left, right, "root")
    print(f"{len(found)}{'+' if len(found) >= 60 else ''} differences")
    for path, x, y in found:
        print(f"{path}\n   was: {x!r}\n   now: {y!r}")


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "--diff":
        diff(sys.argv[2], sys.argv[3])
    elif len(sys.argv) == 2:
        survey(sys.argv[1])
    else:
        print(__doc__)
        sys.exit(2)

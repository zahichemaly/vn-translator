"""
Read-only survey of KiriKiri KAG scenarios (.ks): what vnt needs to know about a new game's .ks text.

Usage:
  python -I ks_survey.py <folder>     every .ks file under the folder (for example a project's raw/ folder)

Reports line kinds, script and macro blocks, which tags appear inside text lines (and so must be inline in
KagParser), which tags end text lines (page ends), name-tag candidates, ruby, literal brackets, and macro
definitions worth reading (the game's own page-end and name macros).
Tags follow KAG's rule, like KagParser.FindTagEnd: a quote only quotes at the start of an attribute value.

Line mode (KAGEX's linemode, SINCLIENT): scripts with a name line (【name】 or 【name/shown】 alone on a line) or a
[nor] tag. Their messages are counted from the lines alone, independently of KagParser: one per text line, less the
lines a [nor] joins to the one before. KAGEX ruby ([字'よみ], [字|よみ]) counts as text.
"""
import collections
import os
import re
import sys

sys.stdout.reconfigure(encoding="utf-8")


def decode(data):
    if data[:2] == b"\xff\xfe":
        return data[2:].decode("utf-16-le")
    if data[:3] == b"\xef\xbb\xbf":
        return data[3:].decode("utf-8")
    return data.decode("cp932")


def split_line(line):
    """(text, [tag names]) of a KAG line; [[ is a literal bracket."""
    text, tags, i = [], [], 0
    while i < len(line):
        if line.startswith("[[", i):
            text.append("[")
            i += 2
            continue
        if line[i] != "[":
            text.append(line[i])
            i += 1
            continue
        j, end = i + 1, -1
        while j < len(line):
            if line[j] == "]":
                end = j
                break
            if line[j] == "=":
                k = j + 1
                while k < len(line) and line[k] in " \t":
                    k += 1
                if k < len(line) and line[k] in "\"'":
                    close = line.find(line[k], k + 1)
                    if close < 0:
                        break
                    j = close
            j += 1
        if end < 0:
            text.append(line[i])
            i += 1
            continue
        name = re.match(r"\s*([^\s\]=]*)", line[i + 1:end]).group(1)
        ruby = re.match(r"([^'|]+)['|]", name)
        if ruby:
            text.append(ruby.group(1))  # KAGEX ruby: the text is in the tag's name.
        else:
            tags.append((name, len("".join(text).strip(" 　\t")) > 0))
        i = end + 1
    return "".join(text), tags


def line_mode_messages(lines):
    """(messages, name lines, [nor] joins) of a line-mode script, or None when it isn't one."""
    content = [raw.lstrip("\t").rstrip() for raw in lines]
    if not any(c and c[0] != ";" and ((c.startswith("【") and c.endswith("】")) or "[nor]" in c.lower()) for c in content):
        return None
    messages = names = joins = 0
    joining = False
    block = None
    for line in content:
        if block:
            if re.match(r"[\[@]\s*end" + block + r"\b", line):
                block = None
            continue
        m = re.match(r"[\[@]\s*(iscript|macro)\b", line)
        if m:
            block = "script" if m.group(1) == "iscript" else "macro"
            joining = False
            continue
        if line.startswith(";"):
            continue
        if not line or line[0] in "*@":
            joining = False
            continue
        if line.startswith("【") and "】" in line:
            names += 1
            joining = False
            continue
        # A line ending in \ goes on in the next one (KAG's line continuation).
        continued = line.endswith("\\")
        text, tags = split_line(line[:-1] if continued else line)
        nor = any(tag.lower() == "nor" for tag, _ in tags)
        if not text.strip(" 　\t"):
            # Tags only, or a spacer row: not text. A spacer with [nor] inside a joined message stays in it.
            joining = joining and (nor or continued)
            continue
        if joining:
            joins += 1
        else:
            messages += 1
        joining = nor or continued
    return messages, names, joins


root = sys.argv[1] if len(sys.argv) == 2 else sys.exit(__doc__)
kinds, blocks, inside, ending, before, line_mode = (collections.Counter() for _ in range(6))
macros = {}
brackets = 0
for dirpath, _, files in os.walk(root):
    for name in sorted(files):
        if not name.lower().endswith(".ks"):
            continue
        rel = os.path.relpath(os.path.join(dirpath, name), root)
        block = None
        script = decode(open(os.path.join(dirpath, name), "rb").read()).splitlines()
        counted = line_mode_messages(script)
        if counted:
            line_mode["scripts"] += 1
            line_mode["messages"] += counted[0]
            line_mode["name lines"] += counted[1]
            line_mode["[nor] joins"] += counted[2]
            line_mode["scripts with messages"] += counted[0] > 0
        for raw in script:
            line = raw.lstrip("\t")
            if block:
                if re.match(r"[\[@]\s*end" + block + r"\b", line):
                    block = None
                continue
            m = re.match(r"[\[@]\s*(iscript|macro)\b(.*)", line)
            if m:
                block = "script" if m.group(1) == "iscript" else "macro"
                blocks[(m.group(1), rel.split(os.sep)[0])] += 1
                if block == "macro":
                    n = re.search(r"name\s*=\s*[\"']?([^\"'\s\]]+)", m.group(2))
                    if n:
                        macros.setdefault(n.group(1), rel)
                continue
            if not line:
                kinds["empty"] += 1
            elif line[0] in ";*@":
                kinds[{";": "comment", "*": "label", "@": "@command"}[line[0]]] += 1
            else:
                text, tags = split_line(line)
                if not text.strip(" 　\t"):
                    kinds["tags only"] += 1
                    continue
                kinds["text"] += 1
                brackets += text.count("[") + text.count("《")
                for tag, after_text in tags:
                    (inside if after_text else before)[tag] += 1
                if tags and raw.rstrip().endswith("]"):
                    ending[tags[-1][0]] += 1

print("line kinds:", dict(kinds))
print("script/macro blocks by top folder:", dict(blocks))
print("tags ending text lines (page ends and line breaks):", ending.most_common(10))
print("tags after text on a line (must be inline, or they end the message):", inside.most_common(20))
print("tags before text on a line (speaker names, ruby on the first character):", before.most_common(20))
print("literal [ or 《 in text:", brackets)
interesting = {k: v for k, v in macros.items() if k in set(ending) | set(before) | set(inside)}
print("macros used around text (read their definitions):", interesting)
print("line mode (KAGEX):", dict(line_mode) if line_mode else "no script")

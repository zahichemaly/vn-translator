# Probe: survey Shiina Rio .TXT scripts (Shift-JIS): line kinds, commands, inline codes, speakers.
# The folder holds files extracted from the script archive (GARbro's output, or a project's raw/ folder).
# Usage: python -I -X utf8 rio_txt_survey.py <folder>
import collections
import os
import re
import sys

folder = sys.argv[1]
kinds = collections.Counter()
commands = collections.Counter()
command_example = {}
codes = collections.Counter()
code_example = {}
first_chars = collections.Counter()
speakers = collections.Counter()
other_starts = collections.Counter()
other_example = {}
max_len = 0
lengths = []
files = 0
undecodable = 0
crlf = lf = 0
for name in sorted(os.listdir(folder)):
    if not name.upper().endswith(".TXT"):
        continue
    raw = open(os.path.join(folder, name), "rb").read()
    files += 1
    crlf += raw.count(b"\r\n")
    lf += raw.count(b"\n") - raw.count(b"\r\n")
    try:
        text = raw.decode("cp932")
    except UnicodeDecodeError:
        undecodable += 1
        text = raw.decode("cp932", "replace")
    for line in text.splitlines():
        s = line.strip()
        if not s:
            kinds["blank"] += 1
        elif s.startswith(";"):
            kinds["comment"] += 1
        elif s.startswith("$"):
            kinds["command"] += 1
            cmd = s.split(",", 1)[0]
            commands[cmd] += 1
            command_example.setdefault(cmd, s[:90])
        elif s.startswith("【") and s.endswith("】"):
            kinds["speaker"] += 1
            speakers[s] += 1
        else:
            first = s[0]
            if first in "「『（":
                kinds["text:" + first] += 1
            elif ord(first) < 0x80:
                kinds["ascii-start"] += 1
                other_starts[first] += 1
                other_example.setdefault(first, s[:90])
            else:
                kinds["text"] += 1
            lengths.append(len(s))
            max_len = max(max_len, len(s))
            for m in re.finditer(r"_[A-Za-z]+!?[^　-鿿＀-￯]*", s):
                key = re.match(r"_[A-Za-z]+!?", m.group(0)).group(0)
                codes[key] += 1
                code_example.setdefault(key, s[max(0, m.start() - 6) : m.end() + 12])
            for m in re.finditer(r"[\x21-\x7e]+", s):
                if not m.group(0).startswith("_"):
                    codes["ascii:" + m.group(0)[:12]] += 1
                    code_example.setdefault("ascii:" + m.group(0)[:12], s[:80])

print(f"{files} scripts, undecodable {undecodable}, CRLF {crlf}, bare LF {lf}")
print("line kinds:", dict(kinds))
lengths.sort()
print(f"text line length: max {max_len}, median {lengths[len(lengths)//2]}, p95 {lengths[int(len(lengths)*0.95)]}")
print("commands:")
for c, n in commands.most_common():
    print(f"  {n:6} {command_example[c]}")
print("inline codes and ASCII in text:")
for c, n in codes.most_common(40):
    print(f"  {n:6} {c!r}: {code_example[c]!r}")
print("lines starting with ASCII:", {k: (v, other_example[k]) for k, v in other_starts.items()})
print("speakers:", len(speakers), speakers.most_common(25))


# Messages as vnt reads them: a run of message lines with nothing between them is one message; a speaker line
# (starting with 【 and holding 】) names the speaker of the next message. Counted independently of vnt's code.
def kind(line):
    s = line.strip()
    if not s:
        return "blank"
    if s[0] == ";":
        return "comment"
    if s[0] == "$":
        return "command"
    if s[0] == "【" and "】" in s:
        return "speaker"
    return "message"


messages = with_speaker = scripts_with_text = rubies = 0
between = collections.Counter()  # what comes between a speaker line and its message
names = set()
for name in sorted(os.listdir(folder)):
    if not name.upper().endswith(".TXT"):
        continue
    lines = open(os.path.join(folder, name), "rb").read().decode("cp932", "replace").splitlines()
    previous = None
    pending = None  # the speaker waiting for its message, and what came in between
    found = 0
    for line in lines:
        k = kind(line)
        if k == "message":
            rubies += line.count("_t!")
            if previous != "message":
                messages += 1
                found += 1
                if pending is not None:
                    with_speaker += 1
                    between[pending[1] or "nothing"] += 1
                    names.add(pending[0])
                    pending = None
        elif k == "speaker":
            s = line.strip()
            pending = (s[1 : s.index("】")], "")
        elif pending is not None and k != "blank" or pending is not None and k == "blank":
            pending = (pending[0], (pending[1] + " " + k).strip())
        previous = k
    scripts_with_text += 1 if found else 0

print(f"messages: {messages} in {scripts_with_text} scripts with text; {with_speaker} with a speaker "
      f"({len(names)} names); {rubies} ruby codes")
print("between a speaker line and its message:", dict(between.most_common(8)))

"""tjs_ui_probe.py <raw folder>: KAGEX interface text that TjsScriptFormat offers since its 2026-12 rules, found
line by line with regular expressions (independent of vnt's tokenizer), to confirm its counts.

Rules (each only for text with Japanese in it):
  sysarg   the caption argument of getSysArgRadioMenu(name, caption, …) / getSysArgCheckMenuItem(name, caption, …)
  option   the caption part of a "value:caption[:name[:group]]" option in getSysArgRadioMenu's list
  joined   a caption/title/hint/message value made only of literals joined with +
  msgmap   a value (key: "…") or a returned literal (return "…";) inside a dictionary named …MessageMap
  shown    var x = "…"; with x later passed whole to inform/messageBox/askYesNo/confirm in the same function
  button   createButton("…", …) and messageBox(…, "…", …)

Usage: python -I -X utf8 tjs_ui_probe.py <project>/raw   (prints each find, then the count per rule)"""
import os, re, sys

root = sys.argv[1]
JP = re.compile(r"[　-ヿ㐀-鿿豈-﫿＀-￯]")
LIT = r'@?"(?:[^"\\]|\\.)*"'
finds = []

def add(rule, path, line, text):
    if JP.search(text): finds.append((rule, path, line, text))

for d, _, fs in os.walk(root):
    for f in sorted(fs):
        if not f.lower().endswith(".tjs"): continue
        p = os.path.join(d, f); b = open(p, "rb").read()
        if b[:4] == b"TJS2": continue
        t = b.decode("utf-16") if b[:2] in (b"\xff\xfe", b"\xfe\xff") else b.decode("cp932", "replace")
        rel = os.path.relpath(p, root).replace("\\", "/")
        lines = t.splitlines()
        code = [re.sub(r"//.*$", "", l) for l in lines]  # line comments off (good enough for these scripts)
        # sysarg captions
        for i, l in enumerate(code, 1):
            for m in re.finditer(r'getSysArg(?:RadioMenu|CheckMenuItem)\s*\(\s*' + LIT + r'\s*,\s*(' + LIT + r')', l):
                add("sysarg", rel, i, m.group(1))
        # options: the lines of getSysArgRadioMenu's list, up to its closing ])
        whole = "\n".join(code)
        for call in re.finditer(r"getSysArgRadioMenu\s*\(", whole):
            start = whole.index("[", call.end()); depth = 0; k = start
            while k < len(whole):  # the list: from its [ to the matching ], strings skipped
                c = whole[k]
                if c == '"':
                    k = re.compile(r'"(?:[^"\\]|\\.)*"').match(whole, k).end(); continue
                depth += c in "[" ; depth -= c in "]"
                if depth == 0: break
                k += 1
            body = whole[start:k]
            for m in re.finditer(r'(%\[[^\]]*\])|"((?:[^"\\]|\\.)*)"', body):
                if m.group(1): continue  # a dictionary item: its caption: is counted by the existing rules
                mm = re.match(r"\s*\*?\s*[^:\s][^:]*:([^:]*)", m.group(2))
                if mm: add("option", rel, whole.count("\n", 0, start + m.start()) + 1, mm.group(1).strip())
        # joined literals as a whole display value
        for i, l in enumerate(code, 1):
            for m in re.finditer(r'(?:\b(?:caption|title|hint|message)\s*[=:])\s*(' + LIT + r'(?:\s*\+\s*' + LIT + r')+)\s*[,;)\]}]', l):
                add("joined", rel, i, m.group(1))
        # message maps
        i = 0
        while i < len(code):
            if re.search(r"\w*MessageMap\s*=\s*%\[", code[i]):
                j = i
                while j < len(code) and not re.match(r"\s*\];", code[j]):
                    for m in re.finditer(r'(?:^|[,\[%]\s*|\s)(\w+)\s*:\s*(' + LIT + r')\s*(?=[,\]])', code[j]):
                        if m.group(1) not in ("message", "caption", "title", "hint"): add("msgmap", rel, j + 1, m.group(2))
                    for m in re.finditer(r'\breturn\s+(' + LIT + r')\s*;', code[j]):
                        add("msgmap", rel, j + 1, m.group(1))
                    j += 1
                i = j
            i += 1
        # var x = "…"; then shown
        for i, l in enumerate(code):
            m = re.search(r'\bvar\s+(\w+)\s*=\s*(' + LIT + r')\s*;', l)
            if not m: continue
            name = m.group(1)
            for k in range(i, min(len(code), i + 15)):
                tail = code[k][m.end():] if k == i else code[k]
                if re.search(r'\b(?:inform|messageBox|askYesNo|confirm)\s*\(([^()]*,)?\s*' + name + r'\s*[,)]', tail):
                    add("shown", rel, i + 1, m.group(2)); break
                if re.match(r"\s*function\b", code[k]) and k > i: break
        # buttons and message boxes
        for i, l in enumerate(code, 1):
            for m in re.finditer(r'createButton\s*\(\s*(' + LIT + r')', l):
                add("button", rel, i, m.group(1))
            for m in re.finditer(r'messageBox\s*\(([^;]*)', l):
                for s in re.findall(LIT, m.group(1)):
                    add("button", rel, i, s)

for rule, path, line, text in finds:
    print(f"{rule:7} {path}:{line}: {text[:90]}")
counts = {}
for rule, *_ in finds: counts[rule] = counts.get(rule, 0) + 1
print("counts:", counts, "total", len(finds))

# Probe: inserts check messages before the first message of a Shiina Rio .TXT script, for the in-game checks of
# dev-docs/PHASE-8-SHIINA-RIO.md (milestone 8.0): row width, half-width letters, spaces, line-break candidates,
# characters, names. Risky lines come last, so a line that breaks the game can't hide the others.
#
# Usage: python -I -X utf8 rio_check_lines.py <original.TXT> <output.TXT> [--round 1|2|3|4|5|6|install1|install2]
import sys
import textwrap

FULL_DIGITS = "１２３４５６７８９０"

# Each item is one block of lines; blocks are separated by a blank line, like the game's own messages.
ROUND1 = [
    # 1. Row width: where the engine breaks 100 half-width digits, and how many rows the window shows.
    ["1234567890" * 10],
    # 2. The same with 50 full-width digits: is a half-width digit half as wide?
    [FULL_DIGITS * 5],
    # 3. An English sentence: does the engine split words at the edge?
    ["C3 The quick brown fox jumps over the lazy dog, then keeps running far past the edge of this window "
     "to show where the engine breaks an English line."],
    # 4. Spaces: markers every 20 columns. Compared with check 1, this shows whether spaces that fall at the
    #    start of a row are kept.
    ["a" + " " * 19 + "b" + " " * 19 + "c" + " " * 19 + "d" + " " * 19 + "e" + " " * 19 + "f"],
    ["     C4b five spaces before this text."],
    # 5. Two message lines in a row, with no blank line between: one message or two?
    ["C5 first of two lines with no blank line between them.", "C5 second of the two lines."],
    # 6. Line-break candidates, one per message.
    ["C6a before\\nafter (backslash n)"],
    ["C6b before_nafter (underscore n)"],
    ["C6c before_rafter (underscore r)"],
    # 7. Characters.
    ["C7a commas, slash / bang! colon: question? quotes \"double\" 'single' (parens) [brackets] {braces} "
     "#hash %percent &and *star +plus =equals @at ~tilde -dash ."],
    ["C7b underscore _ dollar $ semicolon ; backslash \\ caret ^ pipe | backquote ` end."],
    ["C7c “curly double” ‘curly single’ …ellipsis ―bar"],
    # 8. Dialogue: Japanese brackets around English, and ASCII quotes long enough to wrap.
    ["【Shinkuro】", "「C8a Japanese brackets around English text.」"],
    ["【Shinkuro】", "\"C8b ASCII quotes around English, long enough to wrap onto a second row, so the indent of "
     "the following rows shows.\""],
    # 9. Names: a long one, and the ',1' form the game uses for shouted lines.
    ["【A Rather Long English Speaker Name】", "\"C9a a long speaker name.\""],
    ["【Luna】,1", "\"C9b a line whose speaker line ends in ,1!\""],
    # 10. Risky line starts, last: a comment (should vanish), a bracket, a dollar.
    [";C10a this line starts with a semicolon and should not show."],
    ["C10a-check the line before this one starts with a semicolon."],
    ["【C10b this line starts with an opening bracket."],
    ["$C10c this line starts with a dollar sign."],
    ["C10-end the checks are over; the game's own text follows."],
]


def rows(text, width=48):
    """Breaks text into rows of at most `width` columns, joined with the engine's line-break code."""
    return "_r".join(textwrap.wrap(text, width))


def name_check(name, size):
    if len(name.encode("cp932")) != size:
        raise SystemExit(f"'{name}' isn't {size} bytes.")
    return [f"【{name}】", f"\"N{size} a speaker name of {size} bytes.\""]


SYMBOLS = [("asterisk", "*"), ("plus", "+"), ("equals", "="), ("at", "@"), ("tilde", "~"), ("hyphen", "-"),
           ("braces", "{x}"), ("underscore and space", "_ "), ("dollar", "$"), ("semicolon", ";"), ("caret", "^"),
           ("pipe", "|"), ("backquote", "`"), ("less and greater", "< >")]

# Round 2: what round 1 left open. Stored with zlib, so the first message also checks compressed scripts.
ROUND2 = [
    ["R1 Stored with zlib: compressed scripts work."],
    [rows("R2 Broken into rows by vnt at 48 columns with the line-break code, so no word is split at the "
          "window's edge.")],
    ["R3 row 1 of 4_rR3 row 2 of 4_rR3 row 3 of 4_rR3 row 4 of 4: is this row shown?"],
    ["1234567890" * 6 + "_r" + "1234567890" * 6 + "_rR4 rows of 60 columns: do they fit inside the frame?"],
    *[[f"S{i} {label}: {symbol} end"] for i, (label, symbol) in enumerate(SYMBOLS, 1)],
    ["【Luna】,1", "\"N1 a line whose speaker line ends in ,1!\""],
    name_check("Francisca", 9),
    name_check("Eighteen Byte Name", 18),
    name_check("Twenty-Four Byte Name 24", 24),
    [" ;E1 this line starts with a space and a semicolon."],
    [" $E2 this line starts with a space and a dollar sign."],
    name_check("Thirty-One Byte Name, Really 31", 31),
    ["R-end the checks are over; the game's own text follows."],
]

SPLIT_SAMPLE = ("P1 This translation is too long for three rows, so vnt splits it: the first three rows show here, "
                "and the rest comes with the next click, under the same name. P2 This is the rest of the same line, "
                "shown after one more click, and the name plate should still say Shinkuro.")

# Round 3: what round 2's crash left out, and the split-message design. Riskiest checks last.
ROUND3 = [
    ["T1 Round 3: symbols one per message, a split line, then speaker names."],
    *[[f"S{i} {label}: {symbol} end"] for i, (label, symbol) in enumerate(SYMBOLS, 1)],
    # A translation longer than 3 rows, split into two messages; the speaker line is repeated.
    *[["【Shinkuro】", "_r".join(part)] for part in (lambda r: [r[:3], r[3:]])(textwrap.wrap(SPLIT_SAMPLE, 48))],
    ["【Luna】,1", "\"N1 a line whose speaker line ends in ,1!\""],
    name_check("Francisca", 9),
    name_check("Eighteen Byte Name", 18),
    [" ;E1 this line starts with a space and a semicolon."],
    [" $E2 this line starts with a space and a dollar sign."],
    name_check("Twenty-Four Byte Name 24", 24),
    name_check("Thirty-One Byte Name, Really 31", 31),
    # A 60-column row in a short message: a crash here means a row limit, not a message-length one.
    ["1234567890" * 6 + "_rL1 one 60-column row in a short message."],
    ["T-end the checks are over; the game's own text follows."],
]

# Round 4: round 3 without the symbols already seen; S7 (braces) crashed the game.
ROUND4 = [
    ["T1 Round 4: symbols S8 to S14, a split line, then speaker names."],
    *[[f"S{i} {label}: {symbol} end"] for i, (label, symbol) in enumerate(SYMBOLS, 1) if i >= 8],
    *ROUND3[1 + len(SYMBOLS):],
]

# Round 5: S1-S6 again, each alone and between letters, then round 4's unanswered checks (all known not to crash).
ROUND5 = [
    ["T1 Round 5: six symbols again, each alone and between letters."],
    *[[f"S{i} {label}: {symbol} and a{symbol}b end"] for i, (label, symbol) in enumerate(SYMBOLS[:6], 1)],
    ["T2 The rest repeats round 4's open checks: a split line, Luna, a space before a semicolon, a long name."],
    *ROUND3[1 + len(SYMBOLS):3 + len(SYMBOLS)],  # the split line, in two messages
    ["【Luna】,1", "\"N1 a line whose speaker line ends in ,1!\""],
    [" ;E1 this line starts with a space and a semicolon."],
    ["E1-check: the line before this one started with a space and a semicolon."],
    name_check("Thirty-One Byte Name, Really 31", 31),
    ["T-end the checks are over; the game's own text follows."],
]

# Round 6: ways to write the characters the game drops (* + @ ~), one way per message, riskiest last.
DROPPED = "*+@~"


def escape_check(tag, label, write):
    return [f"{tag} {label}: " + " ".join(f"a{write(c)}b" for c in DROPPED) + " end"]


ROUND6 = [
    ["T1 Round 6: ways to write * + @ ~, which the game drops."],
    escape_check("X0", "plain", lambda c: c),
    escape_check("X1", "doubled", lambda c: c * 2),
    escape_check("X2", "tripled", lambda c: c * 3),
    escape_check("X3", "backslash", lambda c: "\\" + c),
    escape_check("X4", "full width", lambda c: chr(ord(c) + 0xFEE0)),  # ＊＋＠～
    escape_check("X5", "underscore", lambda c: "_" + c),
    ["T-end the checks are over; the game's own text follows."],
]

# Install tests: one message each, to see which patch the game loaded. No file names: an underscore followed by
# a letter (as in BR_T.WAR) is a code, and a first version that named BR_T.WAR.BAK showed only in the backlog.
INSTALL1 = [["I1 Install test 1: the original archive is now the .BAK file, and this patch was moved in."]]
INSTALL2 = [["I2 Install test 2: this updated patch replaced the first one, and the .BAK file was kept."]]

ROUNDS = {"1": ROUND1, "2": ROUND2, "3": ROUND3, "4": ROUND4, "5": ROUND5, "6": ROUND6,
          "install1": INSTALL1, "install2": INSTALL2}


def main():
    source, output = sys.argv[1:3]
    checks = ROUNDS[sys.argv[4]] if sys.argv[3:4] == ["--round"] else ROUND1
    raw = open(source, "rb").read()
    lines = raw.decode("cp932").split("\r\n")

    # The first message line: not blank, not a comment, command or speaker.
    first = next(i for i, line in enumerate(lines) if line.strip() and line.lstrip()[0] not in ";$【")
    block = []
    for check in checks:
        block.extend(check)
        block.append("")
    patched = lines[:first] + block + lines[first:]
    data = "\r\n".join(patched).encode("cp932")
    open(output, "wb").write(data)
    print(f"{output}: {len(checks)} checks inserted at line {first + 1}, {len(data)} bytes")


if __name__ == "__main__":
    main()

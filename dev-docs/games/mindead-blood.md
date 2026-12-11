# MinDeaD BlooD

The first game on SystemNNN, Black Cyc's engine, and vnt's first look at it. It was evaluated on 2026-12-12, before
any code: vnt doesn't support the engine yet. Findings come from Python probes and a proof of concept that rebuilt
the game's files and was checked in the running game, on a copy of the game. The plan built on them is
[PHASE-10-SYSTEMNNN.md](../PHASE-10-SYSTEMNNN.md).

Leads from VNTools' README (read on 2026-12-12, see the plan's References) are marked as such: they come from
another game and are unchecked here, except where a probe of this game's files is cited.

| | |
|---|---|
| Title | MinDeaD BlooD Complete Edition ～支配者の為の狂死曲～ (Black Cyc) |
| Location | Not in the game map yet: `GameMapTests` accepts only the engines vnt has, so the entry comes with the engine (10.1). The checks used a copy in the repo's `games/` folder. |
| Engine | SystemNNN, Black Cyc's engine (`bloodv7.exe`, a 32-bit build from 2010, not packed), an 800×600 window |
| Archives | None for text: scripts and settings are loose files. Pictures are in `.gtb`/`.gpk` packs. |
| Script system | 40 compiled `.spt` scripts, 28 with text: 38,285 messages, 1,143,846 characters |

## Files in the game folder

| Folder | Files | Contents |
|---|---|---|
| `spt\` | 40 `.spt`, 12 `.xtx`, `scene.dat`, `var.fxf` | **The story** and the game's lists (`project.xtx` lists the scripts) |
| `init2\` | 34 `.fxf` | Interface settings: positions, fonts, and a few strings |
| `dwq\` | 6 `.gtb` + `.gpk` pairs | Pictures: `bg0`, `ev0`, `sc0`, `sm0`, `sys0` (the interface), `ta0` |
| `nya\` | 4 `.xtx` | The Complete Edition's lists: music room titles, config sounds, scene voices |
| `cdvaw\`, `vaw\`, `wgq\`, `movie\` | 198 `.vtb` + `.vpk` pairs, 2, 76, 1 `.wmv` | Sound and the movie; not looked at |
| The root | `bloodv7.exe`, `nnnConfig2.exe` | The game, and its settings program (in Japanese) |

- **The game reads the folder it's started from:** the copy showed every change made to it. No registry lookup, unlike
  Shiina Rio.
- **Settings and saves** are in the user's Documents (`blackcyc\MDB_CE_savefiles\sav\`, `sysfile.sav` for the
  settings), shared by every copy of the game. Window or full screen is chosen in `nnnConfig2.exe`. The copy's
  first start went full screen at 800×600 and changed the display mode; Alt+Enter closed the game.

## Scripts (`.spt`)

- **Scrambled:** every byte is XORed with `0xFF`.
- **Records:** unscrambled, a file is a chain of records, each `[size in dwords][tag words…]`. Walking the chain
  ends exactly at the end of all 40 files.
- **The header** is the first record: 0x20 dwords with `SPTHEADER0` at 0x30, or 0x14 dwords in the 6 files without
  text. Its fields, with addresses in dwords from the file's start:
  - **0x10, 0x14:** the text count and the text table's address
  - **0x18, 0x1C:** the symbol count and the symbol table's address
  - **0x20, 0x24:** a count and the type-3 table's address
  - **0x40, 0x44, 0x48, 0x50, 0x54, 0x58:** the addresses of the sections; **0x5C:** the file's end
- **Data sections** are records tagged `0x66660001 0x55550002 0x4444000k`:
  - **Type 2, the text:** a table of absolute addresses, then the strings in table order, each NUL-terminated and
    padded to 4 bytes.
  - **Type 1, the symbols:** the same layout. Labels, file names, variables and the choice options: 37,435 in all.
  - **Type 3:** tables of code addresses. **Types 4–8:** small tables.
  - **The padding isn't zeros:** the compiler left garbage after each NUL. A rebuild that rewrites unchanged strings
    with zero padding differs from the original in 39 of 40 files, so unchanged strings keep their original bytes.
- **The code refers to text and symbols by index only:**
  - **Messages:** `66660006 22220001 <text> <message number> 0`, 37,855 of them. `22220002` (85) and `22220003`
    (345) have the same form. Together they are 38,285, one per text.
  - **Choices:** `66660006 22220006 <count> [prompt] <symbol…> <choice number> 0 0 0 <has prompt>`: 41 choices
    with 93 options.
  - **Others seen:** `33330051` labels, `a000007b`/`a000007d` braces, `55560002` conditions (with postfix
    expressions: `0x8…` variables, `0x9…` constants, `0xa5…` operators), `55560009` jumps and calls.
- **Rebuilding:** since the code uses indexes, longer text moves only what follows the text and symbol sections.
  The fixes are the header's addresses past the text and the symbol table's own addresses. No address-like word
  was found after the symbol section.

## Story text

- **Where:** 28 scripts. The largest are `a01.spt` (3,473 texts), `a022.spt`, `a02.spt`, `a03.spt` and `auto.spt`.
- **Speaker names** are the message's first line: `名前\r\n「…」\r\n`. vnt finds 218 names on 19,157 messages; the
  most frequent are しずる (4,130), 麻由 (2,425) and 悠香 (1,509). The first survey counted 220 on 19,159: it also
  took a row followed by an empty row, and one narration row followed by speech (`途端に周囲からブーイングの嵐が
  巻き起こり、`), which vnt skips for its `、`.
- **No row boundary has ASCII on both sides** in the game's text, so vnt keeps such breaks as `\n` when it reads a
  patch's English back, and joins the Japanese rows directly.
- **No second row starts with ASCII** either, which lets vnt read a name in front of English in a patch.
- **Lines are broken by hand** with `\r\n`. Counting full-width characters as 2 columns, nearly all are under 50
  columns (1,154 lines of 50–59, 7 longer).
- **Rows:** after the name, 20,547 texts have 1 line, 16,047 have 2, 1,687 have 3 and 4 have 4.
- **Codes:** colour codes such as `%#黄` (seen in choice options).
- **`#` codes (VNTools):** `#` starts a code in SystemNNN text: `#姓` and `#名` insert the player's name, `#［…#］`
  is ruby, `#強` is emphasis, `#０`–`#９` are colours. A `#` that starts no code breaks the line, so a translation's
  own `#` must become `＃`. Which codes this game's text uses isn't surveyed yet.

## Choices

- **Stored as symbols:** each option is a symbol, named by index in a `22220006` record. The other symbols are
  names the code looks up and must not change, so only the options referenced there are text.
- **In the control part:** every choice record comes before the first message record of its script (`a01.spt`: the
  choices at 0x410–0xD14, the messages from 0x102E), so the file's order doesn't say which message a choice follows.
  vnt lists a script's choices after its messages.
- **Proof of concept:** six options of `op.spt` rebuilt in English re-read correctly, but none was seen in the
  game. `op.spt`'s first choice is in a part of the script a first playthrough doesn't reach: replacing the jump
  before it with a label didn't bring it on screen.

## Interface settings (`.fxf`)

- **Format:** `key value` lines, scrambled with `0xFF` like the scripts.
- **`printmessage.fxf`:** `fontSize 22`, `space 1`, `windowMessageNumber 5`, `printX 112`, `printY 450`,
  `nextY 30`, `nameLengthMax 8`.
- **`backlog.fxf`:** its own `fontSize 22`, `printX 113`, `nextX 30`, `nextY 30` and `printLines 14`, and two strings:
  `barMessage` (a rule of `―`) and `firstMessage1`, the header `・・・世界は、血と欲に満ちている・・・`. Each string
  starts with a tab and a colour (`#赤`, `#朱`).
- **`selectmessage.fxf`:** the choices' layout, and the label choices get in the backlog.
- **`mainControl.fxf`:** the window title.
- **A value ends at its first ASCII space:** the backlog header written as `...The world is full of blood and
  lust...` showed as `...The`.
- **Spaces as `?` (VNTools):** a space inside a value is written `?`, so the header would be
  `...The?world?is?full?of?blood?and?lust...`. Unchecked.
- **No `init\` folder:** the engine reads `init2\*.fxf` in place of `init\*.xtx` when there is one (VNTools); this
  game has only `init2\`.

## Lists (`.xtx`)

Plain Shift-JIS, mostly comma-separated:

- **`charaname.xtx`** (199 lines): voice code to name (`mu,麻由`). It probably ties names to voices (the config has
  per-character voice settings), so it must follow the translated names; unchecked.
- **`nya\listenbgmlist.xtx`:** the music room's 38 titles.
- **`bgmlist.xtx`, `selist.xtx`, `nya\configse.xtx`, `nya\systemse.xtx`:** names of the music and sounds, which look
  like the developers' own. Whether ASCII in them is safe is unchecked.
- **`cutinChara.xtx`, `namecol.xtx`:** template rows (`きゃら１`, `なまえ１`), probably unused.

## Pictures (`.gtb`/`.gpk`)

- **`.gtb`, the index:** a count, the names' offsets, the entries' offsets, then the names.
- **`.gpk`, the entries,** back to back. Each has a 64-byte header, then its data:
  - **0x00:** the type (`PNG `, `JPEG`, …)
  - **0x10–0x1F:** crop margins
  - **0x20:** the data's size; **0x24, 0x28:** width and height
  - **0x30:** `PACKTYPE=x`: 0 BMP, 2A BMP with a mask, 3A PACKBMP with a mask, 5 JPEG, 7A JPEG with a mask, 8A PNG
- **GARbro opens them** (VNTools), and the voice packs (`.vtb`/`.vpk`) too.
- **Counts:**

  | Pack | Entries | Types |
  |---|---|---|
  | `bg0` | 135 | 114 JPEG, 14 PNG, 7 BMP |
  | `ev0` | 698 | 659 JPEG, 35 PNG, 4 BMP |
  | `sc0` | 101 | 101 BMP |
  | `sm0` | 131 | 103 BMP, 28 PNG |
  | `sys0` | 325 | 137 PNG, 137 PACKBMP + mask, 20 BMP + mask, 16 BMP, 15 JPEG |
  | `ta0` | 696 | 604 JPEG + mask, 51 PNG, 39 PACKBMP + mask, 2 BMP + mask |

- **The Complete Edition's interface** is 133 `ta_md7_*` PNG pictures in `sys0` (and 3 in `ta0`). Many have
  Japanese drawn in: title buttons (6), the system menu (12), config buttons (56), dialogs, save and load, the
  gallery (8), the backlog.
- **Older interface pictures** in `sys0` (PACKBMP: `ta_title_bt`, `ta_sysmenu_bt`, `ta_dialog`, …) may be the
  original edition's. Others belong to the game's own screens: area selection (`ta_area_bt`, `ta_area_sym`),
  results (`ta_resultchara`), the days left (`ta_day_moon`). Which of them the Complete Edition shows is unchecked.
- **Text in `ta0`:** `ta_end3mes*` (59) and `ta_end4mes*` (34), JPEG with a mask, look like ending messages; the
  `ta_*staff*` entries are staff rolls. Unchecked.
- **Letters as pictures:** `nekofont`, `spfont`, `ta_font*`, `ta_fontdata*`, `ta_mg_font*`, probably digits and a
  mini game's letters. Unchecked.

## How the game draws text

- **Windows fonts:** `CreateFontA` and `TextOutA`, with MS Mincho or MS Gothic (chosen in `nnnConfig2.exe`).
- **Every character gets a full-width cell,** so English at `space 1` is spread out, one letter per cell. VNTools'
  README explains why: in the default text mode, `codeByte 2`, the engine turns each ASCII character into its
  full-width form (`a` → `ａ`).
- **Single-byte mode, a lead:** in `codeByte 1`, the README says, the engine draws ASCII half-width with an ANSI
  font (`defaultFont`), so about twice as many letters fit, and only ASCII is allowed.
  - **This game's program reads the setting:** `bloodv7.exe` holds `codeByte` among the game settings, beside
    `defaultFont`, `fontWeight`, the ruby settings and `userFontNumber`/`userFont%dFileName`. `game.fxf` doesn't set
    it, so the game runs in mode 2.
  - **An older build:** it lacks the newer builds' `gothicFontName`, `minchoFontName`, `rightShift1Byte` and
    `useDirect2D`. Whether its mode 1 draws English well is unchecked.
- **`space` narrows it:** in `printmessage.fxf`, `space -10` gives about 48 columns per row and `space -11` about 52.
  English in monospaced Mincho reads normally. No change to the program is needed.
- **No wrapping:** the engine breaks rows only where the text has `\r\n`.
- **Five rows:** the window shows 5 rows (`windowMessageNumber 5`), the name taking the first; a 6th row isn't
  drawn.
- **Vanishing periods:** at a negative `space`, a `.` right after a letter or digit isn't drawn (`end.` shows as
  `end`, `a.b` as `a b`), at a row's end too, and a full-width `．` neither. A `.` after a space or another `.` is
  drawn, and so are `, ! ? ; : '`. At `space 1` every period was drawn.
- **The backlog** ignores `space -10` in `backlog.fxf`: it stays about 23 px per character, and draws every period.

## Proof of concept (2026-12-12)

Python scripts in the session's scratchpad (not kept; the formats above are what they knew). Each round built the
changed files from the install's originals into the copy, started the copy, and looked through screenshots, with
the mouse and keys driven by the script.

| Round | Changes | Seen in the game |
|---|---|---|
| 1 | `op.spt`: 6 texts and 6 choice options in English, longer than the originals. `sys0`: the title button `ta_md7_title01` recoloured, re-encoded as a PNG of another size. | The English, one letter per full-width cell, periods drawn. The button in its new colour. |
| 2 | `space -11` in `printmessage.fxf`; the texts rewrapped; a jump replaced with a label to reach the first choice | Normal spacing, about 52 columns. Periods after letters missing. The choice not reached. |
| 3–4 | `space -10`; a column ruler and punctuation samples; `space -10` and an English header in `backlog.fxf` | 48 columns and 5 rows. The period rule above. The backlog still wide, its header cut at the first space. |

- **Round trip:** all 40 scripts rebuild byte for byte when unchanged. A rebuild with longer strings reads back
  with the same strings, and every other record unchanged. An unchanged rebuild of `sys0` is byte for byte too.
- **Afterwards:** the copy's changed files were put back from the install, checked by hash.

## What vnt needs

The whole engine: a new project for scripts, settings, lists and picture packs, a patch of loose files, and the
spacing setting. See [PHASE-10-SYSTEMNNN.md](../PHASE-10-SYSTEMNNN.md).

## Not checked yet

- **Single-byte mode:** `codeByte 1` in `game.fxf`: half-width English, every period, and how many columns.
- **Choices on screen:** needs a save at a choice.
- **The vanishing periods,** if single-byte mode doesn't fix them: the engine's message drawing code (its source is
  public) should say why. Otherwise another `space`, MS Gothic, or a stand-in character.
- **The backlog's spacing:** which setting narrows it.
- **Names and voices:** whether translated speaker names still play their voices, and what `charaname.xtx` does.
- **Spaces in `.fxf` strings:** whether `?` keeps a value whole.
- **ASCII in the `.xtx` lists.**
- **Choice layout:** `selectmessage.fxf` with English options.
- **Pictures:** whether an entry can change type (a JPEG with a mask written back as a PNG), and which old pictures
  the Complete Edition shows.
- **`nnnConfig2.exe`:** its font choice, and its own Japanese text.

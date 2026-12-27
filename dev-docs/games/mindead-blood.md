# MinDeaD BlooD

The first game on SystemNNN, Black Cyc's engine. It was evaluated on 2026-12-12 with Python probes and a proof of
concept that rebuilt the game's files and was checked in the running game, on a copy of the game. vnt's support
(phase 10, [PHASE-10-SYSTEMNNN.md](../PHASE-10-SYSTEMNNN.md)) was built on those findings and checked in the game
the same day with its own patches: see [vnt in the game](#vnt-in-the-game-2026-12-12).

Leads from VNTools' README (read on 2026-12-12, see the plan's References) are marked as such: they come from
another game. Each says whether this game or the engine's source bore it out.

| | |
|---|---|
| Title | MinDeaD BlooD Complete Edition ～支配者の為の狂死曲～ (Black Cyc) |
| Location | In the game map (`mindead-blood`). The checks used a copy in the repo's `games/` folder. |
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
- **Codes:** `#` and the next character. The game's text uses `#赤` (red), `#朱` (vermilion), `#黄` (yellow) and
  `#心` (pink), and `%#黄` before a choice's question. VNTools lists more (`#姓`, `#名`, ruby, `#強`), which this
  game doesn't use.
- **Codes in single-byte mode:** the engine reads one byte after `#`. Colours are `B U R P G C Y W O`, and `h` is
  pink (the backlog's `Choice` entry shows it); an unknown code drops `#` and one byte, so `#心` shows as `S`. vnt writes the game's codes as `#R`, `#O`
  (the nearest to vermilion), `#Y` and `#h`. The mode can't show `#` itself.

## Choices

- **Stored as symbols:** each option is a symbol, named by index in a `22220006` record. The other symbols are
  names the code looks up and must not change, so only the options referenced there are text.
- **In the control part:** every choice record comes before the first message record of its script (`a01.spt`: the
  choices at 0x410–0xD14, the messages from 0x102E), so the file's order doesn't say which message a choice follows.
  vnt lists a script's choices after its messages.
- **Proof of concept:** six options of `op.spt` rebuilt in English re-read correctly, but none was seen in the
  game. `op.spt`'s first choice is in a part of the script a first playthrough doesn't reach: replacing the jump
  before it with a label didn't bring it on screen.
- **The prologue's choices show only on a replay:** with vnt's test patch the choice case went into `op.spt`'s
  first choice, and a new game played through the prologue without showing it.
- **How control reaches a choice:** the control part is code under labels (`33330051` records, each named by a
  symbol such as `★★★Ａ１しずる・１３選択肢`). The type-3 table holds each label's address, and `55560009 <n> <id>`
  calls the label at entry `n` (`55560007` seems to return). The script's top tests story variables and calls the
  event they select, so when a choice comes depends on the story's state.
- **On screen (round E):** a question and its options are drawn in the message window, one row each, in the
  message font. An option has the same 48 columns as a message row; `validate` reports a longer one.
- **Showing a choice first, for a test:** one word changed in each script. In `op.spt`, the test of variable
  `0xc8` (set after the opening) before `gosub` "ＯＰ選択肢" (`@0x96`, `90000001` → `90000000`) makes a new game ask
  "Watch the opening?". In `a01.spt`, the top's `gosub` to the trial-version check (`@0x25`, entry `0x18`) pointed
  at entry `3`, the label of the first choice, which then shows as soon as the script starts. Not something vnt
  does: it skips the story's own setup.

## Interface settings (`.fxf`)

- **Format:** `key value` lines, scrambled with `0xFF` like the scripts. Some files indent their lines with tabs
  (`config.fxf`), and a key can appear twice (`nameWindowMessage` in `config.fxf`).
- **Read as words, not lines** (the engine's source): the file is split at spaces, tabs, commas and line breaks,
  and the words are paired as key and value. A word is at most 127 bytes; a longer one stops the reading. There is
  no quoting, escape or comment syntax.
- **`printmessage.fxf`:** `fontSize 22`, `space 1`, `windowMessageNumber 5`, `printX 112`, `printY 450`,
  `nextY 30`, `nameLengthMax 8`.
- **`backlog.fxf`:** its own `fontSize 22`, `printX 113`, `nextX 30`, `nextY 30` and `printLines 14`, and two strings:
  `barMessage` (a rule of `―`) and `firstMessage1`, the header `・・・世界は、血と欲に満ちている・・・`. Each string
  starts with a tab and a colour (`#赤`, `#朱`).
- **`selectmessage.fxf`:** the choices' layout, and the label choices get in the backlog.
- **`mainControl.fxf`:** the window title.
- **One word on screen:** the heading written as `...The_world_is_full_of_blood_and_lust...` shows its
  underscores. This build has no setting that turns a character into a space (no `messageReplaceChara`).
- **A value ends at its first ASCII space or comma:** the backlog header written as `...The world is full of
  blood and lust...` showed as `...The`, and the words after it become keys and values of their own.
- **Spaces as `?` (VNTools):** not borne out. The engine's reader replaces no character, so vnt writes `_` for a
  space and `validate` asks for one word.
- **The text the engine draws:** 8 values with Japanese, which single-byte mode would show as garbage, so vnt
  offers them as interface lines: `backlog.fxf` `barMessage` and `firstMessage1`, `config.fxf` `windowMessage1`,
  `windowMessage3`, `windowMessage4` and `nameWindowMessage`, `listenBGM.fxf` `cannotMusicName`, and
  `selectmessage.fxf` `backlogMessage` (`#心選択肢`, the backlog's entry for a choice). Whether the `config.fxf`
  texts are drawn wasn't seen: the settings screen is a picture.
- **No `init\` folder:** the engine reads `init2\*.fxf` in place of `init\*.xtx` when there is one (VNTools); this
  game has only `init2\`.

## Lists (`.xtx`)

Plain Shift-JIS, mostly comma-separated:

- **`charaname.xtx`** (199 lines): voice code to name (`mu,麻由`), probably for the config's per-character voice
  settings. Voices don't need it: they play with English names (see below).
- **`nya\listenbgmlist.xtx`:** the music room's 27 tracks, one per line (`櫻舞う,yu-ka_s,1,59,@,@,@,@`): the
  title, the music file, minutes and seconds, then a stand-in title and the conditions for listing it (the engine's
  source). The engine reads the file as words, 8 per track, like the settings, so a title can't hold a space. The
  last line has a word too many (`bgm34,25,1,59`), harmless as no track follows. `listenBGM.fxf` draws the titles as
  text (`messageFontSize 18`, a colour, `musicNamePrintX 50`), 8 at a time (`musicPrintNumber 8`); this build has
  no `replaceChara`, the newer builds' setting that shows a character as a space in single-byte mode.
- **`bgmlist.xtx`, `selist.xtx`, `nya\configse.xtx`, `nya\systemse.xtx`:** names of the music and sounds, which look
  like the developers' own. Whether ASCII in them is safe is unchecked.
- **`cutinChara.xtx`, `namecol.xtx`:** template rows (`きゃら１`, `なまえ１`), probably unused.

## Pictures (`.gtb`/`.gpk`)

- **`.gtb`, the index:** a 32-bit count, the names' offsets, the entries' offsets, then the names, NUL-terminated
  Shift-JIS. The names are stored out of order; the entries' offsets start at 0 and climb with no gaps, so an
  entry's length is the next offset less its own (or to the end of the pack).
- **`.gpk`, the entries,** back to back. Each has a 64-byte header, then its data:
  - **0x00:** the type, padded with spaces (`PNG`, `JPEG`, `BMP`, `BMP+MASK`, `PACKBMP+MASK`, `JPEG+MASK`). Nine
    BMP entries of `sys0` have a note there instead, `IF PACKTYPE==0  CUT THIS 64 BYTETHEN REMAKE BMP`, running to
    0x2F; their width and height at 0x24 and 0x28 are still binary.
  - **0x10–0x1F:** four numbers: zeros for PNG and JPEG, margins and positions for the masked kinds
  - **0x20:** the data's size (spaces for BMP, whose data is the rest of the entry); **0x24, 0x28:** width and
    height
  - **0x30:** `PACKTYPE=x`: 0 BMP, 2A BMP with a mask, 3A PACKBMP with a mask, 5 JPEG, 7A JPEG with a mask, 8A PNG
  - **After the data:** a PNG or JPEG entry ends with its data. A masked entry has its mask after it, compressed:
    `ta_bgm_bt01a`, a 201×98 BMP with a mask, has 1,544 bytes of mask after its 59,246-byte BMP.
- **vnt rebuilds all six packs byte for byte** when nothing changes (`GpkPack`, checked by SHA-256 in
  `MindeadBloodTests`). A changed picture moves the entries after it, and the index gets new offsets.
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

- **The interface pictures, as vnt picks them:** all 325 of `sys0`, and 43 the interface names from other packs:
  the words of every `init2\*.fxf` (a folder prefix such as `sys\` dropped) and the symbols of the back script
  `backlog.fxf`, `config.fxf` and `listenBGM.fxf` name (`backScriptName md7_backscript`). That is 17 of `bg0`
  (among them `bg_md7_config1`, the settings screen with its labels drawn in), 2 of `ev0` and 24 of `ta0`; a
  separate probe of the same files found the same 43. `bg_ce_main01`–`03` in `bg0` are story pictures no setting
  names. vnt offers all 368: the 173 stored as PNG or JPEG as they are, and as PNG the 179 with a mask (137 packed
  BMP and 20 BMP in `sys0`; 8 packed BMP, 2 BMP and 12 JPEG in `ta0`), the mask as alpha, and the 16 plain BMPs of
  `sys0`.
- **Masked pictures, as the packs store them:** rows top first in the file, whatever the BMP header's height says
  (the engine ignores its sign), for packed pictures, masks and BMPs with a mask alike. For all 179 interface
  pictures the mask's empty edges are the header's margins, and the text in `ta_dialogbt01` and `ta_bgm_bt00` reads
  upright. The BMPs with a mask are 24-bit, each pixel red, green, blue (the reverse of an ordinary BMP: the
  engine's `LoadDWQData` reads them so, and the game draws the title logo red that way, blue the ordinary way);
  palettes are ordinary. The JPEGs are baseline 4:4:4 with restart markers. The details are in the phase plan's
  [Masked pictures](../PHASE-10-SYSTEMNNN.md#masked-pictures-from-the-engines-source).
- **Plain BMP entries are read the same way** (`PACKTYPE=0`): rows top first, whatever the height's sign, and a
  24-bit pixel red first. The 16 of the interface, all in `sys0`, are 8-bit with a palette, so only their rows
  differ from an ordinary BMP: ten give a positive height, so an image editor would open them upside down, while
  `area_effect01`–`06` give a negative one. Read top first, `old` and `bad` show `Old Data` upright and `spfont24`
  its symbols (a heart, a drop, a cat); a probe of our own agrees for all 16. vnt offers them as PNG and writes an
  opaque edit back as a 24-bit BMP entry in the engine's order. Nine have the note `IF PACKTYPE==0  CUT THIS 64
  BYTETHEN REMAKE BMP` for a header; `spfont24` and the `area_effect` ones have `BMP` with the width and height.
  No settings file or script names any of them, so none was checked in the game. See the phase plan's
  [Plain BMPs](../PHASE-10-SYSTEMNNN.md#plain-bmps).
- **Which masked pictures the Complete Edition draws:** the settings name only four (`ta_selectmes01`, the
  choices' cursor, in `selectmessage.fxf`; `ta_card`, `ta_congra` and `ta_title_bt99` for the mini game and the
  scene selection). The scripts name more: `title.spt` the logo `ta_title_pt18` (a BMP with a mask) and the
  copyright line `ta_title_pt19` (a JPEG with a mask), `op.spt` the logo too, `bgm.spt`, `cgview.spt` and
  `sceneview.spt` the gallery's `ta_bgm_pt*`, `ta_cg_pt*` and `ta_scene_pt*`. The music room's buttons aren't
  masked: `listenBGM.fxf` names PNGs (`ta_md7_bgm_play01` …), and the older `ta_bgm_bt00` set (a packed BMP with a
  mask) isn't shown.
- **The Complete Edition's interface** is 133 `ta_md7_*` PNG pictures in `sys0` (and 3 in `ta0`). Of them 27 have
  Japanese drawn in; [Interface in English](#interface-in-english-2026-12-27) lists them.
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
  README explains why, and the game bore it out: in the default text mode, `codeByte 2`, the engine turns each ASCII
  character into its full-width form (`a` → `ａ`). A cell is `fontSize` + `space` pixels.
- **Single-byte mode** (`codeByte 1` in `game.fxf`, which the game doesn't set; `bloodv7.exe` reads it): one byte
  per character, drawn narrow in Consolas. A cell is `fontSize` / 2 + `space`: 12 pixels, 48 columns in the 576
  pixels of the window, at the game's own spacing. Every period is drawn, and so is the backlog, narrow too.
  - **Only ASCII:** Japanese, in a script or a settings value, shows as garbage, and `#` starts a code.
  - **An older build:** it lacks the newer builds' `gothicFontName`, `minchoFontName`, `rightShift1Byte` and
    `useDirect2D`, but its mode 1 works.
- **`space` narrows mode 2:** in `printmessage.fxf`, `space -10` gives 48 columns per row and `space -11` about 52.
  English in monospaced Mincho reads, but see the periods below.
- **No wrapping:** the engine breaks rows only where the text has `\r\n`.
- **Five rows:** the window shows 5 rows (`windowMessageNumber 5`), the name taking the first; a 6th row isn't
  drawn.
- **Vanishing periods, in mode 2:** at a negative `space`, a `.` right after a letter or digit isn't drawn or merges
  into it (`end.` shows as `end`, `a.b` as `a b`), at a row's end too, and a full-width `．` neither. A `.` after a
  space or another `.` is drawn, and so are `, ! ? ; : '`. Brackets overlap their letters, and a row's last letter
  is cut. At `space 1` every period was drawn.
- **The backlog, in mode 2,** ignores `space -10` in `backlog.fxf`: this build's backlog reads no `space` key, so it
  stays about 23 px per character and its English rows run off the screen.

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

## vnt in the game (2026-12-12)

Test patches built by vnt (`repack --test`, with test lines of our own) were installed in the copy, which a script
drove with clicks and keys, taking screenshots; a Windows audio meter read the voices. A new game opens straight
into `op.spt`: the copy never showed a title screen. Shift skips, `A` is auto, `S`/`L`/`C` open save, load and the
settings.

| Round | Patch | Seen in the game |
|---|---|---|
| A | single-byte mode; vnt's test lines in `op.spt` | Narrow Consolas, every period, 12 px per column. The name on the first row. A row longer than 48 runs past the window. The backlog narrow too, its Japanese heading garbage. |
| B | mode 2 with `space -10`; period samples; `space -10` in `backlog.fxf` | The period rule above, brackets overlapping, a row's last letter cut. The backlog wide, its rows off the screen. |
| C | single-byte mode; voiced lines with English names, the `#心` code, a choice in `op.spt` | Voices play with the English names (peaks 0.053 and 0.185, against 0.000 with the music off). `#心` shows as `S`. The save slot shows a picture and the date. The menus and the settings screen are pictures. The choice didn't appear. |
| D | single-byte mode; codes and a choice in `a01.spt` | Stopped before reaching the choice. |
| E | single-byte mode; English for every choice and question, and the settings texts, through `import`; two one-word test edits (below) | The questions in yellow from `%#Y`, the options in white, every letter whole. A 47-character option ends just inside the window. The backlog: the heading `...The_world_is_full_of_blood_and_lust...` in orange, the red rule of 48 `-` across, each choice as `Choice` in pink, its question, and its options with the one picked in orange. |
| F | round E's lines; `bg_md7_config1` (`bg0`) and `ta_md7_dialog01` (`sys0`) edited as PNG, through `export`, `import` and `repack`; the 27 music titles in English | The settings screen with every label in English, and the quit question in English, both from their rebuilt packs and `.gtb` indexes. The music room's titles drawn as text, eight at a time, underscores shown, `&` and brackets too; the last line's extra word shifts nothing. Titles are centred on a point left of the list's middle (x ≈ 158 − 5 × length), so one over about 23 characters runs past the list's left edge: `Mad_Concerto_for_the_Ruler` (26) by 15 pixels, a 30-character title to 8 pixels from the window's edge. The music room's buttons (Play, Stop, Pause, Close, Back) are English already. The system menu (`データセーブ (S)` …) is a Japanese `sys0` PNG. |
| G | no lines; the title logo `ta_title_pt18` (a BMP with a mask) and copyright line `ta_title_pt19` (a JPEG with a mask) in `ta0` recoloured green with their alpha unchanged, through `export`, `import` and `repack`, written as PNG entries; first `ta_bgm_bt00` in `sys0` | The title screen draws both green, their soft edges and glow over the background, no box. Their opaque pixels sit where the originals' do in an unpatched capture: the logo at 34,11, the line at 540,566 (the title is animated, with a haze over the logo, so compared by the closest match). The unpatched logo is red, where vnt had read it blue: the 24-bit order above. `ta_bgm_bt00` didn't show: the music room's buttons are PNGs (`ta_md7_bgm_*`, named in `listenBGM.fxf`). |

- **Afterwards:** `vnt uninstall`. After rounds A–D the save folder was put back from a copy, checked by hash;
  rounds E and F were played by hand, F with screenshots of the game's window, and G the same.
- **What vnt took from it:** patches switch to single-byte mode; translations are plain ASCII without `#`; codes
  are written as letters; the settings files' texts are translated; and test patches go into the first script the
  game plays (`spt/project.xtx`'s order).

## Interface in English (2026-12-27)

The project's 35 settings texts and 41 of its 368 interface pictures were put into English by hand (the pictures
drawn again with Pillow, each kept at its size and format), then validated, imported and repacked. The story was
not translated. The patch was installed afterwards, but the game wasn't run, so none of this was seen in it.

- **Pictures with Japanese that the game draws, 41:**
  - **`sys0`, `ta_md7_*` PNGs (27):** the title buttons `title01`–`06`, the gallery buttons `gallery01`–`04`, the
    system menu's rows `sysmenubtn01`–`09` and `09s`, the questions `dialog01` and `02`, the quick save and load
    bubbles `q_load`, `q_save` and `notice_quick`, and the codec error screen's buttons `codecerror_exit` and `_not`.
  - **`sys0`, others (13):** the codec error screen `bg_md7_codecerror` and the opening notice `bg_md7_warning01`
    (PNG), the card games' rules `bg_minigame6_01` and `bg_minigame7_01` (JPEG), and nine masked pictures:
    `ta_title_bt99` (the scene selection's two buttons), `ta_congra` (the card games' クリアー！ sign) and the map's
    place names `ta_area_bt01`–`06` and `09`. `ta_area_bt07` and `08` are English already.
  - **`bg0` (1):** `bg_md7_config1`, the settings page with its labels.
- **No Japanese:** the 56 `ta_md7_configbtn*` (portraits and English words), `bg_md7_config2`, the dialogs' buttons
  (`Cancel`, `Ok`), the save slots' marks (`New`, `Old Data`, `UNKNOWN`), the back button, the music room's buttons.
- **Named by a pattern:** the program builds `ta_area_bt%02d`, `ta_area_sym%02d` and `ta_day_moon%02d`, so a search
  for whole names misses them. Such a search (every picture's name in the program, the settings and the scripts)
  finds 229 of the 368.
- **Old pictures with Japanese that nothing names,** left as they are: `attention`, `codecerror`, `config_bg01`,
  `title_bg` (an old settings screen), `ta_title_bt01`–`22`, `ta_sysmenu_bt01`–`20`, `ta_dialog01`–`03`,
  `ta_codec1`–`3`, `ta_back_bt02`, `w640x480`.
- **Button sheets are grids of states:**

  | Picture | Size | States |
  |---|---|---|
  | Title and gallery buttons | 952×100 | 4 across, 2 down, 238×50 each |
  | System menu rows | 1088×64 | 4 across, 2 down, 272×32 each |
  | Codec error buttons | 240×240 | 4 down, 240×60: normal (drawn at half strength), pointed at (2 pixels up and left), pressed, disabled (grey, half strength) |
  | `ta_title_bt99` | 476×100 | 2 buttons across, 2 states down, opaque |
  | `ta_area_bt*` | 632×46 | 4 across, 158×46: normal, pointed at (1 pixel up and left), pressed, disabled |

- **Empty parts of a PNG button's cell are white at alpha 1, not 0.** Probably so the whole cell answers the
  pointer; unchecked. The redrawn sheets keep it.
- **`ta_title_bt99` is opaque:** its backdrop is `ta_title_pt41` (`ta0`) cut at (288, 214) and (288, 266) and
  darkened, with the title buttons' bar over it. `selectscenechara.fxf` puts the buttons at (288, 261) and
  (288, 314); `codecerror.fxf` puts its two at (280, 305) and (280, 395).
- **The nine masked pictures went back as PNG entries** (`PACKTYPE=8A`; they were eight packed BMPs and one BMP, each with
  a mask), as in round G.
- **Read back from the patch:** a copy of the game's settings, scripts and packs with the built files over them
  was unpacked and exported as a second project. All 368 pictures matched the edited set pixel for pixel where
  visible, the 41 changed ones included. It found 38,381 lines where the game has 38,416: the 35 settings texts,
  now ASCII, are no longer offered.
- **A name over 24 characters stops the whole patch:** `validate` reports it and `repack` refuses, even when nothing
  else is wrong. 学生会長 as `Student Council President` (25) did; `Student Body President` fits.
- **Settings text shows its underscores** where the game draws it (the backlog's heading in round E, the music
  titles in round F).
- **Byte `0x80` is a blank that doesn't end a word** (2026-12-27, checked by hand in the music room), so vnt writes
  a space in a settings text or music title that way in single-byte mode. `A0`, `FD` and `FF` left a small mark,
  `7F` drew a box, and `01`, `1F` and `0B` drew nothing. Not yet seen in the backlog's heading.

## Not checked yet

- **The English interface pictures in the game** (above): built and read back, not played.
- **The `config.fxf` texts:** whether the settings screen draws them.
- **ASCII in the sound lists** (`bgmlist.xtx`, `selist.xtx`, `nya\configse.xtx`, `nya\systemse.xtx`). The music
  room's titles are checked (round F).
- **Pictures:** which old pictures the Complete Edition shows, beyond those its settings and scripts name. An entry
  can change type: round G. A plain BMP written back as a BMP entry hasn't been seen in the game: none of the 16 is
  named for a screen.
- **`nnnConfig2.exe`:** its font choice, and its own Japanese text.

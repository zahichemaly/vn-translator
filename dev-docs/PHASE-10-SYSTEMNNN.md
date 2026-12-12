# Phase 10 — SystemNNN engine (plan)

**Status:** the scripts, the music room's titles and all the interface pictures, those stored with a mask included,
built and checked in the game (2026-12-12): 10.0 to 10.5. A proof of
concept showed that the test game takes rebuilt scripts with longer English text, and a rebuilt interface picture
pack, with no change to its program. The findings this plan rests on are in [mindead-blood.md](games/mindead-blood.md).
- **Built:** the project and its registration, `inspect`, the `.spt` reader and writer, messages, names, choices
  and codes as lines, the text of the settings files, patches of loose files in single-byte mode (`codeByte 1`),
  `install`/`uninstall` with a `.BAK` per file, word wrap at 48 columns and 4 rows, tests and user docs. Then
  (10.5) the `.gtb`/`.gpk` picture packs, whose interface pictures are exported, edited and patched like the other
  engines' images, and the music room's titles as lines. See [What was built](#what-was-built).
- **10.0 decided the spacing:** single-byte mode, not `space -10`. See [In the game](#in-the-game-2026-12-12).
- **The pictures with a mask (10.5):** the 179 interface pictures stored as a BMP, packed BMP or JPEG with a mask
  are offered as PNG, the mask as alpha, and an edit goes back as a PNG entry, which the game draws in the
  original's place with its transparency. See [Masked pictures](#masked-pictures-from-the-engines-source).
- **Plain BMPs (10.5):** the 16 interface pictures stored as plain BMPs (`PACKTYPE=0`), whose rows the engine reads
  top first though most give a positive height, are offered as PNG too, upright; an edit left opaque goes back as a
  BMP entry in the engine's order, one with transparency as a PNG entry. Not seen in the game: nothing found names
  them for a screen. See [Plain BMPs](#plain-bmps).
- **Still to do:** `charaname.xtx` isn't needed for voices; whether the settings screen draws its names is
  unchecked.
- **Leads from VNTools' README** (see [References](#references)), checked: single-byte mode works in this build;
  `?` doesn't stand for a space in settings values (the engine's reader has no such rule); the `#` codes are
  letters in single-byte mode.

## Goal

The same commands that translate KiriKiri and Shiina Rio games work on games built on SystemNNN, Black Cyc's engine:
`init → inspect → unpack → export → translate → import → repack → install`. The test game is MinDeaD BlooD
Complete Edition (`bloodv7.exe`, 2010).

### Done when

1. **Detection:** `vnt init` recognizes the game as SystemNNN, and `vnt inspect` reports its scripts and their text,
   the picture packs and the settings files.
2. **Unpacking:** `vnt unpack` finds 38,285 messages in 28 scripts, with 218 speaker names and 93 choice options.
3. **Round trip:** with no translations, every script, settings file and picture pack is rebuilt byte for byte.
4. **In the game:** translated lines, speaker names and choices show in English, wrapped without split words, and
   `vnt uninstall` puts every original file back.
5. **Checks:** `vnt validate` reports what the engine can't show: characters outside Shift-JIS, too many rows, and
   text where the engine stops reading.
6. **The interface (part 2):** the settings strings and the interface pictures in English.

## What the test game showed

Details are in [mindead-blood.md](games/mindead-blood.md). In short:

- **No archives for text:** scripts (`spt\*.spt`), settings (`init2\*.fxf`) and lists (`*.xtx`) are loose files,
  and the game reads them from the folder it's started from.
- **Scripts:** scrambled with `0xFF`; a chain of records. The text and the symbols (where choice options live) are
  two sections of NUL-terminated Shift-JIS strings, and the code refers to them by index only. Longer text moves
  nothing but what follows the two sections, whose addresses are in the header.
- **Messages:** one text each, the speaker's name as its first line, rows broken by hand.
- **Spacing:** in its own text mode (`codeByte 2`) the engine turns ASCII into full-width characters, one cell
  each. `space -10` in `printmessage.fxf` squeezes them to 48 columns, but a period right after a letter isn't drawn.
- **Single-byte mode** (`codeByte 1` in `game.fxf`, which the game doesn't set): narrow English in Consolas, every
  character drawn, 48 columns at the game's own spacing. Japanese shows as garbage in it. Checked in the game in
  10.0.
- **Pictures:** `.gtb` indexes and `.gpk` packs of entries with a 64-byte header. The Complete Edition's interface
  is 133 PNG entries in `sys0`; older ones are BMP, PACKBMP or JPEG, some with a mask. A repacked `sys0` with a
  re-encoded PNG of another size loads.

## Decisions (proposed)

| Topic | Decision |
|---|---|
| Code | Written from scratch, like the other engines. The formats were worked out by our own probes and checked in the game (see the note). The engine's public source answers questions about its behaviour, and is read only, never copied. |
| Project | A new `src/Vnt.SystemNNN` project; engine ID `systemnnn`, shown as "SystemNNN". |
| Detection | A game folder with `spt\*.spt` and `init2\*.fxf`. `spt\project.xtx` lists the scripts. |
| Reading | The files as they are: no keys, no extraction. `.spt` and `.fxf` are unscrambled with `0xFF`. |
| Writing scripts | Rebuild the text and symbol sections, keeping each unchanged string's original bytes (padding included), and move the header's addresses that point past them. The code is copied as it is. VNTools does it another way: a longer string goes at the file's end and its table entry is repointed, leaving the header alone. That stays in reserve for a game that rejects the rebuilt layout. |
| Delivering the patch | **Replace the loose files.** `install` renames each original to `NAME.BAK` and puts ours in its place; `uninstall` renames them back. The same model as Shiina Rio's replaced archives, with each changed file in the role of an archive. How the pipeline lists "archives" for a folder of loose files is settled in 10.3. |
| Spacing | **Single-byte mode** (`codeByte 1` in `game.fxf`), which 10.0 showed draws English well. A project can choose the game's own mode instead (`"profile": { "codeByte": 2 }`), with `space -10` in `printmessage.fxf`. The patch always carries the settings files the choice needs. |
| Text encoding | Shift-JIS, the only encoding the engine reads. In single-byte mode, printable ASCII only: vnt turns curly quotes and dashes into plain ones, and `validate` reports anything else. Speaker names are then always translated. |
| Text codes | `#` and the next character, `%#` and the next (seen in choices' questions), are placeholders. In single-byte mode the engine reads one byte after `#`, so vnt writes the kanji codes the game uses as letters (`#心` → `#h`, `#赤` → `#R`, `#黄` → `#Y`, `#朱` → `#O`), and leaves out a code without one. The mode can't show `#` itself: `validate` reports it. In the game's own mode a `#` of the translation's own becomes `＃`. |
| Line breaks | The Japanese rows and full-width indents are layout only. `export` joins a message's rows into one line (the speaker apart), and `repack` wraps the English. |
| Speaker names | The message's first line becomes a speaker name, translated through `names.json` like the other engines'. `charaname.xtx` follows the same names once 10.0 shows what it does. |
| Choices | The options are the symbols that choice records name. They keep their index; only their string changes. No other symbol is text. |
| Word wrap | `fixed` mode in columns: 48 in single-byte mode, half the font size plus the spacing (12 pixels) per column, as in the game's own mode at `space -10`. 4 rows after a name, 5 without. |
| Long translations | Not split into more messages at first: that means adding code records, which moves code addresses (jump tables, type-3 tables). `validate` reports lines that don't fit. Splitting, or a smaller font through the settings, comes later if needed. |
| Interface pictures | Exported as PNG for editing. An edited picture goes back as a PNG entry (`PACKTYPE=8A`), whatever its original type, if 10.0 shows the engine takes that. Reading JPEG and PACKBMP entries needs our own decoders (the standard library has none); GARbro, which reads these packs, shows how. PNG entries are read with the PNG code vnt has. |
| Interface text | The values of the `.fxf` keys the engine draws (the backlog's heading and choice entry, the settings screen's help, the music room's locked track), as `system` lines; later the shown `.xtx` lists. Never a key, a file name or a sound name. The engine reads a settings file as words, so a value can't hold a space or a comma: `validate` reports them and `repack` writes `_`. |

## References

| Source | License | Used for |
|---|---|---|
| Our probes and in-game checks | | Everything in this plan and the note not marked as a lead |
| [tinyan/SystemNNN](https://github.com/tinyan/SystemNNN) | None stated | The engine's own source: how it draws messages (the vanishing periods, the backlog's spacing, single-byte mode), its settings and its script format. **Read only, never copy code.** |
| [VNTools](https://github.com/abunomaru/VNTools) | MIT, says its README (no license file) | Leads from its README, read on 2026-12-12: `codeByte`, `?` for spaces, the `#` codes, appending longer strings, GARbro for the picture packs. Tested on another game (Mugen Kairou 2), and probably AI-written, so each lead is checked in our game first. |
| [GARbro](https://github.com/morkt/GARbro) | MIT | Reading SystemNNN's picture packs (the JPEG and PACKBMP entries). Read only, as for the other engines. |
| [VN_Translate_Repo](https://github.com/MasakatsuFunaki/VN_Translate_Repo) | GPL-3.0 | Translations of other SystemNNN games. **Its NOTICE reserves text and data mining and refuses its use for grounding or retrieval by AI models.** It was consulted at the start of the evaluation. This plan relies on our own findings only, and AI-assisted work doesn't use it further. Never copy code. |

## Milestones

### 10.0: Checks in the game (before code)

Each check is a probe-built file in a copy of the game, one look, and a restore, as in the proof of concept. Where
the engine's source can answer a question, it's read first, and the game confirms.

- **Single-byte mode, first:** `codeByte 1` in `game.fxf`, with the column ruler and punctuation samples. Does this
  build draw English half-width, every period included? Which font does it use, does `defaultFont` change it, and
  how many columns fit? How do the name, the backlog and the choices look in it, and what does a full-width
  character (`＃`, a Japanese name) do there?
- **Periods,** if single-byte mode doesn't settle it: the message drawing code says why they vanish. Otherwise a
  `space` between -10 and 1, MS Gothic in `nnnConfig2.exe`, or a stand-in for `.`. Whatever keeps 48 or more
  columns and draws every period.
- **The backlog's spacing:** which `backlog.fxf` setting narrows it (the source should say).
- **Choices:** English options on screen, from a save at a choice, and the game going on after one.
- **Names and voices:** a translated speaker name still plays its voice. What `charaname.xtx` changes.
- **Rows:** a sixth row is dropped. Do 4 rows after a name hold, and can `fontSize`/`nextY` fit more?
- **`.fxf` strings:** `?` for each space keeps a value whole (the backlog header). The engine's source says no:
  see [In the game](#in-the-game-2026-12-12).
- **`.xtx` lists:** ASCII in the shown lists (music room titles), and in the sound lists.
- **Pictures:** an entry of another type (JPEG with a mask) replaced by a PNG entry. Checked in 10.5 (round G), for
  a BMP and a JPEG with a mask.

### 10.1: Detection and `inspect`

- **The project** `src/Vnt.SystemNNN`, registered with the other engines.
- **`vnt init`** recognizes the game; **`vnt inspect`** lists the scripts with their text counts, the settings files
  and the picture packs.
- **The game map:** `TestGames.SystemNNN`, the engine in `GameMapTests`, the game's entry in `tests/games.json` and
  its row in `GAMES.md`.
- **Tests:** a `MindeadBloodTests` class with the counts from the note.

### 10.2: Scripts

- **`.spt` reader and writer:** records, header, the text and symbol sections, the code records that name them.
- **`vnt unpack`/`export`:** messages, speaker names and choice options as lines, by script, with the Japanese
  rows joined.
- **Codes:** a survey of the `#` and `%` codes the game's text uses, which become placeholders.
- **Round trip:** all 40 scripts byte for byte with no translations; with longer text, the same strings read back
  and every other record unchanged.

### 10.3: Patches

- **The folder as the source:** how the pipeline lists and replaces loose files.
- **`vnt repack`:** the changed scripts, and the settings files of the text mode 10.0 chose (`game.fxf` for
  single-byte mode, `printmessage.fxf` for the spacing).
- **`vnt install`/`uninstall`:** `.BAK` per file; refuse a folder that isn't the game's.
- **In the game:** a translated line, from the normal pipeline.

### 10.4: English in the game

- **Word wrap:** `fixed` columns and the row limit, set up at `init` and calibrated with `repack --wrap-test`.
- **Names:** `names.json`, and `charaname.xtx` as 10.0 decides.
- **`vnt validate`:** rows that don't fit, characters outside Shift-JIS (or outside ASCII in single-byte mode), and a
  `#` that starts no code.
- **The choices** on screen.
- **Docs:** the user docs cover SystemNNN.

### 10.5: The interface (part 2)

- **`.fxf` strings:** done in 10.4 (`NnnSettingsTextFormat`): the backlog header, the choices' backlog label, the
  settings screen's help. The window title stays: Windows draws it, whatever the mode.
- **Shown `.xtx` lists:** the music room titles. Done (`NnnMusicListFormat`).
- **Pictures:** `.gtb`/`.gpk` reader and writer, PNG entries first (the 133 `ta_md7_*`), then the JPEG and
  PACKBMP decoders for the rest. Exported and edited like the other engines' images. Done for the pictures stored
  as PNG or JPEG (173 of the 368 interface pictures), then for the 179 with a mask, offered as PNG and written back
  as PNG entries, and the 16 plain BMPs, offered as PNG and written back as BMP entries in the engine's order.

### Later

- **`nnnConfig2.exe`:** its Japanese text.
- **Ending and staff pictures** in `ta0`.
- **Other SystemNNN games:** other versions of the engine (the 0x14-dword header of the text-less scripts hints at
  more than one layout).

## What was built

- **`Vnt.SystemNNN`:** `NnnText` (Shift-JIS, and the XOR 0xFF of `.spt` and `.fxf`), `Spt/SptFile` (records, header,
  the two string sections, the message and choice records), `Spt/SptScriptFormat` (lines), `NnnSettings` (`.fxf` and
  `.xtx` settings), `NnnSettingsTextFormat` (the text the engine draws from them), `NnnCodes` (codes, the characters
  a translation may hold), `NnnFiles` (the game folder as the one "archive"), `SystemNNNEngine` and
  `SystemNNNInspector`.
- **Line IDs:** `spt/a01.spt#12` for text 12, `spt/a01.spt#s3` for symbol 3 (an option or a question), as the code
  names them.
- **Order:** messages first, then the choices. The choice records are in the script's control part, before every
  message, and don't say which message each follows.
- **Rows:** joined directly in Japanese; a break between ASCII on both sides stays `\n`, which the game's own rows
  never have. Reading a patch back keeps the English rows apart that way.
- **Speakers:** the game draws the name as the message's first row, so the speaker is a reading of the text: a row
  followed by speech (`「『（(`) that isn't a sentence (no `、` or `。`), or, in a patch, a row of at most 24
  characters followed by a row starting with ASCII. 218 names on 19,157 messages.
- **Codes:** `#` and the next character, `%#` and the next, as placeholders (`{#心}`, `{%#黄}`), written back as
  letters in single-byte mode (`NnnCodes`).
- **Translations:** printable ASCII without `#` (`validate` reports the rest); curly quotes, `…`, dashes and the
  no-break space become ASCII first.
- **Settings text:** `init2/*.fxf` values with Japanese under the keys the engine draws, `system` lines with IDs such
  as `init2/backlog.fxf#barMessage`; 8 in MinDeaD BlooD. Lines may be indented, a key may appear twice (every line
  gets the translation), and a value is written as one word of at most 127 bytes.
- **Patches:** each changed file is its own "archive", named by its path in the game (`ReplacesArchive`), so
  `install` renames `spt/a01.spt` to `spt/a01.spt.BAK`. `IEngine.PatchSettings` adds `init2/game.fxf` with
  `codeByte 1`, or with the profile's `codeByte`; in the game's own mode, `init2/printmessage.fxf` with `space -10`
  (or the profile's `space`).
- **Test patches** go into `op.spt`, the script a new game opens with: `IEngine.PlayOrder` gives `spt/project.xtx`'s
  order, and `TestPatch.InPlayOrder` puts those scripts first.
- **Word wrap:** `fixed`, 576 pixels over single-byte cells of `fontSize` / 2 + `space` (48 columns), and
  `windowMessageNumber` less one row for the name (4).
- **Picture packs (10.5):** `Gpk/GpkPack` reads a `.gtb` index and its `.gpk` and rebuilds them, copying unchanged
  entries byte for byte; `Gpk/GpkHeader` reads and updates an entry's 64-byte header. All six packs rebuild byte for
  byte.
- **Pictures as files:** `NnnPictures` lists each pack as a folder named after it (`dwq/sys0.gpk/ta_md7_title01.png`),
  a PNG or JPEG with the extension of what it stores, `.png` or `.jpg`, and a plain BMP or a picture with a mask as
  its whole entry, `.dwq`, the layout of the engine's loose picture files (`GpkHeader.IsConverted`). An edit keeps
  its format: a JPEG entry takes a JPEG.
- **Pictures vnt converts:** `Gpk/DwqPicture` decodes a plain BMP (its size from its own BMP header, since many have
  the note in the entry's), and the BMP, packed BMP and JPEG with a mask, the mask as alpha; `Gpk/DwqPictureFormat`,
  the engine's image hook, offers a `.dwq` entry as one PNG beside it (`dwq/sys0.gpk/ta_bgm_bt00.png`, through
  `IImageContainerFormat.PicturePath`, new in Core). An edit goes back as a PNG entry: `PNG`, `PACKTYPE=8A`, zero
  margins and the PNG's width and height, the header of the game's own 138 PNG entries without margins. A plain
  BMP edited but left opaque goes back as a BMP entry instead: its own header (the note, or the new width and
  height where it gives them), then a 24-bit BMP, rows top first and pixels red first, with a negative height.
  `NnnPictures.BuildPackAsync` takes a `.dwq` as the whole entry, after checking that a PNG entry's header agrees
  with its PNG, and that a BMP entry reads back.
- **JPEG:** `Core/Images/Jpeg` decodes baseline JPEG (Huffman, 8-bit, grey or YCbCr at any sampling, restart
  markers), with the standard library only. It refuses progressive, lossless, arithmetic-coded and 12-bit files.
- **Interface pictures:** every picture of `sys0` (packs whose name starts with `sys`), and those the interface names
  in the other packs: the words of every settings file, and the symbols of the back scripts they name
  (`backScriptName`). 368 in MinDeaD BlooD, all offered: 173 as they are, and as PNG 179 with a mask and 16 plain
  BMPs.
- **Pictures in patches:** `AssignPatchArchives` maps a picture to its pack, and `NnnFiles.BuildAsync` rebuilds the
  pack and writes its new `.gtb` beside it. The build names the index as a companion
  (`ArchiveBuildResult.Companions`), and `Repacker` adds it to the patch's files, so `install` and `uninstall`
  replace and restore it with the pack.
- **Music room titles:** `NnnMusicListFormat` offers the first word of each 8-word track of
  `nya/listenbgmlist.xtx` as a `system` line (`nya/listenbgmlist.xtx#1`), written as one word like the settings
  texts. 27 in MinDeaD BlooD.
- **`inspect`:** a Pictures section with the packs, their kinds, the interface pictures and how many can be edited,
  and a finding with how many of them have a mask or are plain BMPs, offered as PNG.

## In the game (2026-12-12)

Four rounds of test patches built by vnt (`repack --test`) on the game copy, driven by a script that clicked, pressed
keys and took screenshots, with a Windows audio meter for the voices. Afterwards `vnt uninstall`, the save folder
put back, both checked by hash.

| Round | Patch | Seen |
|---|---|---|
| A | single-byte mode; the built-in cases in `op.spt` | Narrow Consolas, every period, 12 px per column. Names on the first row. Long rows past the window aren't wrapped. The backlog narrow too, but its Japanese heading garbage. |
| B | the game's own mode, `space -10`; period samples; `space -10` in `backlog.fxf` | A period after a letter or digit lost or merged into it, at a row's end too; after a space or a period it shows. Brackets overlap their letters; a row's last letter is cut. The backlog at 23 px per column, its rows off the screen: this build's backlog reads no `space`. |
| C | single-byte mode; voiced lines with English names, the `#心` code, a choice in `op.spt` | Voices play with the English names (peak 0.053 and 0.185 against 0.000 with the music off). `#心` shows as `S`. The save slot shows a picture and the date; the menus and settings screen are pictures. The prologue's choices never appeared: they show only on a replay. |
| D | single-byte mode; codes and a choice in `a01.spt` | Stopped before the choice. |
| E | single-byte mode; English for every choice and the settings texts, through `import`; one word changed in `op.spt` and `a01.spt` so a choice shows first | Questions in yellow from `%#Y`, options in white, whole. A 47-character option fits: options have 48 columns, which `validate` now checks. The backlog's English heading (its underscores shown), the red rule, `Choice` in pink, and the picked option in orange. |
| F | round E's lines, through `import` and `repack`: the settings screen (`bg_md7_config1` in `bg0`) and the quit question (`ta_md7_dialog01` in `sys0`) edited as PNG, and the 27 music titles in English | Both pictures from their rebuilt packs, every label in place. The music room draws the titles as text, eight at a time, with their underscores; `&` and brackets show. It centres each title on a point left of the list's middle, so one over about 23 characters runs past the list's left edge (30 reached 8 pixels from the window's). The system menu (`データセーブ (S)` …) is another `sys0` PNG, still Japanese. |
| G | no lines; through `import` and `repack`, the title logo (`ta_title_pt18`, a BMP with a mask) and copyright line (`ta_title_pt19`, a JPEG with a mask) in `ta0` recoloured green, alpha unchanged, as PNG entries | Both green on the title screen, their soft edges and glow blending into the background, no box. Found by their opaque pixels at the same place as the originals in an unpatched capture: the logo at 34,11, the line at 540,566. The unpatched logo is red where vnt read it blue, which showed the 24-bit order (see [Masked pictures](#masked-pictures-from-the-engines-source)). The music room's buttons are PNGs (`ta_md7_bgm_*`), not the masked `ta_bgm_bt00`. |

- **From the engine's source** (read only): in single-byte mode a code is `#` and one byte: the colours `B U R P G C
  Y W O`, pink `h`, and a few other letters; an unknown code drops `#` and its byte. A settings file is read as
  words split at spaces, tabs, commas and line breaks, at most 127 bytes each, paired as key and value, with no
  escape and no comment syntax.

## Masked pictures (from the engine's source)

179 of the interface pictures are BMPs, packed BMPs and JPEGs with a mask. The engine's public source
(`nyanPictureLib/Picture.cpp`, read for this, not run) says how it loads them:

- **Per entry:** `CPicture::LoadDWQ` reads the 64-byte header of each entry it loads. The character after
  `PACKTYPE=` (0x39) picks the kind: 2 BMP with a mask, 3 packed BMP with a mask, 5 JPEG, 7 JPEG with a mask, 8 PNG,
  anything else a plain BMP. An `A` after it (0x3A) makes the four numbers at 0x10 crop margins (top, left, right,
  bottom); without it the engine trims the rows and columns the mask leaves empty.
- **The mask** follows the picture's data: at 0x40 plus the data's size for a JPEG or a packed BMP, after the last
  row for a BMP. It is a BMP file header and info header, a palette (`biClrUsed` entries, or 256), then the packed
  stream below; each value is looked up in the palette, and its red is the pixel's opacity.
- **Packed BMP:** 8-bit palette indices, row by row with no padding. A non-zero byte is one pixel; a 0 and a count
  are that many 0 pixels. Each row is then XORed with the row above it.
- **JPEG:** the engine's own decoder, for baseline JPEG only (`SOF0`, `DHT`, `DQT`, `DRI`, `SOS`).
- **PNG:** read with libpng; its alpha, or its transparent colour, becomes the mask. The width and height come from
  the header (0x24, 0x28), not from the PNG, so the two must agree.
- **So a PNG can stand in for a masked picture:** nothing outside the entry records its kind. vnt decodes the
  masked kinds to PNG with the mask as alpha for editing, and writes an edit back as a PNG entry (`PACKTYPE=8A`,
  zero margins, the PNG's size).

What the packs showed, with probes of our own (Python, in the session's scratchpad) and the tests:

- **Rows in file order:** packed pictures, masks and the BMPs with a mask all store their top row first, whatever
  the sign of the BMP header's height; the engine ignores it. Three checks agree: for all 179, the rows and columns
  each mask leaves empty are the header's margins (which the game's own tool worked out); the text in
  `ta_dialogbt01` (`Ok`) and `ta_bgm_bt00` (`Pause`, `Stop`) reads upright; and a probe flipping by the sign got
  neither.
- **Zero runs** stop at the row's end, and a count of 0 is no pixels. Each row is XORed with the rebuilt row above.
- **BMP with a mask (2A):** 24-bit in this game, the mask right after its rows (the data's size is the pixel offset
  plus the rows).
- **Red first:** the engine reads a 24-bit pixel's bytes as red, green, blue (`LoadDWQData`), the reverse of an
  ordinary BMP; palettes are an ordinary BMP's, blue first, and a mask's opacity is its palette's red. Read the
  ordinary way, the title logo `ta_title_pt18` comes out blue; the game draws it red. Our probe had made the same
  mistake, so it agreed with vnt: only the game's screen showed it.
- **JPEG with a mask (7A):** every JPEG in the game is baseline, 4:4:4, with restart markers. vnt's colours are
  within 3 of Windows' own decoder (GDI+), 97.5% of samples equal, on the 12 interface ones.
- **Margins:** the only entries whose mask's empty edges aren't their margins are story pictures (`ta050101`–`120`,
  JPEG with a mask, and `ta_guneffect14`/`15`).
- **Probed independently:** all 167 BMP and packed-BMP interface pictures vnt writes match a Python decoder of the
  packs pixel for pixel; `MindeadBloodTests` keeps four of them by SHA-256, and four pixels of the JPEG copyright
  line.

## Plain BMPs

16 interface pictures, all in `sys0`, are plain BMPs (`PACKTYPE=0`); the packs have 231 in all. The engine reads them
as it reads a BMP with a mask, without the mask: `LoadDWQData` takes the rows in file order and a 24-bit pixel red
first.

- **The 16:** all 8-bit with a palette, so only the row order differs from an ordinary BMP: `area_effect01`–`06`
  (976×130) give a negative height and open upright anywhere, the other ten a positive one, which an image editor
  takes as bottom first, so they'd open upside down. The 6 BMPs of 24 bits are story pictures, not interface ones.
- **Headers:** nine have the note `IF PACKTYPE==0  CUT THIS 64 BYTETHEN REMAKE BMP` over the first 0x30 bytes, so
  the width and height come from the BMP's own header; `spfont24` and the six `area_effect` ones have `BMP` and the
  width and height at 0x24, 0x28, and spaces where the size would be. Each BMP runs to the entry's end.
- **Read top first,** they come out upright: the words of `old` (`Old Data`) and `bad`, the heart, drop and cat of
  `spfont24`. A Python probe agrees with vnt for all 16; `MindeadBloodTests` keeps five by SHA-256.
- **Written back** as a BMP entry when the edit is opaque, so the engine loads it as it loaded the original, with no
  mask: a 24-bit BMP, rows top first and red first, which its negative height makes upright to an ordinary reader
  too. An edit with transparency goes back as a PNG entry, whose alpha becomes a mask, as for the masked pictures.
- **Not seen in the game:** no settings file or script names any of the 16, so they're drawn by name from the
  program, or not at all; `bad`, `old` and `error` look like the save screen's marks for a slot it can't load.

## Risks

1. **Japanese left in single-byte mode** shows as garbage: an untranslated line, a name, or a settings text vnt
   doesn't know is drawn. Translating everything avoids it; a game whose interface draws more Japanese text needs
   those keys added.
2. **Long English lines.** 4–5 rows of 48 columns is less room than the Japanese, and messages can't be split yet.
3. **Names tied to voices:** settled. Voices are named in their own records, not by the displayed name.
4. **Picture formats:** settled for the pictures with a mask. The game draws a PNG entry in place of a BMP or JPEG
   with a mask, in the same place, its alpha as the mask (round G). The decoders are new code, checked against the
   game's screen, Windows' JPEG decoder and a probe of our own. A plain BMP written back as a 24-bit BMP entry
   follows the engine's source and the 24-bit order round G showed, but no plain BMP has been seen in the game (see
   [Plain BMPs](#plain-bmps)).
5. **Other games.** Only one game has been looked at; other SystemNNN games may use other script layouts.
6. **Leads from another game.** VNTools' advice comes from Mugen Kairou 2 and a newer build of the engine. Single-byte
   mode held in this game's 2010 build; `?` for a space in settings didn't.

# Phase 10 — SystemNNN engine (plan)

**Status:** the scripts built (2026-12-12): 10.1 to 10.4, except what needs the game. A proof of concept showed that
the test game takes rebuilt scripts with longer English text, and a rebuilt interface picture pack, with no change
to its program. The findings this plan rests on are in [mindead-blood.md](games/mindead-blood.md).
- **Built:** the project and its registration, `inspect`, the `.spt` reader and writer, messages, names, choices
  and codes as lines, patches of loose files with `space -10`, `install`/`uninstall` with a `.BAK` per file, word wrap
  at 48 columns and 4 rows, tests and user docs. See [What was built](#what-was-built).
- **Still to do:** 10.0 in the game (single-byte mode, periods, backlog, choices on screen, names and voices), then
  `charaname.xtx` as it decides, and 10.5.
- **Leads added the same day** from VNTools' README (see [References](#references)): a single-byte text mode
  (`codeByte 1`) that this game's program reads, `?` for spaces in settings values, and the `#` text codes. The
  engine's source is public too. Each lead is checked in 10.0 before the code relies on it.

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
- **Spacing:** the engine gives every character a full-width cell. `space -10` in `printmessage.fxf` fixes that for
  English (48 columns, 5 rows), with no change to the program. At that setting, a period right after a letter isn't
  drawn.
- **Single-byte mode, a lead:** VNTools' README says the full-width cells come from the default text mode,
  `codeByte 2`, which turns ASCII into full-width characters, and that `codeByte 1` draws ASCII half-width with an
  ANSI font. This game's program reads `codeByte` among its game settings; `game.fxf` doesn't set it.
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
| Spacing | **Single-byte mode** (`codeByte 1` in `game.fxf`) if 10.0 shows this build draws English well in it. **Otherwise** the full-width mode with `space -10` (or what 10.0 settles) in `printmessage.fxf`. Either way, the patch always carries the settings files the choice needs. |
| Text encoding | Shift-JIS, the only encoding the engine reads. In single-byte mode, ASCII only: vnt turns curly quotes, dashes and accented letters into plain ones, and `validate` reports anything else. Speaker names are then always translated. |
| Text codes | The `#` codes (`#姓`, `#名`, `#［…#］` ruby, `#強`, `#０`–`#９`) and the `%#黄` kind seen in choices are placeholders. A `#` of the translation's own becomes `＃` (or what single-byte mode allows). The codes the game uses are surveyed in 10.2. |
| Line breaks | The Japanese rows and full-width indents are layout only. `export` joins a message's rows into one line (the speaker apart), and `repack` wraps the English. |
| Speaker names | The message's first line becomes a speaker name, translated through `names.json` like the other engines'. `charaname.xtx` follows the same names once 10.0 shows what it does. |
| Choices | The options are the symbols that choice records name. They keep their index; only their string changes. No other symbol is text. |
| Word wrap | `fixed` mode in columns: 48 at `space -10`, about twice as many in single-byte mode with a monospaced font (calibrated in 10.0). 4 rows after a name, 5 without. A proportional `defaultFont` would be wrapped by its widths, as for KiriKiri's fonts. |
| Long translations | Not split into more messages at first: that means adding code records, which moves code addresses (jump tables, type-3 tables). `validate` reports lines that don't fit. Splitting, or a smaller font through the settings, comes later if needed. |
| Interface pictures | Exported as PNG for editing. An edited picture goes back as a PNG entry (`PACKTYPE=8A`), whatever its original type, if 10.0 shows the engine takes that. Reading JPEG and PACKBMP entries needs our own decoders (the standard library has none); GARbro, which reads these packs, shows how. PNG entries are read with the PNG code vnt has. |
| Interface text | Strings in `.fxf` files and the shown `.xtx` lists, as `system` lines. Never a key, a file name or a sound name. In `.fxf` values, each space is written `?`. |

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
- **`.fxf` strings:** `?` for each space keeps a value whole (the backlog header).
- **`.xtx` lists:** ASCII in the shown lists (music room titles), and in the sound lists.
- **Pictures:** an entry of another type (JPEG with a mask) replaced by a PNG entry.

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

- **`.fxf` strings:** the backlog header, the window title, the choices' backlog label.
- **Shown `.xtx` lists:** the music room titles.
- **Pictures:** `.gtb`/`.gpk` reader and writer, PNG entries first (the 133 `ta_md7_*`), then the JPEG and
  PACKBMP decoders for the rest. Exported and edited like the other engines' images.

### Later

- **`nnnConfig2.exe`:** its Japanese text.
- **Ending and staff pictures** in `ta0`.
- **Other SystemNNN games:** other versions of the engine (the 0x14-dword header of the text-less scripts hints at
  more than one layout).

## What was built

- **`Vnt.SystemNNN`:** `NnnText` (Shift-JIS, and the XOR 0xFF of `.spt` and `.fxf`), `Spt/SptFile` (records, header,
  the two string sections, the message and choice records), `Spt/SptScriptFormat` (lines), `NnnSettings` (`.fxf` and
  `.xtx` settings), `NnnFiles` (the game folder as the one "archive"), `SystemNNNEngine` and `SystemNNNInspector`.
- **Line IDs:** `spt/a01.spt#12` for text 12, `spt/a01.spt#s3` for symbol 3 (an option or a question), as the code
  names them.
- **Order:** messages first, then the choices. The choice records are in the script's control part, before every
  message, and don't say which message each follows.
- **Rows:** joined directly in Japanese; a break between ASCII on both sides stays `\n`, which the game's own rows
  never have. Reading a patch back keeps the English rows apart that way.
- **Speakers:** the game draws the name as the message's first row, so the speaker is a reading of the text: a row
  followed by speech (`「『（(`) that isn't a sentence (no `、` or `。`), or, in a patch, a row of at most 24
  characters followed by a row starting with ASCII. 218 names on 19,157 messages.
- **Codes:** `#` and the next character, `%#` and the next, as placeholders (`{#心}`, `{%#黄}`). A `#` of the
  translation's own becomes `＃`.
- **Patches:** each changed file is its own "archive", named by its path in the game (`ReplacesArchive`), so
  `install` renames `spt/a01.spt` to `spt/a01.spt.BAK`. `IEngine.PatchSettings` adds `init2/printmessage.fxf` with
  `space -10` (or the profile's `space`), and `init2/game.fxf` when the profile sets `codeByte`.
- **Word wrap:** `fixed`, 576 pixels over cells of `fontSize` + `space` (48 columns), and `windowMessageNumber` less
  one row for the name (4).

## Risks

1. **Vanishing periods.** Single-byte mode may avoid them, and the engine's source should say why they vanish. If no
   setting fixes them, the fix is a stand-in character or a change to the program, which vnt has avoided so far.
2. **Long English lines.** 4–5 rows of 48 columns is less room than the Japanese, and messages can't be split yet.
   Single-byte mode would about double the room.
3. **Names tied to voices.** If the engine finds a voice by the displayed name, the names need a lookup the engine
   keeps.
4. **Picture formats.** JPEG and PACKBMP decoders are new code; writing back as PNG depends on the engine taking it.
5. **Other games.** Only one game has been looked at; other SystemNNN games may use other script layouts.
6. **Leads from another game.** VNTools' advice comes from Mugen Kairou 2 and a newer build of the engine; this
   game's 2010 build may lack parts of single-byte mode. 10.0 checks each lead before the code relies on it.

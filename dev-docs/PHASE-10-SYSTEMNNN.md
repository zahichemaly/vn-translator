# Phase 10 — SystemNNN engine (plan)

**Status:** planned (2026-12-12); nothing built yet. A proof of concept showed that the test game takes rebuilt
scripts with longer English text, and a rebuilt interface picture pack, with no change to its program. The findings
this plan rests on are in [mindead-blood.md](games/mindead-blood.md).

## Goal

The same commands that translate KiriKiri and Shiina Rio games work on games built on SystemNNN, Black Cyc's engine:
`init → inspect → unpack → export → translate → import → repack → install`. The test game is MinDeaD BlooD
Complete Edition (`bloodv7.exe`, 2010).

### Done when

1. **Detection:** `vnt init` recognizes the game as SystemNNN, and `vnt inspect` reports its scripts and their text,
   the picture packs and the settings files.
2. **Unpacking:** `vnt unpack` finds 38,285 messages in 28 scripts, with 220 speaker names and 93 choice options.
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
- **Pictures:** `.gtb` indexes and `.gpk` packs of entries with a 64-byte header. The Complete Edition's interface
  is 133 PNG entries in `sys0`; older ones are BMP, PACKBMP or JPEG, some with a mask. A repacked `sys0` with a
  re-encoded PNG of another size loads.

## Decisions (proposed)

| Topic | Decision |
|---|---|
| Code | Written from scratch, like the other engines. The formats were worked out by our own probes and checked in the game (see the note). |
| Project | A new `src/Vnt.SystemNNN` project; engine ID `systemnnn`, shown as "SystemNNN". |
| Detection | A game folder with `spt\*.spt` and `init2\*.fxf`. `spt\project.xtx` lists the scripts. |
| Reading | The files as they are: no keys, no extraction. `.spt` and `.fxf` are unscrambled with `0xFF`. |
| Writing scripts | Rebuild the text and symbol sections, keeping each unchanged string's original bytes (padding included), and move the header's addresses that point past them. The code is copied as it is. |
| Delivering the patch | **Replace the loose files.** `install` renames each original to `NAME.BAK` and puts ours in its place; `uninstall` renames them back. The same model as Shiina Rio's replaced archives, with each changed file in the role of an archive. How the pipeline lists "archives" for a folder of loose files is settled in 10.3. |
| Spacing | The patch always carries `printmessage.fxf` with the spacing set for English (`space -10`, or what 10.0 settles), and the other settings files that draw dialogue text. |
| Text encoding | Shift-JIS, the only encoding the engine reads. |
| Speaker names | The message's first line becomes a speaker name, translated through `names.json` like the other engines'. `charaname.xtx` follows the same names once 10.0 shows what it does. |
| Choices | The options are the symbols that choice records name. They keep their index; only their string changes. No other symbol is text. |
| Word wrap | `fixed` mode in columns: 48 at `space -10` (calibrated in 10.0), 4 rows after a name, 5 without. |
| Long translations | Not split into more messages at first: that means adding code records, which moves code addresses (jump tables, type-3 tables). `validate` reports lines that don't fit. Splitting, or a smaller font through the settings, comes later if needed. |
| Interface pictures | Exported as PNG for editing. An edited picture goes back as a PNG entry (`PACKTYPE=8A`), whatever its original type, if 10.0 shows the engine takes that. Reading JPEG and PACKBMP entries needs our own decoders (the standard library has none); PNG entries are read with the PNG code vnt has. |
| Interface text | Strings in `.fxf` files and the shown `.xtx` lists, as `system` lines. Never a key, a file name or a sound name. |

## References

| Source | License | Used for |
|---|---|---|
| Our probes and in-game checks | | Everything in this plan and the note |
| [GARbro](https://github.com/morkt/GARbro) | MIT | To check: whether it reads SystemNNN's picture packs, for the JPEG and PACKBMP entries. Read only, as for the other engines. |
| [VN_Translate_Repo](https://github.com/MasakatsuFunaki/VN_Translate_Repo) | GPL-3.0 | Translations of other SystemNNN games. **Its NOTICE reserves text and data mining and refuses its use for grounding or retrieval by AI models.** It was consulted at the start of the evaluation. This plan relies on our own findings only, and AI-assisted work doesn't use it further. Never copy code. |

## Milestones

### 10.0: Checks in the game (before code)

Each check is a probe-built file in a copy of the game, one look, and a restore, as in the proof of concept:

- **Periods:** a `space` between -10 and 1, MS Gothic in `nnnConfig2.exe`, or a stand-in for `.`. Whatever keeps
  48 or more columns and draws every period.
- **The backlog's spacing:** which `backlog.fxf` setting narrows it.
- **Choices:** English options on screen, from a save at a choice, and the game going on after one.
- **Names and voices:** a translated speaker name still plays its voice. What `charaname.xtx` changes.
- **Rows:** a sixth row is dropped. Do 4 rows after a name hold, and can `fontSize`/`nextY` fit more?
- **`.fxf` strings:** what keeps a value with spaces whole.
- **`.xtx` lists:** ASCII in the shown lists (music room titles), and in the sound lists.
- **Pictures:** an entry of another type (JPEG with a mask) replaced by a PNG entry.

### 10.1: Detection and `inspect`

- **The project** `src/Vnt.SystemNNN`, registered with the other engines.
- **`vnt init`** recognizes the game; **`vnt inspect`** lists the scripts with their text counts, the settings files
  and the picture packs.
- **The game map:** `TestGames.SystemNNN`, the engine in `GameMapTests`, the game's entry in `tests/games.json` and
  its row in `GAMES.md`.
- **Tests:** a `MinDeaDBlooDTests` class with the counts from the note.

### 10.2: Scripts

- **`.spt` reader and writer:** records, header, the text and symbol sections, the code records that name them.
- **`vnt unpack`/`export`:** messages, speaker names and choice options as lines, by script.
- **Round trip:** all 40 scripts byte for byte with no translations; with longer text, the same strings read back
  and every other record unchanged.

### 10.3: Patches

- **The folder as the source:** how the pipeline lists and replaces loose files.
- **`vnt repack`:** the changed scripts and `printmessage.fxf` with the spacing.
- **`vnt install`/`uninstall`:** `.BAK` per file; refuse a folder that isn't the game's.
- **In the game:** a translated line, from the normal pipeline.

### 10.4: English in the game

- **Word wrap:** `fixed` columns and the row limit, set up at `init` and calibrated with `repack --wrap-test`.
- **Names:** `names.json`, and `charaname.xtx` as 10.0 decides.
- **`vnt validate`:** rows that don't fit, characters outside Shift-JIS.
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

## Risks

1. **Vanishing periods.** If no setting fixes them, the fix is a stand-in character or a change to the program,
   which vnt has avoided so far.
2. **Long English lines.** 4–5 rows of 48 columns is less room than the Japanese, and messages can't be split yet.
3. **Names tied to voices.** If the engine finds a voice by the displayed name, the names need a lookup the engine
   keeps.
4. **Picture formats.** JPEG and PACKBMP decoders are new code; writing back as PNG depends on the engine taking it.
5. **Other games.** Only one game has been looked at; other SystemNNN games may use other script layouts.

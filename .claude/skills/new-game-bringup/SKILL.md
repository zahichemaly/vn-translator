---
name: new-game-bringup
description: Bring up vnt on a visual novel it hasn't been tested with, step by step - add it to the game map, inspect, unpack, survey the .scn, .ks or Shiina Rio .TXT scripts, round-trip checks, the per-engine pipeline tests, a few translated lines, in-game tests, and a dev-docs/games/<game>.md write-up. Use when the user asks to test vnt on another game, or when a game gives no text, wrong text, broken codes, unreadable archives or a patch the game rejects.
---

# Bringing up vnt on a new game

The procedure that found seven problems in Nikuniku (dev-docs/games/nikuniku.md), five in Meiki
(dev-docs/games/meiki.md) and two in NUKITASHI (dev-docs/games/nukitashi.md). Work through it in order; each step
lists what went wrong before, so look there first. The test games, their folders and their notes are in the game
map, tests/games.json (dev-docs/GAMES.md lists them for people).

**Ground rules:**
- **The game folder is read-only,** except for `vnt install`.
- **Game files never go into git:** keep them in the repo's `games/` folder, which git ignores, or outside the
  repo.
- **Probes are read-only too:** inspect with vnt and the probe scripts, don't modify the game.
- **Archives that fail their checksums:** when `vnt inspect` shows `Encryption  cxdec in …`, `vnt unpack --decrypt`
  works out the keys itself (SINCLIENT); otherwise, or when that fails, switch to the `encrypted-games` skill for
  steps 2–3, then come back.

## 1. Add the game to the map, then inspect it

1. **Pick an ID:** short and lower-case, after the game's name (`tsukikage`, `bloody-rondo`). It names the game's
   notes (`dev-docs/games/<id>.md`), its test class and its project.
2. **Add it to the map:** an entry in `tests/games.json` (`id`, `title`, `engine`, `path`, `notes` pointing at
   `dev-docs/games/<id>.md`, and `fromFolder` only for an encrypted game vnt can't decrypt), and a row in
   `dev-docs/GAMES.md` (title, engine, a link to the notes; no path).
   - **Paths:** relative to the repo root for `games/`, otherwise absolute, with `%ProgramFiles(x86)%`-style
     variables instead of a user name: the file is committed.
   - **Only there:** never write the game's folder in its notes, other docs or skills; say "its `path` in
     `tests/games.json`" instead. `GameMapTests` fails when a note repeats a path, or an entry's notes are missing.
   - **Shiina Rio:** use the install its registry key names (`vnt inspect` shows it), since the game reads that one.
3. **Build** (`dotnet build`, see CLAUDE.md) and use the debug build where it is,
   `artifacts/bin/Vnt.Cli/debug/vnt.exe`, not a copy in a scratch folder. Projects go to its `projects/` folder.
4. `vnt init "<game folder>" --name <id>` creates the project and reports word-wrap detection. Pass
   `--project <id>` to the later commands.
5. `vnt inspect` reports:
   - **Archives:** in load order, with header, index, decoy entry and `time` chunks.
   - **Encryption:** the share of sampled files that fail their checksums.
   - **Scripts:** counts per type (`.scn`, `.ks`, `.tjs`, …).
   - **Patch loading:** how the game loads patches (read from `system/Initialize.tjs`) and which root files of
     `data.xp3` can't be replaced.
   - **Our patch name:** `patch.xp3`, or the next free number.
   - **Shiina Rio:** `RIO.INI`, the registered install, the archives, `Keys  found in <exe>`, and the known game
     with its extra steps. A step marked "not supported yet" means vnt needs its code (see step 3).

## 2. Unpack and count

- `vnt unpack`; `vnt unpack --decrypt` for cxdec games (it asks without the option, and this shell isn't a terminal);
  `vnt unpack --from-folder <extracted files>` for other encrypted games.
- **Compare the counts** with anything independent: VNDB, a readme, an earlier patch, or the survey in step 3.
- **0 lines found:** `unpack` warns about it. Check which files the script formats accept (`CanHandle`) and what
  `vnt inspect` lists.
  - **Before:** `.scn` was limited to `*.ks.scn`, and Nikuniku's scenarios are `*.txt.scn`.
  - **Before:** `.ks` wasn't read at all, and Meiki's story is in `.ks` scripts.
- **Shiina Rio "its zlib data is damaged":** the keys vnt found are wrong for some entries, most likely the
  picture's length. NUKITASHI's small entries allowed two lengths; larger ones settle it once vnt knows the game's
  extra steps. Probe each length against every encrypted zlib entry (see `ExecutableKeys`).
- **Shiina Rio "extra encryption step … not supported yet":** port the variant from GARbro's
  `ArcFormats/ShiinaRio/WarcEncryption.cs` (MIT) into `WarcExtraStep`, with a known answer from
  `warc_extra_vectors.py`. NUKITASHI's `UshimitsuCrypt` was one.
- **Duplicate-name warning from `--from-folder`:** the folder has copies made by other tools. Use a folder with
  only the game's own files, or check the kept copy is the original.

## 3. Survey the scripts

```
python -I -X utf8 .claude/skills/new-game-bringup/scripts/scn_survey.py "<project>\raw"
```

For each finding, check the matching vnt behaviour.

| Survey line | What to check | What happened before |
|---|---|---|
| files without scenes | Data tables give no text and no translation file | `charvoice.scn`, `classlist.scn`, `scenelist.scn` |
| text layouts / entry lengths | v1 `[name, display, text, voice, flag, state, nowait, speech, search]` or v2; extra values handled | 9-value entries carry speech and search copies |
| line breaks | Translators must see line breaks, never `{\n}` placeholders; `repack` must write the file's own form | Game 1 uses newline characters, game 2 the `\n` escape |
| formatting codes | Every code must become a `{placeholder}` | `%p-1;` (negative pitch) wasn't recognised |
| speech/search copies | Translated lines must update them; untranslated lines must keep them | They stayed Japanese |
| ruby readings | Stay as plain text; `CheckTranslation` flags `[` in English | |
| speakers | Become `names.json`; display names win over internal names | |

For `.ks` (KAG) scripts:

```
python -I .claude/skills/new-game-bringup/scripts/ks_survey.py "<project>\raw"
```

| Survey line | What to check | What happened before |
|---|---|---|
| tags ending text lines | The page end (`[p]`, or the game's own macro such as `[ps]`) ends a message without configuration | The third game ends every page with `[ps]` |
| tags after text on a line | Each must be in `KagParser.InlineTags`, or it splits the message | `[r]` (line break), `[l]` (placeholder), `[ruby]` |
| tags before text on a line | Name tags give speakers; their attribute is what `names.json` translates | `[name fn="双葉"]`; ruby on a message's first character |
| macros used around text | Read their definitions: does the name macro print the attribute, does the page macro contain `[p]`? | `name` prints `%fn` with `[ch text=…]`; `ps` contains `[p]` |
| literal `[` or `《` in text | Ruby shows as `[よみ]字`; check `《…》` isn't misread | The third game uses `《…》` as title brackets |
| (vnt's line count is too high) | Tag lines read as text: a stray quote in a tag | `charac="…"" leftc=…` in 40 tags; KAG only quotes at a value's start |
| line mode (KAGEX) | Scripts with `【name】` lines or `[nor]`: vnt's line-mode count matches `messages`; read the game's `MainWindow.tjs` (`setLineMode`, `parseCh`, `parseR`) | SINCLIENT: 33,447 messages, 659 `[nor]` joins; before line mode, name lines were text and ruby split messages |
| tags with `'` or `\|` in the name | KAGEX ruby (`[字'よみ]`, `[字\|よみ]`): text, not tags | SINCLIENT's `[瞠'みは]` split messages and lost its text |

For the interface text of KAGEX `.tjs` scripts (settings menus and their options, joined captions, message maps, text a
variable holds for a message box, dialog buttons), count with a regex probe independent of vnt's tokenizer:

```
python -I -X utf8 .claude/skills/new-game-bringup/scripts/tjs_ui_probe.py "<project>\raw"
```

It lists each find by rule. vnt should offer the same lines, less any whose text the game also looks things up by
(unpack's "Left out" line): Beyond Clouds compares its "オーバーレイ" option, and Nikuniku splits a `Key:` off its notices.

For Shiina Rio, the `.TXT` story scripts, then each archive's index:

```
python -I -X utf8 .claude/skills/new-game-bringup/scripts/rio_txt_survey.py "<project>\raw"
python -I -X utf8 .claude/skills/new-game-bringup/scripts/warc_index.py "<game>\<NAME>_T.WAR"
```

| Survey line | What to check | What happened before |
|---|---|---|
| messages | vnt's dialogue count; the choices come on top, from `SRC_MAIN.SCN` | NUKITASHI: 49,079 messages and 5 options |
| speakers | `【名前】` lines become `names.json`; names over 18 bytes don't show | `【A/B】` names in NUKITASHI, still to check in the game |
| inline codes | Ruby shows as `[よみ]字`; malformed codes stay as written | NUKITASHI's scripts write 5 rubies wrong |
| `.TXT` files that aren't story | A font's license read as messages | `ROUNDED-X-MGENPLUS-1M.TXT` in `NUKITASHI_D.WAR` |
| flags | `0x40000000`/`0x20000000` need the known game's decode table | Most of NUKITASHI's entries |

Then the interface: the text of the `.SCN` system scripts, and the `.S25` pictures vnt offers (the data
archive's, and any the scripts load):

```
python -I -X utf8 .claude/skills/new-game-bringup/scripts/scn_ui_survey.py "<project>\raw\START.SCN" "<project>\raw\PLAUNCH.SCN"
python -I -X utf8 .claude/skills/new-game-bringup/scripts/s25_survey.py select "<game>" "<project>\raw"
python -I -X utf8 .claude/skills/new-game-bringup/scripts/s25_survey.py compare "<project>\raw" "<project>\store\originals"
```

| Survey line | What to check | What happened before |
|---|---|---|
| interface texts | vnt's `system` lines; the room is the Japanese's bytes | NUKITASHI: 11, with its menu bar |
| developer errors | Left out; a player-facing message mistaken for one stays Japanese | `$EX,…エラー` messages in all three games |
| pictures per file | vnt's "interface images" count; a patch's or update's own screens | Libra draws its title from the X-rated patch's `TITLE2.S25` |
| `compare` | vnt's PNGs match the probe's decoding | Incremental frames (Libra) decode once per row reference |
| named but not shipped | Scripts name pictures the game doesn't have | NUKITASHI's `b\eyecom*.s25` |

Then the tables the game looks speakers up in by name, from a folder of every file (`vnt unpack --all`):

```
python -I -X utf8 .claude/skills/new-game-bringup/scripts/rio_name_tables.py tables "<project>\raw"
python -I -X utf8 .claude/skills/new-game-bringup/scripts/rio_name_tables.py faces "<project>\raw"
```

| Survey line | What to check | What happened before |
|---|---|---|
| a file with speaker names | A table vnt must write translated names into; a new one needs `RioNameTableFormat` to know its layout | NUKITASHI's faces (`FAUTOTBL.BIN`), BLOODY RONDO's standing pictures (`WINTBL.BIN`) |
| `faces`: a table speaker, no `$FACE`, no face set | With `$FACE_AUTO,1` the game shows that speaker's face by itself, found by name | NUKITASHI: 3,365 messages; `「くうぅ……っ！？」` checked in the game |

**Read the game's own scripts** when they're readable (`raw/`, or the extracted folder). They settle questions
the survey can't:
- **`system/Initialize.tjs`:** patch loading order, flat patches.
- **`system/StorageData.tjs`:** what each value of a text entry means.
- **`system/TextTagConverter.tjs`:** the exact code grammar.
  - **Where to change:** `ScnText.ControlCode` in vnt, and the pattern in `scn_survey.py`, kept in sync.
- **`main/Config.tjs`:** message window size, margins, font size, `MessageDefaultFontFace`.
- **Font registration:** pre-rendered fonts (`mapPrerenderedFont`, `"face" => "base"`), or bundled fonts
  (`sysscn/embfontlist.tjs`).

**SystemNNN: when a scene or choice is reached.** `nnn_routes.py` reads the control code, never the dialogue, and
lists what each chart node and each choice needs and sets (`dev-docs/games/extravaganza.md`):

```
python -I -X utf8 .claude/skills/new-game-bringup/scripts/nnn_routes.py routes "<game>"
python -I -X utf8 .claude/skills/new-game-bringup/scripts/nnn_routes.py dump "<game>" <script>
```

## 4. Round trips and real-game tests

**The per-engine tests run on the game as soon as it's in the map** (step 1). Run them first:

```powershell
& "C:\Program Files\dotnet\dotnet.exe" test --project tests/Vnt.Cli.Tests --filter "FullyQualifiedName~Games"
```

- **What they check:** `KiriKiriGameTests` and `ShiinaRioGameTests` (in `tests/Vnt.Cli.Tests/Games/`) run the whole
  pipeline: every script takes its Japanese back unchanged, and a dialogue line, its speaker's name, an interface
  line or a choice, and an interface image end up in the patch, read back as the game reads it. Nothing is
  installed.
- **Its counts:** add the game's `vnt unpack` line to the class's `Unpacked` list, with where each number comes
  from.

**Then the game's own class**, `tests/Vnt.<Engine>.Tests/Games/<Game>Tests.cs`, in the style of `TsukikageTests`
(KiriKiri) or `NukitashiTests` (Shiina Rio):
- **Its folder:** `TestGames.FolderOrSkip("<id>")`; never an environment variable.
- **Round trip:** every `.scn` file reads, writes and reads back to an identical value tree.
- **Counts:** dialogue lines and choices; IDs are unique.
- **Codes and line breaks:** no line break is a placeholder, and no code is left outside a placeholder.
- **Untouched lines:** putting every line's Japanese back into the original file changes nothing.
- **Wrap detection:** the detected width, font and `minScale`.
- **Shiina Rio:** the keys (executable, version, picture length, helper numbers, known game), every script
  decrypted to clean text, the menus, and a patch read back through the game's steps.
- **What only this game shows:** a pipeline test in the engine's class, named after the game (like
  `Nikuniku_FromExtractedFiles_PatchDecryptsTheWayTheGameDoes`).

**Counts in tests:** take them from an independent probe. Before trusting a number, check it with a second
method (for example the survey and vnt).

## 5. A few translated lines

1. `vnt export`, then translate in `translation/…json`:
   - a plain line
   - a line with codes (keep every `{placeholder}`)
   - a line long enough to wrap
   - a speaker name in `names.json`
2. `vnt import`, `vnt validate`, `vnt repack`.
3. Compare the original and the built file:

   ```
   python -I -X utf8 .claude/skills/new-game-bringup/scripts/scn_survey.py --diff "<project>\raw\<script>" "<project>\build\files\<script>"
   ```

   Only the translated text, its copies and display names may change.

   **Watch for:** line breaks inside a placeholder. That's how the wrap bug that split `{%fＭＳ ゴシック;}`
   showed up.

## 6. In-game tests (the user plays, you prepare)

Ask the user before each launch, and say exactly what to look at.

1. **Does the game load our patch?**
   - **Build it:** `vnt repack --wrap-test`, then `vnt install`. Or `vnt repack --test`, which adds narration, a
     speaker with a test name, an overflowing line, symbols, choices and interface text to the ruler, and lists
     where each went and which cases the game can't show (dev-docs/TEST-PATCH.md).
   - **Which script:** the test goes into the first story script (one with speakers), guessed from the file names.
     Check the script name it prints is one a new game reaches; otherwise pass `--script <path>`.
   - **Finding the start script:** `vnt repack --flag-scripts`, then `vnt install`: every script's first dialogue
     line shows the script's name, so the first line of a new game names the script it opens with. Record it in the
     game's note, and give it to `--test` with `--script`. It also checks that the game runs with every script
     patched.
   - **What to do:** start a new game.
   - **A crash or "invalid psb file":** the game decrypts our patch too; see `encrypted-games`.
   - **A script error box** (KiriKiri, such as "Syntax error" at `start.ks`): read `krkr.console.log` in the game's
     save folder (`savedata/`); it ends with the TJS error and a trace of the functions involved. Tsukikage's named
     `getSpeechText`, which evaluates a line's speech copy (dev-docs/games/tsukikage.md).
2. **Width:**
   - **Read the ruler:** the user counts the digits on the first row.
   - **Compute it:** width = count × the digit width the command prints.
   - **The rounding caveat:** if the game rounds advances to whole pixels (GDI does), the safe lower bound is
     count × the rounded digit width.
   - **Apply it:** `vnt config wrap-width <n>`.
3. **Rows:** the game may draw extra rows over the window's buttons instead of starting a new page.
   - **Set the row count:** `maxLines` in `project.json`.
   - **Fonts drawn at any size:** `vnt config wrap-min-scale 80`. Then check that the shrunk third test line
     fits.
4. **Real text:**
   - **Build it:** `vnt repack`, then `vnt install`.
   - **What to check:** the translated opening lines show, names show, and line breaks fall where vnt put them.
5. **Clean up:**
   - **Remove the patch:** `vnt uninstall`, with the game closed, since a running game locks `patch.xp3`.
   - **Rerun the tests:** every test; the game map gives every game's folder. Tests fail while a test patch is
     installed.

## 7. Record it

Write `dev-docs/games/<id>.md`, named after the game's ID in the map, with the same sections as
`dev-docs/games/nikuniku.md` (or `nukitashi.md` for Shiina Rio):
- title table
- files in the game folder
- archive format
- scripts
- scenario text
- patch loading
- message font and word wrap
- what vnt needed to change
- run table
- in-game tests
- round-trip targets
- how tests use it
- not checked yet

Then:
- **The map:** the entry's `notes` in `tests/games.json` points at the new file, and the game's row in
  `dev-docs/GAMES.md` links it. The notes' Location row names the map entry, not the folder.
- **PLAN.md:** add a status bullet for the game.
- **Commit:** only when the user asks.

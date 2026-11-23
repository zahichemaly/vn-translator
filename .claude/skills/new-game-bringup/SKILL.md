---
name: new-game-bringup
description: Bring up vnt on a visual novel it hasn't been tested with, step by step - inspect, unpack, survey the .scn or .ks scripts, round-trip checks, a few translated lines, in-game tests, and a dev-docs/TEST-GAMEn.md write-up. Use when the user asks to test vnt on another game, or when a game gives no text, wrong text, broken codes or a patch the game rejects.
---

# Bringing up vnt on a new game

The procedure that found seven problems in the second test game (dev-docs/TEST-GAME2.md) and five in the third
(dev-docs/TEST-GAME3.md). Work through it in order; each step lists what went wrong before, so look there first.

**Ground rules:**
- **The game folder is read-only,** except for `vnt install`.
- **Game files never go into git:** keep them in the repo's `games/` folder, which git ignores, or outside the
  repo.
- **Probes are read-only too:** inspect with vnt and the probe scripts, don't modify the game.
- **Archives that fail their checksums:** switch to the `encrypted-games` skill for steps 2–3, then come back.

## 1. Set up a scratch workspace

1. Publish (see CLAUDE.md), then copy `artifacts/publish/Vnt.Cli/release_win-x64/vnt.exe` into a scratch folder.
   Projects go to its `projects/` folder.
2. `vnt init "<game folder>"` creates the project and reports word-wrap detection.
3. `vnt inspect` reports:
   - **Archives:** in load order, with header, index, decoy entry and `time` chunks.
   - **Encryption:** the share of sampled files that fail their checksums.
   - **Scripts:** counts per type (`.scn`, `.ks`, `.tjs`, …).
   - **Patch loading:** how the game loads patches (read from `system/Initialize.tjs`) and which root files of
     `data.xp3` can't be replaced.
   - **Our patch name:** `patch.xp3`, or the next free number.

## 2. Unpack and count

- `vnt unpack`, or `vnt unpack --from-folder <extracted files>` for encrypted games.
- **Compare the counts** with anything independent: VNDB, a readme, an earlier patch, or the survey in step 3.
- **0 lines found:** `unpack` warns about it. Check which files the script formats accept (`CanHandle`) and what
  `vnt inspect` lists.
  - **Before:** `.scn` was limited to `*.ks.scn`, and the second game's scenarios are `*.txt.scn`.
  - **Before:** `.ks` wasn't read at all, and the third game's story is in `.ks` scripts.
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

**Read the game's own scripts** when they're readable (`raw/`, or the extracted folder). They settle questions
the survey can't:
- **`system/Initialize.tjs`:** patch loading order, flat patches.
- **`system/StorageData.tjs`:** what each value of a text entry means.
- **`system/TextTagConverter.tjs`:** the exact code grammar.
  - **Where to change:** `ScnText.ControlCode` in vnt, and the pattern in `scn_survey.py`, kept in sync.
- **`main/Config.tjs`:** message window size, margins, font size, `MessageDefaultFontFace`.
- **Font registration:** pre-rendered fonts (`mapPrerenderedFont`, `"face" => "base"`), or bundled fonts
  (`sysscn/embfontlist.tjs`).

## 4. Round trips and real-game tests

Add opt-in tests for the game in the style of `SecondGameTests` and `RealGamePipelineTests`:
- **Gating:** they run only when `VNT_TEST_GAMEn` is set.
- **Round trip:** every `.scn` file reads, writes and reads back to an identical value tree.
- **Counts:** dialogue lines and choices; IDs are unique.
- **Codes and line breaks:** no line break is a placeholder, and no code is left outside a placeholder.
- **Untouched lines:** putting every line's Japanese back into the original file changes nothing.
- **Wrap detection:** the detected width, font and `minScale`.
- **Whole pipeline:** `init` → `unpack` → `export` → a translated line → `import` → `repack`, then read the line
  back from the built patch.
- **Leave no trace:** compare the game folder's `.xp3` files before and after, so nothing is installed.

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
   - **Build it:** `vnt repack --wrap-test`, then `vnt install`.
   - **Which script:** the test goes into the first story script (one with speakers). Check the script name it
     prints is one a new game reaches; otherwise pass `--script <path>`.
   - **What to do:** start a new game.
   - **A crash or "invalid psb file":** the game decrypts our patch too; see `encrypted-games`.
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
   - **Rerun the tests:** every test, with all `VNT_TEST_GAME*` variables set. Tests fail while a test patch is
     installed.

## 7. Record it

Write `dev-docs/TEST-GAMEn.md` with the same sections as `dev-docs/TEST-GAME2.md`:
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
- **README:** link the new file from its documentation list.
- **PLAN.md:** add a status bullet for the game.
- **Commit:** only when the user asks.

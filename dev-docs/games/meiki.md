# Meiki

A third KiriKiri game, and the first whose story is in KAG `.ks` scripts instead of compiled `.scn` scenarios.
Findings come from an inspection of the game files on 2026-11-23; the game's own files weren't modified. The
in-game test patch described below is installed by `vnt install` and removed by `vnt uninstall`.

| | |
|---|---|
| Title | 冥契のルペルカリア (2021) |
| Location | The `path` of `meiki` in `tests/games.json`, in the repo's `games/` folder (git ignores it; game files are never committed) |
| Engine | KiriKiri 2 (`冥契のルペルカリア.exe`) with plain KAG |
| Script system | `.ks` scenarios (Shift-JIS) for the story and the system; no `.scn` |
| Main difference from the first two games | **The story is in `.ks` scripts**, which vnt couldn't read before |

## Files in the game folder

| File | Size | Notes |
|---|---|---|
| `冥契のルペルカリア.exe` | 3.7 MB | Game executable |
| `data.xp3` | 1.78 GB | The only archive: 2,288 entries (images, music, scripts) |
| `AlphaMovie.dll`, `krmovie.dll`, `windowEx.dll`, `wuvorbis.dll` | | Plugins, in the game folder itself; no `plugin/` folder and no `.tpm` |
| `README.txt` | | The readme of an earlier English fan patch (its `patch.xp3` isn't in the folder) |
| `savedata/`, `sys/`, `unins000.*` | | Save data, system data, uninstaller |

## XP3 archive format

- **Index:** header version 2, a zlib-compressed index, the `0x80000000` "protected" flag and the `$$$` decoy
  entry, like the first two games. Unlike them, there are no `time` chunks.
- **Not encrypted:** every sampled file passes its checksum.
- **Contents:**
  - **Media:** 1,091 `.png`, 937 `.jpg`, 84 `.ogg`.
  - **Scripts:** 135 `.ks`, 33 `.tjs`, 1 `.txt`, 1 `.ini`, all Shift-JIS.

## Scripts

| Kind | Where | Count | Notes |
|---|---|---|---|
| Story | `scenario/scenario*.ks` | 94 | One message per label section, in Shift-JIS |
| System | `scenario/first.ks`, `scenario/system_*.ks`, `scenario/album.ks`, … | 11 | `first.ks` defines macros such as `ps` |
| Macros | `scenario/macro/*.ks` | 15 | Character, background and window macros (`name`, `rireki-c`, `mess`) |
| Plugins | `others/*.ks` | 15 | `LayerMotionPlugin.ks` ends with 11 lines of demo text |
| Interface text | `system/*.tjs`, `others/afterinit.tjs` | 6 scripts | 93 lines (2026-11-24); 2 more left out as lookup keys. `afterinit.tjs` adds 16 menu items with `new KAGMenuItem(` and each argument on its own line |
| Interface pictures | `image/`, `system/` | 219 | Buttons, dialogs and config captions. Faces (`kao/`), CGs (`eff/`) and gallery thumbnails (`cg-sam/`) are art, which taught vnt those folder names ([UI-TEXT-AND-IMAGES.md](../UI-TEXT-AND-IMAGES.md)) |

## Scenario text

**The pattern every message follows:**

```
*label002730|
[rireki-c fn='一幕演出19' bgm='03_dialog']
[hbutton graphic=log-jump idx=15 exp="tf.jump = askYesNo('ジャンプしますか？') , … kag.process('scenario02-3.ks','*label002730')"]
[cs]
[name fn="双葉"]「…………！」[ps]
```

- **Labels:** each message has its own `*labelNNNNNN|` label, used by the backlog's jump buttons. 23 label
  sections hold a second page.
- **Speakers:** `[name fn="双葉"]`. The game's `name` macro (`scenario/macro/macro.ks`) prints `%fn` with
  `[ch text=…]`, so translating the attribute translates the name plate.
- **Page end:** `[ps]`, a macro in `first.ks` that contains `[p]`.
- **Line breaks:** `[r]`. Lines also start with a full-width space (`　`) for indentation.
- **Codes inside messages:**
  - **`[l]`:** a click wait, 23 inside messages.
  - **`[ruby text=丶]字`:** ruby, 234 of them, mostly emphasis dots.
- **Literal brackets:** the text uses `《…》` as title brackets (`《ハムレット/Hamlet》`). That's why vnt shows ruby as
  `[丶]字`, not `字《丶》`.
- **A typo vnt must tolerate:** 40 `[rireki-c …]` tags have a doubled quote (`charac="…50"" leftc="92"`). KAG reads
  them fine, because a quote only quotes when it starts a value.
- **Choices:** none as text. The scripts mark them only in comments (`;選択肢`), and buttons are images.

**Counts** (vnt, checked independently):

| What | Count |
|---|---|
| Messages in `scenario/` | 24,527: 24,505 label sections with text, plus 23 second pages |
| Demo text in `others/LayerMotionPlugin.ks` | 11 |
| Total | **24,538 lines in 97 scripts**, about 710,000 characters |
| With a speaker | 14,271, from 56 distinct speakers |
| Line breaks (`[r]`) | 2,521 |

## How the game loads patches

- **Load order:** `system/Initialize.tjs` loads `patch.xp3`, then `patch2.xp3`, `patch3.xp3`, … (reported by
  `vnt inspect`).
- **Fixed file:** `startup.tjs` sits at the root of `data.xp3`, so a patch can't replace it.
- **Our patch name:** `patch.xp3`.
- **Patched scripts:** written as UTF-16 with a byte order mark, like the `.tjs` files the first game accepted.
  The in-game test checks that this game also accepts them for `.ks`.

## Message font and word wrap

- **What vnt detected from `Config.tjs`:**
  - 69 columns, font size 35, letter spacing −1, 4 rows
  - fixed mode, since the archive has no font file and the game uses a system font
- **The message font is Meiryo,** a Windows system font:
  - **Where it's set:** `system/Config.tjs` sets `userFace = "メイリオ ,ＭＳ ゴシック ,ヒラギノ角ゴシック ,ＭＳ Ｐゴシック"` (the first one
    installed wins), not bold, size 35, letter spacing −1, line spacing 12.
  - **Widths:** its Latin letters are proportional. At 35 px with the −1 spacing:
    - `0` 20.7 px
    - `a` 19.3 px
    - `m` 32.6 px
    - `W` 34.1 px
    - a space 10.9 px
  - **Why fixed mode is risky:** it counts each letter as one column, so lines with wide letters would overflow.
    Measuring with `C:\Windows\Fonts\meiryo.ttc` is the accurate setting.
- **The real message layer,** from the `name` macro in `scenario/macro/macro.ks`:
  - `message0` at `left=300`, 1,500 px wide
  - margins 69 px (left) and 280 px (right), so a 1,151 px text area
  - the name plate in a separate layer, at font size 37
- **Calibrated settings:** proportional, 1,151 px, `C:\Windows\Fonts\meiryo.ttc` at 35 px, pitch −1, 3 rows,
  `minScale` 80 (see "In-game test"). `vnt init` doesn't detect these yet; they're set by hand in `project.json`.

## What vnt needed to change

1. **`.ks` scripts:**
   - **Problem:** vnt read only `.scn`, so `unpack` extracted 0 of 2,288 files and reported "Found 0 lines in 0
     scripts" with no explanation.
   - **Fix:** a KAG script format (`KagParser`, `KsScriptFormat`):
     - **Lines:** labels, comments, `@` commands, `[tags]` and text, skipping `iscript` and `macro` blocks.
     - **Messages:** each runs to the first tag that isn't inline.
     - **Codes:** `[r]` becomes a line break, other inline tags become `{[tag]}` placeholders, and ruby shows as
       `[よみ]字`.
     - **Speakers:** they come from name tags.
     - **IDs:** they follow the labels (`#label002730.0`).
     - **Writing back:** translations are spliced back by position. Untranslated scripts stay byte for byte.
2. **A silent empty result:** `unpack` now warns when it finds no text, and points to `vnt inspect`.
3. **Stray quotes in tags:** a quote only quotes at the start of an attribute value, as in KAG. Before the fix,
   40 tag lines were read as text.
4. **The wrap test's script:**
   - **Problem:** it used the first script in name order. That would have been `others/LayerMotionPlugin.ks`
     here, and `main/dummy_scene.ks` in the second game now that `.ks` files are read.
   - **Fix:** it now picks the first story script (one with speakers), and `--script` chooses one by hand.
5. **A safe folder swap:**
   - **Problem:** `unpack` deleted the old `raw/` folder before moving the new one in. A failed move (here, an
     access-denied error from a sandboxed shell) lost it.
   - **Fix:** the old folder is now set aside and put back on failure, and moves are retried briefly.
6. **Shrinking long lines in `.ks`:**
   - **Problem:** the window holds 3 rows and draws a 4th over the save/load bar, and `.ks` had no way to draw a
     line smaller.
   - **Fix:** `[font size=N]` before the line and `[font size=default]` after it. The game's
     `MessageLayer.setFont` changes only the size for these, while `[resetfont]` would also reset the face and
     colour. KAG sizes are whole pixels, so the size is rounded down (90% of 35 px is 31).
   - **Safe here:** story messages never contain font tags of their own; the 21 `[font]` tags are in system and
     menu scripts.

**What the first two games now gain:** their `.ks` files are read as well.
- **First game:** 131 lines of config and FAQ help pages, now 50,504 lines in 110 scripts.
- **Second game:** 167 lines of help pages and test scenes, now 17,584 lines in 75 scripts.
- **A known limitation:** help pages are split around their link tags.

## Run with vnt

| Step | Result |
|---|---|
| `vnt init` | Project created. Word wrap: 69 columns, up to 4 lines (detected) |
| `vnt inspect` | Not encrypted; 135 `.ks` scripts hold the story; our patch will be `patch.xp3` |
| `vnt unpack` | 135 files, **24,538 lines in 97 scripts** |
| `vnt repack --wrap-test` | The ruler, sample and closing line replace the first three messages of `scenario/scenario01-1.ks`. Only those messages change; tags and labels stay |
| `vnt repack --wrap-test` (Meiryo) | 1,151 px with Meiryo at 35 px, pitch −1, 4 rows; one digit is 20.74 px |
| `vnt repack --wrap-test` (3 rows, `minScale` 80) | Ruler, 3-row sample, a line drawn at 90% with `[font size=31]`, closing line |

## In-game test

Each word-wrap test patch was installed as `patch.xp3`, then removed with `vnt uninstall`.

1. **Start a new game: the ruler showed.** The game reads `.ks` scripts from our patch:
   - written as UTF-16, though its own are Shift-JIS
   - stored flat
   - with no `version.dll`
2. **Calibrated,** with the project switched to proportional mode and Meiryo:
   - **Width:** the ruler showed **55 digits** on its first row. 55 × 20.74 = 1,141 px fits and 56 × 20.74 =
     1,161 px doesn't, so the 1,151 px text area from `macro.ks` is right and stays.
   - **Sample:** words weren't split, and rows 1–3 ended close to the right edge without running past it.
   - **Rows:** the 4th row overlapped the Q.SAVE / Q.LOAD bar, so `maxLines` is now 3. Like the second game, the
     game draws extra rows over the buttons instead of starting a new page.
   - **Shrinking, confirmed:** lines over 3 rows are now drawn smaller with `[font size=31]` …
     `[font size=default]` (`minScale` 80). In a second test patch, the third line was drawn at 90% (31 px) and
     fit in 3 rows, clear of the bar, and the line after it was back at full size.
3. **Cleaned up:** `vnt uninstall`, with the game closed.

## Round-trip targets

- **Untouched scripts:** putting every message's Japanese back into each of the 135 `.ks` files gives the
  identical file. **Passing.**
- **Counts:** 24,538 lines, 24,527 of them in `scenario/`; 14,271 with a speaker; 2,521 line breaks; 23 `[l]`
  placeholders; unique IDs. **Passing.**
- **One translated message:** only that message's text and the speaker's name tags change, and the result reads
  back with the translation. **Passing.**
- **Whole pipeline:** `init` → `unpack` → `export` → a translated line → `import` → `repack`. The line comes
  back from `patch.xp3`, wrapped with `[r]`, in a UTF-16 `scenario02-3.ks`. **Passing.**

## How tests use it

Tests read its folder from the game map ([GAMES.md](../GAMES.md), `tests/games.json`) and are skipped when it
isn't on the PC: `MeikiTests`, and in `KiriKiriGameTests` the whole pipeline, as for every KiriKiri game, and a
line wrapped with `[r]`. They read `data.xp3` directly, since it isn't encrypted.

## Not checked yet

- Real translated text in the game.
- How long English names fit the name plate.
- Whether the game shows choices anywhere, and how.
- UI text in the 33 `.tjs` files (the rest of phase 3).
- Whether `others/LayerMotionPlugin.ks`'s demo text is ever shown.

# Tsukikage

A fourth KiriKiri game, and the first on KiriKiri Z. vnt read it without changes. Findings come from vnt's debug build
and the probe scripts on 2026-11-26; the game folder wasn't modified.

| | |
|---|---|
| Title | 月影のシミュラクル 解放の羽 |
| Location | The `path` of `tsukikage` in `tests/games.json`, in the repo's `games/` folder (git ignores it; game files are never committed) |
| Engine | KiriKiri Z (`tuki2.exe`) with KAGEX |
| Script system | Compiled `.txt.scn` scenarios (PSB v3) for the story, `.ks` / `.tjs` for the system and UI; most `.tjs` are compiled |
| Main difference from the other KiriKiri games | **179 of the 221 `.tjs` scripts are compiled TJS2 bytecode**, so few interface lines are offered |

## Files in the game folder

| File | Size | Notes |
|---|---|---|
| `tuki2.exe` | 4.5 MB | Game executable, plus `.sig` |
| `data.xp3` | 416 MB | Main archive: 1,109 files (scripts, interface pictures, fonts) |
| `evimage.xp3`, `fgimage.xp3` | 439 MB, 82 MB | CGs (303 files) and sprites (504) |
| `video.xp3`, `voice.xp3` | 163 MB, 485 MB | 12 movies, 3,986 voices |
| `plugin/` | | `KAGParserEx.dll`, `PackinOne.dll`, `extNagano.dll`, `extrans.dll`, `AlphaMovie.dll` and others |
| `tuki2_EN.exe`, `tukiPatch.dll`, `tuki2_EN.cf` | | **A fan patch** (2021) translating the first two endings; `readme.txt` is its readme. Its `.cf` saves into `save_EN`. |
| `コンプリート.txt.scn` | 58 KB | A loose scenario at the folder's root (2024), not part of the game's archives |
| `BootStrap.exe`, `ファイル破損チェックツール.*`, `Uninstall.exe` | | Launcher, file check tool, uninstaller |

`vnt inspect` names the engine from `tuki2.exe` and lists `tuki2_EN.exe` too.

## XP3 archives

- **Layout:** header version 2, a compressed index, `time` chunks and the `$$$` decoy entry, as in Beyond Clouds.
- **Not encrypted:** all 83 sampled files pass their checksums.
- **Root files a patch can't replace:** `AppConfig.tjs`, `currev.ini` and `startup.tjs` at the root of `data.xp3`.
- **No official patch:** our patch is `patch.xp3`.

## Scripts

| Kind | Where | Count | Format |
|---|---|---|---|
| Story scenarios | `data.xp3` → `scn/*.txt.scn` | 87 | PSB version 3, all with text; no data tables |
| `.ks` scripts | `data.xp3` | 31 | Shift-JIS; text only in 3: the help and config pages (`sysscn/brows_help.ks`, `brows_conf.ks`) and a replay test (`scenario/dummy_replay.ks`) |
| `.tjs` scripts | `data.xp3` | 221 | **179 compiled** (they start with `TJS2100`), among them `system/Initialize.tjs` and `startup.tjs`; 42 plain Shift-JIS |
| Interface pictures | `image/`, `sysscn/`, `system/`, `uipsd/` and others | 122 | PNG |

### Scenario text

From `scn_survey.py`, matching what vnt finds:

- **Totals:** 13,780 dialogue lines and 26 choices, about 346,000 characters. Scene titles are empty.
- **Text entries:** the v1 layout; 4,386 of them have the speech and search copies, as in Nikuniku.
- **Speakers:** 21, led by 誠一 (3,063 lines) and 零 (1,371). `display_name` is set on 389 lines.
- **Line breaks:** the `\n` escape, 4,908 of them, as in Nikuniku.
- **Ruby:** 47 readings (`[せいいち,1]誠一`); no other codes.

### Interface text

- **11 lines in 4 plain scripts:** `main/Config.tjs` (the title `吉里吉里`), `main/custom.tjs` (yes/no questions and
  window titles of the sprite viewer), `main/scnchart.tjs` and `main/scnchart_ui.tjs` (the scene chart).
- **The compiled scripts aren't read:** their strings are in the bytecode's constant area (UTF-16), so their interface
  text isn't offered. KiriKiri also loads a plain `.tjs` in place of a compiled one, so a patch could replace one, but
  vnt has no decompiler.

## How the game loads patches

- **`system/Initialize.tjs` is compiled,** so `vnt inspect` says it couldn't read it.
- **Its constants** hold `useArchiveIfExists`, `patch.xp3`, `patch` and `.xp3>`, the strings of the KAGEX loader the
  other games use (`patch.xp3`, then `patch2.xp3`, …). Another copy of the game on the PC carries fan patches named
  `patch2.xp3` and `patch3.xp3`. **The game loads our `patch.xp3`** ([In-game tests](#in-game-tests)).

## Message font and word wrap

- **`main/Config.tjs`:** `MessageDefaultFontFace = "源ノ角ゴシックB"`, `mw = 800-32`, 8 px margins, `marginRCh = 2`,
  `defaultFontSize = 26`: the same template as Nikuniku.
- **What vnt suggests:** 700 px with `SourceHanSansJP-Bold.otf` at 26 px, up to 4 lines, long lines drawn down to 80%.
- **Not checked in the game.**

## Run with the debug vnt.exe (2026-11-26)

| Step | Result |
|---|---|
| `vnt init` | Word wrap detected: 700 px, `SourceHanSansJP-Bold.otf`, 26 px, 4 lines, down to 80% |
| `vnt inspect` | KiriKiri Z (`tuki2.exe`), not encrypted, 87 `.scn`, 31 `.ks`, 221 `.tjs` (13 of 40 sampled unreadable: compiled), our patch `patch.xp3` |
| `vnt unpack` | 461 files from 5 archives, **13,954 lines in 94 scripts**, 122 interface images |
| `vnt export` | 94 translation files, 21 speaker names |
| 3 dialogue lines, 1 interface line, 1 choice, 1 name and 1 picture translated; `import`, `validate`, `repack` | 0 errors. 87 scripts patched (the name is in all of them), 1 picture added, `build/patch.xp3` of 2.4 MB |

## In-game tests

### Test patch (2026-11-27)

`vnt repack --test` with the built-in cases, in `scn/00_01.txt.scn`, checked by the user after a new game:

- **The game loads `patch.xp3`:** the ruler and T1 to T5 showed in place of the opening lines.
- **T6 stopped the game:** a fatal error box, "Syntax error" at `start.ks` line 20, the `[sceneplay]` that plays the
  scenarios. T6 is `T6: Symbols: "quotes", it's 1,234.5; 50% & more! Really? (yes/no) a-b: end.`
- **The game's log says why:** `savedata/krkr.console.log` (in the game folder) has "Un-terminated string/regexp/octet
  literal" with the trace `applyInlineStringVariableExtract` (`Utils.tjs`) ← `getSpeechText` ← `checkLineVoice`
  (`MainWindow.tjs`). Before it plays a line without voice, KAGEX reads the line's speech copy (index 7 of a text), or
  its text when it has none, as a TJS string `@'…'`. `&…;` there becomes `${…}`, an expression, so a plain `&` with no
  `;` after it leaves the string unterminated. Nikuniku's readable `MainWindow.tjs` and `Utils.tjs` have the same code.
- **First fix, needed but not enough:** messages are drawn by KAGEX's text renderer (`main/custom.tjs` loads
  `rendermsgwin.tjs`), which reads `%` (font), `$` (a value), `&` (a picture), `#` (a colour), `\` (an escape) and `[`
  (ruby) as codes. KAGEX's own `TagTextConverter.tjs` writes these with a `\` before them, so `.scn` messages now do
  too (`ScnText.FromTranslation`). The game still stopped at T6, since T6's speech copy had the plain `&`.
- **Second fix:** speech copies hold `&` and `$` as `＆` and `＄` (`ScnText.ToSpeechText`), and a text without copies
  gets them when its English has one of these characters, so the game never evaluates the text itself. The search copy
  keeps the plain text. Choices and titles stay as written, since a game may draw them without the renderer. No
  scenario of Tsukikage, Nikuniku or Beyond Clouds has one of these characters outside a code, so untouched lines still
  give the original files.
- **After the second fix:** the user ran the test patch again and reported that it went fine, T6 included.

## Round-trip targets

- **PSB round trip:** all 87 `.scn` files read, write and read back to the same value tree. **Passing.**
- **Extraction:** 13,780 dialogue lines and 26 choices with unique IDs, 4,908 line breaks, no code outside a
  placeholder. **Passing.**
- **Untouched lines:** putting every line's Japanese back changes no scenario. **Passing.**
- **Whole pipeline:** a dialogue line and its speaker, an interface line, a choice and a picture end up in
  `patch.xp3`. **Passing.**

## How tests use it

Tests read its folder from the game map ([GAMES.md](../GAMES.md), `tests/games.json`) and are skipped when it isn't on
the PC: `TsukikageTests` (inspect, scenarios, compiled scripts, word wrap), and the whole pipeline in
`KiriKiriGameTests`, as for every KiriKiri game.

## Not checked yet

- In the game: the wrap width and the number of rows.
- Whether the fan patch's `tukiPatch.dll` changes which archives `tuki2_EN.exe` loads.
- Interface text in the compiled `.tjs` scripts.

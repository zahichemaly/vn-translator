# Beyond Clouds

The game used to develop and test `vnt`. Findings come from a read-only inspection of the game files
on 2026-11-22; nothing in the game folder was modified.

| | |
|---|---|
| Title | ひこうき雲の向こう側 (FLAT, 2012) |
| Location | The `path` of `beyond-clouds` in `tests/games.json`, in the repo's `games/` folder (git ignores it; game files are never committed) |
| Engine | KiriKiri 2 (`TVP(KIRIKIRI) 2 core / Scripting Platform for Win32`, © 1997–2008) |
| Script system | KAGEX-style: compiled `.ks.scn` scenarios (PSB) for the story, `.ks` / `.tjs` for the system and UI |
| Rating | Adult title (the readme says it isn't for players under 18) |

## Files in the game folder

| File | Size | Notes |
|---|---|---|
| `ひこうき雲の向こう側.exe` | 3.5 MB | Game executable, plus `.exe.emb` |
| `data.xp3` | 786 MB | Main archive: 2,871 entries (scripts, images, fonts, sounds) |
| `patch.xp3` | 120 MB | Official patch: 257 entries, including 103 updated scenario files. `patch.txt` lists its fixes, including text fixes. |
| `evimage.xp3` | 892 MB | Event CGs (not inspected; no text expected) |
| `video.xp3` | 835 MB | Movies (not inspected) |
| `voice.xp3` | 1.3 GB | Voices (not inspected) |
| `*.sig` | 212 B each | Signatures next to every archive, DLL and the exe. The bundled file-corruption check tool verifies them (its `.ini` holds the public key). |
| `plugin/` | | `KAGParserEx.dll`, `kagexopt.dll`, `psbfile.dll`, `motionplayer.dll` (E-mote), `extNagano.dll`, `PackinOne.dll` and others, plus `ひこうき雲の向こう側.tpm` (2 KB, a game-specific plugin) |
| `savedata/` | | Existing save data |

## XP3 archive format (data.xp3, patch.xp3)

- Newer header (version 2, with the extra header at offset `0x17`) and a zlib-compressed index.
- Each file entry has `info`, `segm` and `adlr` chunks, **plus a `time` chunk** (a timestamp). The reader
  must skip unknown chunks.
- Every real file has `info` flag `0x80000000`. This is KiriKiri's "protected" marker, not encryption.
- The first entry is a decoy text file named `$$$ This is a protected archive. $$$ …` (157 bytes) whose
  checksum deliberately doesn't match. The reader should warn about it, not fail.
- Mixed segments: 2,405 stored and 466 zlib-compressed in `data.xp3`.
- File names are proper UTF-16, including Japanese and full-width characters (for example under
  `bgimage/` and `fgimage/`). Extracted paths must handle Unicode.
- **Not encrypted.** Every sampled file has a valid header and a matching Adler-32: `.ks`, `.tjs`, `.csv`,
  `.func`, `.txt`, `.scn` (PSB), `.png`, `.tlg` (TLG5.0), `.jpg`, `.ogg`, `.ttf`. Our own XP3 reader can
  extract everything; GARbro or a runtime dump isn't needed.

## Scripts

| Kind | Where | Count | Format |
|---|---|---|---|
| Story scenarios | `data.xp3` → `scn/*.ks.scn` | 111 | PSB version 2, flags 0 (unencrypted), not MDF-compressed |
| Story scenarios (newer) | `patch.xp3` → `*.ks.scn` (archive root) | 103 | Same format; these replace the `data.xp3` copies |
| System / UI scripts | `data.xp3` | 76 `.ks`, 233 `.tjs` | Mostly UTF-16 with BOM (37 of 40 sampled `.ks`, 38 of 40 `.tjs`), the rest Shift-JIS; none scrambled |
| UI data | `data.xp3` | 30 `.csv`, 21 `.func`, 74 `.txt` | Shift-JIS (e.g. `main/cglist.csv`) |
| Fonts | `data.xp3` → `sysscn/` | 2 | `MTLc3m.ttf`, `MTLmr3m.ttf` |

- Example: `1_01.ks.scn` is about 1.1 MB with 1,631 strings, 1,090 of them containing Japanese
  (dialogue, plus things like BGM titles).

### Scenario text (found in phase 5)

- **108 scenarios** (`*.ks.scn`) hold **50,286 dialogue lines and 87 choices**, about 878,000 Japanese
  characters. Scene titles are all empty.
- **The other 3 `.scn` files** (`charvoice.scn`, `classlist.scn`, `scenelist.scn`) are data tables without
  scenes, so they aren't translated.
- **Each text entry** is `[name, display_name, text, voice, number, state]` (scn-tool's v1 layout).
  `display_name` is set on 14 lines, for example `？？？` instead of the character's name.
- **Choices** are `scenes[].selects[].text`. Each select also keeps its original KAG line in `runLineStr`,
  which isn't shown.
- **Codes inside the text:** line breaks (`\n`), 12 ruby readings (`[恋]天`, `[ヴァルハラ,5]`) and 2 delay codes
  (`%D1149`).
- **The original tool deduplicated heavily:** identical list items share storage (4,122 shared lists in
  `1_01.ks.scn`), and every string is stored once. Rewritten files are valid but not byte-identical.
- **The first lines of a new game** are in `1_01.ks.scn`, from `1_01.ks.scn#s2.t0` on (scenes 0 and 1 have
  no text).

### In-game test (phase 5)

`vnt unpack → export →` (first four lines of `1_01.ks.scn` translated) `→ import → repack → install`, using
the published `vnt.exe`. Starting a new game showed the four lines in English, so the game accepts our
rewritten `.scn` files. `vnt uninstall` then removed the patch.

## How the game loads patches (found in phase 2)

From the game's own `system/Initialize.tjs` (in `data.xp3`):

- **It loads `patch.xp3`, then `patch2.xp3`, `patch3.xp3`, …** It stops at the first missing number, and later
  patches take priority (lines 191–202).
- **Patch archives are read flat.** The comment on line 190 says files inside a patch can't be in subfolders.
  So `vnt` stores every patched file under its file name alone.
- **`AppConfig.tjs` and `Config.tjs` are loaded after the patches are registered** (lines 263–273), so a patch
  can replace them. `System.title` comes from `ENV_GameName` in `AppConfig.tjs` (line 287).
- **`startup.tjs` mentions the cxdec encryption plugin** (`Plugins.cxdec.registerLicenseMagicNumber`). The archive
  contents are plain, so the `.tpm` evidently doesn't encrypt anything in this release.

### Patch-loading probes

Small `patch2.xp3` files built by our own writer and placed in the game folder. The probe must be removed after
testing (or before running `vnt unpack`), because `vnt` would otherwise read it as one of the game's own archives.

1. **`AppConfig.tjs` with " [vnt patch test]" added to the game name: the title did not change.**
   This file is one of only two at the root of `data.xp3` (with `startup.tjs`). KiriKiri appears to find
   root files directly, before searching patch archives, so a patch can't replace them. The official
   `patch.xp3` replaces only files in subfolders, which fits this explanation.
2. **`Utils.tjs` (normally `system/Utils.tjs`) with one line appended:**
   `System.title = System.title + " [vnt patch test]";`. It loads through the search path after the title is
   set (`Initialize.tjs` line 353), and the main window takes its caption from `System.title` when it is
   created (`MainWindow.tjs` line 1437, `Initialize.tjs` line 436). Stored at the patch root and written as
   UTF-16 with a BOM. **The title changed: the game loaded our patch.** (Removed from the game folder afterwards.)

**Conclusions:**
- The game loads an unencrypted `patch2.xp3` from our own writer without KirikiriTools' `version.dll`. The
  `.tpm` plugin and the `.sig` files don't get in the way.
- A `.tjs` script that was Shift-JIS in the game works when the patch holds it as UTF-16 with a BOM, which is
  the format `vnt` writes.
- Files at the root of `data.xp3` (`AppConfig.tjs`, `startup.tjs`) can't be replaced by a patch. `vnt` knows
  this: `unpack` keeps those files over same-named patch files, and `inspect` lists them. Neither file holds
  dialogue.

## What this means for the plan

1. **Story text is in `.scn` files,** so phase 5 (`.scn`) comes before phase 3 (`.ks`), as the plan's swap
   rule says. The `.ks` / `.tjs` / `.csv` work covers the system and UI text afterwards.
2. **Patch archives override `data.xp3` by file name** (confirmed by `system/Initialize.tjs`, see above). The
   official `patch.xp3` stores `1_01.ks.scn` at its root to replace `data.xp3`'s `scn/1_01.ks.scn`. `unpack`
   builds the effective file set: `data.xp3` first, then `patch.xp3`, `patch2.xp3`, … with later archives
   winning.
3. **Our patch will be `patch2.xp3`,** since `patch.xp3` is taken. The writer's "next unused number" rule
   covers this.
4. **`version.dll` isn't needed** (confirmed by the probes above): the game loads our unencrypted `patch2.xp3` as is.
5. **The XP3 reader must tolerate** `time` chunks, the decoy entry's bad checksum, the `0x80000000` flag
   and Unicode names.
6. **Word wrap:** see "Message font and word wrap" below. The `.ttf` files in `sysscn/` turned out not
   to be the message font.
7. **AI translation (phase 7):** this is an adult title, so expect refusals on some lines.

## Message font and word wrap (found in phase 6)

- **`main/Config.tjs`** suggests the message layer's size: an 828 px wide window (`mw = 860-32`), 8 px
  margins, 2 characters kept free at the right (`marginRCh`), font size 24, letter spacing −2, line
  spacing 10, height for 3 rows. That gives 764 px, but the game lays out its real window elsewhere.
- **`main/custom.tjs`** sets the message face to `アニト` and registers eight pre-rendered fonts
  (`main/font1_22.tft` … `font8_24.tft`, sizes 22 and 24). Players can switch between them in CONFIG.
  - **Default:** `アニト` is `font8`, so messages use `font8_24.tft`.
  - **Names** use `namefont_20.tft`.
  - **The `.ttf` files in `sysscn/`** (`MTLc3m`, `MTLmr3m`) are monospaced and aren't used for messages.
- **`.tft` layout:** a 22-byte signature, version 1, 2-byte characters, the glyph count (2,777), the offset
  of the sorted character list, the offset of 20-byte glyph records (advance at byte 12).
  - **`font8_24`:** '0' advances 19 px, 'i' 6, 'W' 24, a space 11, 'あ' 24.
- **Wrap test in the game** (two screenshots):
  - **Rows:** 36 ruler digits per row, and 3 rows per page.
  - **English row:** "This line shows how vnt wraps English text with the" fits on a row, but one more space doesn't.
  - **Fit:** only `font8_24.tft` with the −2 letter spacing fits both observations, so the text area is
    615–623 px wide.
  - **Width set:** 36 × 17 px = **612 px** (`vnt config wrap-width 612`).
- **Result:** a sample wrapped at 612 px showed in the game row for row as vnt laid it out (rows of
  569–603 px), with no words split.

## Interface text and pictures (found 2026-11-24)

From a read-only survey of `data.xp3` and `patch.xp3`, and `vnt unpack` with the `.tjs` format
([UI-TEXT-AND-IMAGES.md](../UI-TEXT-AND-IMAGES.md)):

- **Most of the interface is pictures.** `uipsd/` holds 232 PNG layers cut from Photoshop files and placed by
  `uipsd/*.csv` (`type,name,kind,x,y,w,h`): the title buttons (`title@全ボタン%cref;normal.png`, all seven in one
  667×91 strip), every yes/no question (`dialog@終了しますか%layer.png` and eight more), settings captions, the save
  screen. The quick menu (`quickmenu@*.png`) is already in English.
- **Other pictures:** `image/` (eye-catch pieces such as `ec_ひこうき雲の向こう側.png`, ending pictures `en_*.png`,
  the panic-mode picture), `main/` (title logo), `main/ui/`, `sysscn/`, `system/`.
- **Art:** `bgimage/` (JPEG), `fgimage/` (`.tlg` sprites), `evimage.xp3` (1,042 CGs at its root), `rule/`, `thum/`.
  `patch.xp3` stores 70 updated CGs at its root under the same names, so vnt judges a picture where the game first
  has it. Two pictures are new in `patch.xp3` (`eiri_sd01_3.png`, `ev_mina_23_e_1.png`) and have no folder to
  judge by, so they're offered too.
- **Text in `.tjs` scripts:** 407 lines in 47 scripts (346 in 44 before 2026-12-16, when vnt began offering KAGEX's
  settings menus and their options, the save errors and the yes/no buttons, as for SINCLIENT; `tjs_ui_probe.py`
  finds the 61, and a 62nd, the Troubleshooting menu's "オーバーレイ" option, which `Tool_function.tjs` compares, so
  unpack leaves it out with the 13 questions below, and with `sysscn/backlog.tjs`'s `_jumpMessage`, a question now
  offered through its variable that the yes/no map also has: 15 left out). Since 2026-12-18, 473 in 50: KAGEX's zoom,
  gamepad and font dialogs, the movie-quality menu, the About box's version line, the "already running" message, and
  boxes of its debug tools (66 lines on the 58 lines `tjs_ui_probe.py` finds).
  - **The window's menu bar** is built in `sysscn/Override.tjs` from dictionaries (`caption:"ファイル(&F)"`), which
    replace `system/Menus.tjs`'s `KAGMenuItem` captions.
  - **Message boxes and titles:** `askYesNo`, `System.inform`, file dialog titles, and the debug and staging tools
    (`sysscn/debugutil.tjs`, `main/my/GUI_*.tjs`, RAT), which players don't see.
  - **Yes/no questions are pictures.** `sysscn/MyYesNoDialog.tjs` maps each question's Japanese to a picture
    (`"終了しますか？" => "AskExit"`, partial matches in `yesnoMatch`), and `main/custom.tjs` and `sysscn/backlog.tjs`
    add to the map. vnt leaves these 13 lines out; the pictures are translated instead.
- **An independent regex probe** finds 320 of the 346 lines; the other 26 are calls split over several lines and
  `@"…"` strings it can't read. It also finds one ternary window title in a debug tool that vnt doesn't offer.
- **Patch built (debug build, 2026-11-24):** ten menu-bar captions in English (`&File`, `&Save`, …) and an English
  `dialog@終了しますか%layer.png`. Both are at the root of `patch2.xp3`, and `Override.tjs` differs from the original
  only in those captions. **Confirmed in the game:** installed with `vnt install`, the menu bar showed the English
  captions and quitting showed the English picture. A translated `.tjs` and an edited PNG at the patch root both
  replace the game's own.
- **Not offered yet:** music titles in `main/soundlist.csv` and scene titles in `main/scenelist.csv` (CSV), and the
  `.ks` help pages (`sysscn/brows_help.ks`), which are read as dialogue.

## Round-trip targets

- Read then write every `.scn` file the game uses (111) and get an identical value tree. **Passing since
  phase 5.** Byte-identical output turned out not to be practical (see "Scenario text").
- Extract every scenario line: 50,286 dialogue lines and 87 choices with unique IDs. **Passing since phase 5.**
- Parse all 76 `.ks` files; putting back untranslated text gives identical files.
- Extract all 2,871 + 257 entries from `data.xp3` and `patch.xp3` with checksums matching
  (except the decoy entry). **Passing since phase 2** (3,126 files checked).
- Decode every `.ks` and `.tjs` file. **Passing since phase 2.**
- Rebuild real `.scn` files into a new XP3 and read them back unchanged. **Passing since phase 2.**

## How tests use it

Tests read its folder from the game map ([GAMES.md](../GAMES.md), `tests/games.json`) and are skipped when it
isn't on the PC:
- **`BeyondCloudsTests`:** checksums, scripts, `.scn` round trips, inspect and word wrap, reading the archives
  directly.
- **`KiriKiriGameTests`:** the whole pipeline, as for every KiriKiri game, and the menu bar's caption and the
  "quit the game?" picture in the patch.

No game files are copied into the repo or into test fixtures.

## Not checked yet

- `evimage.xp3`, `video.xp3` and `voice.xp3` were only checked by `vnt inspect`'s samples (assets only; no text expected).
- What the fifth value of each text entry is (88, 72, …). It's left unchanged.
- Where the game sets its real message window size (the 615–623 px text area). It was measured instead.
- How the seven other selectable fonts wrap. Their widths differ from `font8_24.tft`.
- How the name box and choice buttons handle long English text.

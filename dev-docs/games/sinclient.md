# SINCLIENT

The fifth KiriKiri game, and the first whose archive encryption `vnt` decrypts itself. Findings come from the game's
files on 2026-11-27; the game folder wasn't modified.

| | |
|---|---|
| Title | SINCLIENT シンクライアント (Boost5, 2012) |
| Location | The `path` of `sinclient` in `tests/games.json`, an install under Program Files (writing there needs admin rights) |
| Engine | KiriKiri 2 (`SINCLIENT.exe`) with KAGEX (`KAGParserEx.dll`, `kagexopt.dll`) |
| Script system | `.ks` scenarios in KAGEX line mode for the story, `.tjs` for the system and UI |
| Rating | Adult title |
| Main difference from the earlier games | **cxdec archives whose keys vnt works out**, and **line-mode scripts** (name lines, one message per line) |

## Files in the game folder

| File | Size | Notes |
|---|---|---|
| `SINCLIENT.exe` | 3.5 MB | Game executable, plus `SINCLIENT.exe.emb` (signature) |
| `data.xp3` | 456 MB | Main archive: 2,437 entries (one is the decoy) |
| `evimage.xp3` | 689 MB | Event CGs: 1,545 entries |
| `video.xp3` | 832 MB | 5 entries: 4 movies and the decoy |
| `voice.xp3` | 588 MB | 11,824 entries |
| `*.sig` | 212 B each | Signatures next to the archives and the plugin DLLs |
| `plugin/` | | `SINCLIENT.tpm` (240 KB, the encryption plugin), `KAGParserEx.dll`, `kagexopt.dll`, `psbfile.dll`, `PackinOne.dll`, `extNagano.dll` and others |
| `SupportTools.exe`, `ファイル破損チェックツール.exe` | | Boost5's support tool and file checker (the checker verifies the `.sig` files with the public key in its `.ini`) |
| `SINCLIENT.cf` | 139 B | `datapath` is `$(personalpath)/Boost5/SINCLIENT`: saves go to Documents |

## XP3 archive format and encryption

- **Index:** header version 2, a zlib-compressed index, `time` chunks, the `$$$` decoy entry. File names are plain.
- **Contents:** cxdec, in `plugin/SINCLIENT.tpm` (the plugin calls itself `cxdec.tpm`). `vnt inspect` without keys:
  52 of 52 sampled files fail their checksums.
- **The scheme:** GARbro's CxEncryption, unchanged. The plugin also authenticates the executable, its DLLs and
  `startup.tjs` ("Authentication failed : …"), which doesn't concern a patch.
- **GARbro doesn't know the game:** neither the GARbro on this PC nor its newer database has a scheme for it, so GARbro
  extracts the files still encrypted.
- **Its settings, worked out from the game's own files:**

  | Setting | Value |
  |---|---|
  | Control block | at 0xE5A0 in `SINCLIENT.tpm` (the 4 KB starting with " Encryption control block") |
  | Mask, offset | 0x19F, 0x111: a file's second key starts at `(hash & 0x19F) + 0x111`, 273 to 688 bytes in |
  | PrologOrder | 2, 1, 0 |
  | OddBranchOrder | 1, 5, 0, 2, 4, 3 |
  | EvenBranchOrder | 0, 6, 3, 1, 5, 4, 7, 2 |

- **How they were found:** the index stores every file's Adler-32 of its decrypted contents, which judges any guess.
  - **Orders:** 23 files of 96 bytes or less lie wholly before the switch point, so one XOR byte turns each into
    its Adler-32: the low byte of its program's result. Searching the 3! × 6! × 8! orders, choosing each slot when a
    program first needs it, leaves one answer (21 million programs checked, 52 s on one core in the first probe).
  - **Mask and offset:** 718 medium files each have one switch point that gives their Adler-32; every one is
    `(hash & 0x19F) + 0x111`.
  - **Check:** all 15,807 files of the four archives decrypt to their checksums (2.6 GB, 22 s).
- **In vnt:** `CxdecKeySearch` does the same on the first `vnt unpack`, after asking (or with `--decrypt`), in 9 s on
  this PC's 28 cores, and checks the keys on 300 files. They're saved in the project's `keys/xp3-cxdec.key`. (Before
  the search, vnt tries the 63 hidden blocks it carries from GARbro's database, as for Nikuniku; none fits
  SINCLIENT.)
- **The patch:** encrypted with the same keys, each file with its own Adler-32 as the hash, so the game reads it like
  its own archives, and vnt's reader checks it like any archive.

## Scripts

| Kind | Where | Count | Format |
|---|---|---|---|
| Story scenarios | `data.xp3` → `scenario/<chapter>/*.ks` | 239 with text (263 `.ks` under `scenario/`) | Shift-JIS, KAGEX line mode |
| Help and settings pages of the in-game browser | `sysscn/brows_help.ks`, `brows_conf.ks` | 2 | Plain KAG, with the browser's own macros (`_text`, `_link`, …) |
| System / UI scripts | `data.xp3` | 133 `.tjs` | 332 interface lines in 29 of them (270 in 26 before the KAGEX rules of 2026-12-16, below) |
| Developer test scene | `scenario/test.ks` | 1 | Line mode plus engine tests; no script loads it |
| UI data | `data.xp3` | 22 `.csv`, 15 `.func`, 60 `.txt` | Not checked yet |
| Font | `data.xp3` | `font1_24.tft` | Pre-rendered font, 24 px |

### Scenario text: KAGEX line mode

From the game's own `system/MainWindow.tjs` (`setLineMode`, `parseCh`, `parseR`) and `scenario/macro.ks`:

- **Line mode:** `[linemode mode=free]` (window) and `mode=vn` (novel), set by `[initscene]` and the game's macros
  (`@メッセージ窓中央`, `@メッセージノベル中央`, …). In both, line ends do the work of click waits:
  - **Window mode:** each text line is a row; a blank line ends the page (`[p]`).
  - **Novel mode:** each text line ends with a click (`[l]`); a blank line ends the page.
  - **`[nor]`:** cancels the next line end, so the next line follows on a new row without a click.
- **Name lines:** `【name】` or `【name/shown name】` alone on a line names the speaker of the page, up to the next
  blank line. `name` picks the character and voice; the name box shows `shown name`, or `name` when there's none. A
  blank shown name (`【徹/ 】`, 56 lines) shows no name.
- **Ruby:** KAGEX writes the text inside the tag: `[瞠'みは]` (reading over the whole text) and `[字|よ,み]` (one per
  character; `RubySplitNormal` is set to `|`).
- **Line continuation:** a `\` at the end of a line joins the next one (only in `test.ks`).
- **Counts:** 16,966 name lines; 15,437 `【name】`, 1,473 with a shown name, 56 with a blank one. 659 lines are joined to
  the one before by `[nor]`.

How vnt reads it (`KagParser`, line mode):

- **When:** a script with a name line or a `[nor]` is read in line mode; all 239 story scripts have one, and no
  script of the other KiriKiri test games does.
- **Messages:** one per text line; a line ending in `[nor]` joins the next, as a line break; a spacer row (`　[nor]`
  alone) stays out of the messages.
- **Speakers:** from the name line, for every message of its page. The shown name if there is one, else the name; a
  blank shown name gives no speaker but a note ("spoken by 徹, whose name the game doesn't show").
- **Names in the patch:** the shown name is replaced (`【ミーナ/？】` → `【ミーナ/???】`), or added
  (`【徹】` → `【徹/Toru】`), so the character and voice lookups keep their Japanese names.
- **Ruby:** shown as `[よみ]字`, as for other KAG and `.scn` games.

## How the game loads patches

- **`system/Initialize.tjs`** (readable once decrypted): loads `patch.xp3` and numbered patches, so our
  `patch.xp3` loads.
- **Root files:** `AppConfig.tjs` and `startup.tjs` at the root of `data.xp3` can't be replaced by a patch.
- **Signatures:** the plugin checks the executable, its DLLs and the start-up script, not patch archives. Confirmed
  in the game: our unsigned `patch.xp3` loads (see "In-game test").

## Message font and word wrap

- **From `main/Config.tjs`:** an 828 px message layer (860 − 32) with 8 px margins and 3 characters kept free at
  the right, 24 px text: 740 px. 128 px high with 12 px line spacing: 3 rows.
- **Font:** the pre-rendered `font1_24.tft`, so lines aren't shrunk (`minScale` 100).
- **Detected:** at the first `vnt unpack`, once the keys are known (`init` can't read `Config.tjs` yet).
- **The real windows** (2026-12-15, from `uipsd/meswin_*.csv` and `uipsd/novel_*.csv`, which `main/*.func` turns into
  margins; `Config.tjs` is only the default before they load):

  | Window | Text box | Rows |
  |---|---|---|
  | Bottom and center (`meswin_bottom`, `meswin_center`) | 785 × 113 px | 3 |
  | Full screen (`novel_center`, `novel_left`, `novel_right`) | 785 × 653 px | 18 |

- **The right width is 720 px, not the detected 740:** `MessageLayer.tjs` (`processCh`) starts a new row when a letter
  would begin 713 px in or later (785 less `marginRCh` 3 × 24 px), so 60 letters of 12 px fit. At 740 vnt allows 61, and
  the game moved the last letter to a row of its own: 29 of 962 rows in the first translated scenes. Set it with
  `vnt config wrap-width 720`; vnt's detection reads only `Config.tjs` and isn't changed.
- **Pages too long aren't cut off:** the game waits for a click, clears the window and goes on (`showPageBreakAndClear`).
- **Rows on a page:** each text line starts a new row, except the first on its page and the one after a name line; the
  scripts add `　[nor][r]` before a name in the middle of a page to make up for that.
- **Check:** by these rules the Japanese script's fullest full-screen pages have exactly 18 rows.

## What vnt needed to change

1. **cxdec decryption** (`Xp3/Cxdec.cs`): ported from GARbro's `KiriKiriCx.cs` (MIT). `Xp3Reader` decrypts after
   decompression with the project's keys; `Xp3Writer` encrypts the patch with them.
2. **Working out the keys** (`Xp3/CxdecKeySearch.cs`): from the plugin and the archives' checksums, with no list of
   known games. `vnt unpack` asks first; `--decrypt` answers yes in advance.
3. **Line mode** in `KagParser` and `KsScriptFormat`, as above. Before it, vnt read 14,680 lines: name lines as
   text, a page's lines run together, and messages split at every ruby tag, losing its text.

## Run with the debug vnt.exe

| Step | Result |
|---|---|
| `vnt init` | Project created. Word wrap not detected (encrypted). |
| `vnt inspect` | `Encryption  cxdec in plugin\SINCLIENT.tpm`; 52 of 52 sampled files fail; 286 `.ks`, 133 `.tjs` |
| `vnt unpack` (no terminal) | Stops: "Run 'vnt unpack --decrypt' to work out the keys, …" |
| `vnt unpack --decrypt` | Keys found in 9 s, checked on 300 files. 825 files, **33,855 lines in 267 scripts** (33,917 in 270 since 2026-12-16), 406 interface images. Word wrap: 740 px with `font1_24.tft` at 24 px, 3 lines. |
| `vnt export` | 267 translation files, 120 speaker names |
| `import` → `validate` → `repack`, with 6 lines of `一章/01_02.ks` and 2 names translated | 0 errors. 175 scripts patched (徹's name line is in 175). `patch.xp3` encrypted with the game's keys. |
| The patched `01_02.ks`, decrypted with the project's keys | Passes its Adler-32. 590 lines as before. Only the translated lines changed (two wrapped with `[r]`), the ruby line became English, `【徹】` became `【徹/Toru】` and `【ミーナ/？】` became `【ミーナ/???】`; the hidden `【徹/ 】` stayed. |

## In-game test

The game folder is under Program Files, so `vnt install` and `vnt uninstall` need a PowerShell run as administrator.

**2026-11-27, the first three lines of a new game** (`01_02.ks`, where `00_00.ks` jumps to), built by the debug
build and encrypted with the keys vnt worked out:

- "Hah... hah... hahh..." (徹, whose name the game hides)
- "Gulping down air, I keep the muzzle trained with my right hand alone."
- "The hole of death trembles ever so slightly."

**Passed.** Installed through a UAC prompt. The game loads the encrypted `patch.xp3` without `version.dll`, and
without a `.sig` for it (the plugin's signature checks don't cover patches). The three lines show in English inside
the window, and the first still shows no name.

## Round-trip targets

- **Decryption:** every file of the four archives decrypts to its checksum.
- **Scripts:** putting every line's Japanese back changes no script, byte for byte.
- **Counts:** 33,453 messages in the 239 line-mode scripts; `ks_survey.py` counts 33,447, and the 6 more are in
  `test.ks`, whose line continuations and click tags at line starts the probe reads differently.

## Interface text (translated in chat, 2026-12-16)

What translating the interface showed, in the game's own scripts (the translation's record is in the project's
`chat-translation/reviews/interface.md`):

- **Menus.tjs is never shown:** `system/Initialize.tjs` loads `sysscn/Override.tjs` before creating the window, and
  its `KAGWindow_createMenus` replaces KAG's. `main/Config.tjs`'s `Menu_visible_config` hides Quick Save, Quick Load,
  Help > Index and the choice-jump items; `sysscn/AfterInit.tjs` hides the Debug menu in the release.
- **The help window can't be opened:** Help > Index is its only way in, and `Config.tjs` 494 hides it (`custom.tjs` 49
  also points it at `manual/index.html`, which isn't installed). Its pages (`sysscn/brows_help.ks`) keep their line
  breaks (`ignoreCR = false`), draw 12 px MS PGothic in a 620 × 440 window, and name two items this game's menu
  doesn't have, which show as ？？？.
- **Function keys in captions:** `updateMenuItemCaption` (`Override.tjs` 866) cuts a caption at its first `(` and adds
  the key, as in セーブ(F2); an English caption needs a trailing space to read "Save (F2)". The keys are F1-F12
  (`kagCustomizedKeys`, `Override.tjs` 1350).
- **What vnt didn't offer, and offers since 2026-12-16** (`TjsScriptFormat`, counted by `tjs_ui_probe.py`), 62 lines:
  - **Settings menus:** the captions of `getSysArgRadioMenu` and `getSysArgCheckMenuItem` and each `"value:caption"`
    option of the radio lists, 51 lines: the Screen and Troubleshooting menus, a few Debug items, and the menus of
    `sqscr.tjs`, `stayontop.tjs` and `stopdeactive.tjs`.
  - **The rewritten caption** of `Override.tjs` 784 (`@"${dw} x ${dh} で固定" + "(&F)"`), set at every resize.
  - **Messages:** the four save and system-data errors of `MainWindow.tjs`'s `_errorInformMessageMap`; those of
    `exmenuintf.tjs` 480, `Override.tjs` 592 and `debugutil.tjs` 1899, held in variables; and the caption of
    `debugutil.tjs`'s message box.
  - **Buttons:** はい and いいえ of `YesNoDialog.tjs`.
- **Offered since 2026-12-18** (`TjsScriptFormat`, 66 lines on the 58 lines `tjs_ui_probe.py` finds): the
  `changed:"…"` notice of `SystemArgumentInfo` (`Override.tjs` 508, after a change of Maximum Frame Rate; Nikuniku's,
  which starts with a key, stays out); the movie-quality menu of `sysscn/movieqsel.tjs` (loaded by `main/custom.tjs`
  61), whose `menu:` values become `"value:caption"` options and are moved into Troubleshooting at start-up as
  "[ムービー画質] …"; the dialogs of `exmenuintf.tjs`, the zoom value box and the font dialog's title and prompt; the
  About box's `versionstring`; the speed samples; and "…はすでに起動しています". Debug tools add some lines too, as
  `standview.tjs`'s boxes, which stay in Japanese.
- **The start-up failure of `startup.tjs` 15** can't be translated: the game reads `startup.tjs` before any patch, and
  `unpack` leaves it out.
- **Japanese that stays** (a sweep of every script outside `scenario/`, 2026-12-17): the yes/no questions are keys of
  `MyYesNoDialog`'s `yesnoMap`, which picks the caption picture (`main/dialog.func` has parts for five of them); the
  quick menu's `tipTexts` are inside `@if (0)`; the character viewer (`exchview`) has no button on the Extra screen;
  the backlog's "選択肢:" prefix needs choices, and the story has none; the skip overlay of `skipNoDisp` needs Skip to
  Next Choice, which is hidden; the font names シーダ and マルベリ are the faces the game saves. The rest are debug
  tools, developer errors and keys (layer names, `envinit.tjs`, `fgimage/*_info.txt`, file names).
- **Loaded by nothing:** `sysscn/sqscr.tjs`, `stayontop.tjs`, `stopdeactive.tjs` and `voiceboost.tjs`, so their menu
  items never show.

## How tests use it

- **`SinclientTests`:** the key search from scratch, every file's checksum, `inspect` with and without keys, the
  line counts and speakers, the byte-for-byte round trip, and word wrap.
- **`KiriKiriGameTests`:** the whole pipeline with `--decrypt`, and the patch read back with the project's keys.
- **`CxdecTests`:** cxdec and the search on made-up games, with known answers from the first probe.

## Not checked yet

- **In the game:** line-mode pages of several English rows and novel mode (their sizes are known from the files, above), and translated names in the name box. The encrypted patch and the opening lines are checked.
- **Window mode pages:** each row is translated on its own; a page whose English rows wrap may need more rows than
  the window has, and `validate` checks rows per line, not per page.
- **The `.csv`, `.func` and `.txt` files** in `data.xp3`.

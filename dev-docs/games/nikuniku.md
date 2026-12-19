# Nikuniku

A second KiriKiri game, used to check that `vnt` works beyond the first test game ([beyond-clouds.md](beyond-clouds.md)).
Findings come from an inspection of the game files on 2026-11-23; the game's own files weren't modified. The
in-game test patch described below is installed by `vnt install` and removed by `vnt uninstall`.

| | |
|---|---|
| Title | 死に逝く君、館に芽吹く憎悪 (Bug System, 2016) |
| Location | The `path` of `nikuniku` in `tests/games.json`, in the repo's `games/` folder (git ignores it; game files are never committed) |
| Engine | KiriKiri 2 (`bug02_yakata.exe`) with KAGEX |
| Script system | Compiled `.txt.scn` scenarios (PSB) for the story, `.ks` / `.tjs` for the system and UI |
| Rating | Adult title |
| Main difference from the first game | **The archives are encrypted**, so vnt encrypts its patch to match |

## Files in the game folder

| File | Size | Notes |
|---|---|---|
| `bug02_yakata.exe` | 3.7 MB | Game executable, plus `.exe.emb`. The other executables weren't inspected. |
| `data.xp3` | 781 MB | Main archive: 1,696 entries |
| `evimage.xp3` | 1.6 GB | Event CGs: 613 entries |
| `fgimage.xp3` | 723 MB | Character sprites: 1,813 entries |
| `video.xp3` | 118 MB | 2 movies |
| `voice.xp3` | 576 MB | 6,333 voice files |
| `*.sig` | 212 B each | Signatures next to the archives, DLLs and executables, as in the first game |
| `plugin/` | | `bug02_yakata.tpm` (298.5 KB, the encryption plugin), `KAGParserEx.dll`, `kagexopt.dll`, `psbfile.dll`, `textrender.dll`, `PackinOne.dll` and others |
| `savedata/` | | Existing save data |

### Files left by an earlier English patch project

The folder held another project's working files, which aren't part of the game. On 2026-11-27, once vnt could
decrypt the archives itself, the four folders below were moved to the Recycle Bin; the readme and the image stay.
What they were:

- **`data/`:**
  - **Originals:** 433 files extracted from `data.xp3`. All of them match the archive index exactly (path, size
    and Adler-32), so they're untouched originals.
  - **`scn_tmp/` and `translation/`:** copies of the scenarios under the same file names, some of them
    translated.
  - **`scn_translated/`:** empty.
- **`scn_temp/`:** modified system scripts.
- **`temp/`:** that project's English `patch.xp3` and `patch2.xp3`. Their files are encrypted with the game's
  scheme (no checksum matches the plain data).
- **Other:** a readme for that patch, an image and a `fgimage/` folder.

The readme gives that patch's line counts (17,394 lines, 23 choices), which match what `vnt` finds.

## XP3 archive format and encryption

- **Index:** the same layout as the first game: header version 2, a zlib-compressed index, `time` chunks,
  the `0x80000000` "protected" flag and the `$$$` decoy entry. File names are plain.
- **Contents are encrypted.** `vnt inspect` reports that all 73 sampled files failed their checksums.
- **How the encryption works:**
  - **Order:** zlib decompression works, so the encryption is applied to the decompressed data. This is
    KiriKiri's extraction-filter hook.
  - **Checksums:** the index's Adler-32 values are those of the decrypted files. That's how the extracted
    files above could be verified.
  - **Key:** comparing encrypted and plain bytes shows a XOR whose key bytes depend on each file's checksum,
    with two regions per file using different key bytes. That's the pattern of KiriKiri's per-game "cxdec"
    encryption, whose key tables live in the game's `.tpm` plugin.
- **What this meant for `vnt` at first** (2026-11-23):
  - **Getting the files:** from another tool through `vnt unpack --from-folder`.
  - **Loading our patch:** the game also decrypts our patch, so an unencrypted one crashes it. `unpack
    --from-folder` learns the game's key stream from one extracted original, and `repack` encrypts the patch
    with it (see "In-game test").

### vnt decrypts it (2026-11-27)

- **The scheme:** GARbro's CxEncryption, unchanged, with mask 0x17B, offset 0x35A, PrologOrder 2, 1, 0,
  OddBranchOrder 1, 2, 4, 5, 3, 0 and EvenBranchOrder 0, 7, 5, 2, 1, 6, 3, 4 (GARbro's database, "Shiniyuku Kimi,
  Yakata ni Mebuku Zouo").
- **The control block is hidden:** the plugin has the " Encryption control block" warning, but the 4 KB after it is
  1,581 bytes of English and Shift-JIS text (a copyright notice and prose) and then data, not the block the game
  uses. GARbro's database stores the real one, which starts with 312 zero bytes and is nowhere in the plugin file:
  not as stored, inverted, in 16-byte pieces, or XORed with a repeating key. The plugin's `.decc` section is
  encrypted (entropy 7.13, against 5.88 in SINCLIENT's), so the plugin decrypts part of itself and builds the block
  while the game runs.
- **The key search with the plugin's block** finds no order (14 small files to learn from), and gives up in 3 s
  rather than return wrong keys. **With GARbro's block** it finds GARbro's settings exactly, in 7 s: a check of the
  search that doesn't come from vnt.
- **So vnt takes the keys from GARbro's database** (`Xp3/KnownCxdecBlocks.json`, the 63 games GARbro stores a block
  for): `vnt unpack` finds them in 0.6 s, checks them on 291 files, and all 10,452 files of the five archives decrypt
  to their checksums. The plugin's own block is kept with the keys, to tie them to the game.
- **Unpacking from the archives:** 17,874 lines in 110 scripts, one fewer than from the extracted folder: the line
  in `startup.tjs` ("起動に失敗しました: {$e.message}"), which the game reads before any patch, so a translation
  could never be seen. Since 2026-12-04, when vnt began offering more interface text (dialog messages), it's 17,891
  lines in 112 scripts, and since 2026-12-16 (KAGEX settings menus and their options, save errors, the yes/no
  buttons; `tjs_ui_probe.py` counts the 62 new lines) 17,953 in 116, and since 2026-12-18 (KAGEX's zoom, gamepad and
  font dialogs, the movie-quality menu, the About box's version line, the four speed samples of `main/default.tjs`; 61
  lines on the 53 lines `tjs_ui_probe.py` finds) 18,014 in 119. The `"InfoApplyOnRestart:…"` notice of
  `sysscn/Override.tjs` is left out: the game splits off its key and looks it up, and so is its
  `changed:"InfoApplyOnAfter:…"` notice. 366 interface images (292 in `uipsd/`, 47 in `image/`, 12 in `sysscn/`, 7 in `main/`, 5 in
  `system/`, 3 in `scenario/`); the extracted folder had none in an editable format. Word wrap is detected the same:
  700 px, `SourceHanSansJP-Bold.otf` at 26 px, 4 lines.
- **The patch** is encrypted with the same keys, each file with its own Adler-32, like SINCLIENT's. Checked in the
  game (see "In-game test", test 4).

### The earlier English patch's v1.0 and the plugin's decoy block (2026-12-08)

That project's released `patch2.xp3` (v1.0, dated 2026-10-28, 185 files: 69 scenarios, 99 pictures and the interface
scripts) stops the game at start-up with "ANSI 文字列を UNICODE 文字列に変換できません…". The console log puts it at
`Initialize.tjs` line 263, loading `Config.tjs`, the first patched file the game reads.

- **Why:** its files are encrypted with the game's scheme (mask 0x17B, offset 0x35A, the same orders) but with the
  plugin's visible control block, the decoy described above. All 185 decrypt to their Adler-32 with it; with the block
  the game uses, only 7 do. The game turns `Config.tjs` into bytes that aren't Shift-JIS, and KiriKiri reads a script
  without a BOM as Shift-JIS, so it stops on the conversion.
- **Its earlier `patch.xp3`** (69 scenarios) used the right block: all 69 files pass.
- **The fix:** decrypt each file with the decoy block (nothing is lost: every checksum passes) and encrypt it again
  with GARbro's block. Rebuilt that way with `Xp3Writer`, all 185 files read back with the game's keys, identical.
- **The second problem, once the game could read it:** "ストレージ pkeycheck.tjs が見つかりません", then the game exits.
  The patch's `Config.tjs` turns on the product-key check (`@set (CHECK_PRODUCTKEY=1)`, commented out in the
  original), so `main/default.tjs` runs `pkeycheck.tjs`, which isn't in any of the game's archives. A second instance
  started while that box is open only says the game is already running.
- **Its other script changes are deliberate:** interface layer sizes in the `uipsd/*.csv` files, for the English
  pictures; the romaji window title in `custom.tjs`; one track title without commas in `soundlist.csv`.
- **Rebuilt with the check commented out again,** the patch's `Config.tjs` differs from the original in one
  translated line. Not yet checked in the game.
- **For vnt:** a block found in the plugin can be a decoy, so keys must pass the archives' checksums before a patch is
  encrypted with them, as `CxdecKeySearch` and `CxdecKnownBlocks` already require.

## Scripts

| Kind | Where | Count | Format |
|---|---|---|---|
| Story scenarios | `data.xp3` → `scn/*.txt.scn` | 69 | PSB version 2, not encrypted inside, not MDF-compressed |
| Data tables | `scn/charvoice.scn`, `classlist.scn`, `scenelist.scn` | 3 | PSB without scenes, so no text |
| System / UI scripts | `data.xp3` | 31 `.ks`, 183 `.tjs` | 369 interface lines in 41 `.tjs` scripts (2026-12-16; 307 in 37 on 2026-12-04; 291 in 36 on 2026-11-24, [UI-TEXT-AND-IMAGES.md](../UI-TEXT-AND-IMAGES.md)), 11 more left out as lookup keys |
| UI data | `data.xp3` | 26 `.csv`, 35 `.func`, 114 `.txt` | Not checked yet |
| Fonts | `data.xp3` → `sysscn/` | 8 | Six Source Han Sans JP weights (`.otf`), plus `MTLc3m.ttf` and `MTLmr3m.ttf` |

- **Naming:** the scenarios are named after `.txt` sources (`s101.txt.scn`), not `.ks` ones as in the first
  game (`1_01.ks.scn`).
- **Interface text** (2026-11-24): the same KAGEX system scripts as the first game. It taught one rule:
  `sysscn/embfontloader.tjs` has `caption = "「${name}」のライセンス"` in a plain string, a template the game fills in
  later, so `${…}` is a placeholder in every string, not only in `@"…"` ones. The extracted `data` folder has no
  interface pictures in an editable format, so none are offered.
- **`startup.tjs`** shows a message box when starting fails. From a folder vnt can't tell it sits at the root of
  `data.xp3`, which a patch can't replace, so that one line is offered anyway.
- **Patches:** there's no official `patch.xp3`.

### Scenario text

- **Totals:** 69 scenarios hold **17,394 dialogue lines and 23 choices**, about 460,000 characters. Scene
  titles are all empty.
- **Speakers:** 24, led by 美亜 (3,515 lines) and 上位種族の男 (1,636). `display_name` is set on 58 lines.
- **Text entries:** the v1 layout. 6,502 of them have three more values:
  `[name, display_name, text, voice, flag, state, nowait, speech_text, search_text]`.
  - **What they are:** the game's `system/StorageData.tjs` reads them as the text-to-speech text and the scene-search text.
    When they're missing, it uses the message text instead.
  - **What they hold:** copies of the message without codes or line breaks. Where the message has a ruby
    reading, the speech copy uses the reading (`ふん`) and the search copy the base text (`糞`).
  - **Not used by the backlog:** the earlier English patch left them in Japanese, and its readme describes a
    working backlog.
- **Line breaks:** they're the escape `\n` (6,457 of them). In the first game they're newline characters. The
  game's message parser (`system/TextTagConverter.tjs`) accepts both.
- **Codes:**
  - **Dashes:** drawn in MS Gothic with tighter spacing:
    `――` becomes `%p-1;%fＭＳ ゴシック;――%p;%fuser;`. That's 472 `%p-1;` codes in 462 lines.
  - **Ruby:** one reading, `[ふん]糞`.
- **First lines of a new game:** `s101.txt.scn`, from `s101.txt.scn#s0.t0` on.

## How the game loads patches

From the game's own `system/Initialize.tjs` (read from the extracted copy):

- **Load order:** `patch.xp3`, then `patch2.xp3`, `patch3.xp3`, … until the first missing number
  (lines 227–238). `useArchiveIfExists("patch.xp3")` strips the extension and adds it back, so `patch.xp3`
  itself is loaded.
- **Flat patches:** patch archives are read flat (comment on line 226), as in the first game.
- **Late configuration:** `AppConfig.tjs` and `Config.tjs` are loaded after the patches are registered
  (lines 297–309).
- **Our patch name:** the game has no `patch.xp3`, so ours is `patch.xp3`.

## Message font and word wrap

- **Window settings (`main/Config.tjs`):**
  - a 768 px wide message layer (`mw = 800-32`), 168 px high
  - 8 px margins, 2 characters kept free at the right
  - font size 26, line spacing 12, no extra letter spacing
- **What vnt suggests:** 700 px and up to 4 lines. The game shows 3 rows (see "Word-wrap calibration"), so
  the real window is laid out elsewhere, as in the first game.
- **Message font:**
  - **Face:** `MessageDefaultFontFace = "源ノ角ゴシックB"` (line 60).
  - **File:** `sysscn/embfontlist.tjs` registers that face for `SourceHanSansJP-Bold.otf`, and
    `embFontLoader.tjs` loads it.
  - **Format:** an OpenType font with CFF outlines, which `vnt` reads for widths.
  - **No pre-rendered fonts:** the game has no `.tft` files.
- **Name plate:** 源ノ角ゴシックH (Heavy).

## What vnt needed to change

Found with this game and fixed. The first game's results are unchanged, and all its real-game tests still pass.

1. **Scenario naming:**
   - **Problem:** only `*.ks.scn` files were read, so `vnt unpack` found nothing.
   - **Fix:** every `.scn` file is read now. Data tables have no scenes, so they give no text and get no
     translation file.
2. **Line breaks:**
   - **Problem:** `\n` escapes became `{\n}` placeholders, and `import` would have refused every English line
     that drops them (6,457 breaks).
   - **Fix:** they're line breaks for translators now, as in the first game. `repack` writes breaks back in
     the form each file uses.
3. **Codes:**
   - **Problem:** `%p-1;` (negative letter spacing) wasn't recognized as a code.
   - **Fix:** the code list follows the game's own parser: `%p` takes a sign, the `;` after number codes is
     optional, and `%;`, `%a` and `%t` are added.
4. **Speech and search copies:**
   - **Problem:** they stayed Japanese.
   - **Fix:** they get the translation without codes or line breaks. Lines left untranslated keep theirs, so
     an untouched file still round-trips exactly.
5. **Word wrap inside placeholders (affects every game):**
   - **Problem:** the wrapper broke lines at spaces inside placeholders, splitting `{%fＭＳ ゴシック;}` and
     corrupting the font code.
   - **Fix:** it never breaks inside a placeholder.
6. **Repeated file names in `--from-folder`:**
   - **Problem:** the leftover copies (same file names in `scn/`, `scn_tmp/` and `translation/`) would have put
     several files with the same name into the flat patch.
   - **Fix:** one file per name is used (the first in sorted order), with one warning naming an example.
7. **Patch encryption:**
   - **Problem:** the game decrypts every archive, so our unencrypted patch crashed it.
   - **Fix:** `unpack --from-folder` learns the key stream of the largest extracted original and saves it in
     the project (`keys/xp3-patch.key`, 4.7 KB compressed). `repack` encrypts the patch with it.
8. **Wrap detection for encrypted games:**
   - **Problem:** the archives can't be read, so `init` finds no settings.
   - **Fix:** `unpack --from-folder` now runs detection on the extracted files when the project has no wrap
     settings yet.
   - **Font choice:** it takes the font file registered for the message face, not the first font file
     (`MTLc3m.ttf`).

## Run with the published vnt.exe

| Step | Result |
|---|---|
| `vnt init` | Project created. Word wrap not detected (encrypted). |
| `vnt inspect` | Encryption reported; 72 `.scn` files, 31 `.ks` and 183 `.tjs`; our patch will be `patch.xp3` |
| `vnt unpack --from-folder <game>\data` | 72 files, **17,417 lines in 69 scripts**. Warning: 141 files skipped because their names repeat (the leftover copies). Word wrap: 700 px with `SourceHanSansJP-Bold.otf` at 26 px, up to 4 lines. The patch will be encrypted with the key of `sysscn/SourceHanSansJP-Heavy.otf`. |
| `vnt export` | 69 translation files, 24 speaker names |
| `import` → `validate` → `repack`, with three lines and one name translated | 65 scripts patched (the name appears in 65). Compared with the original, the patched `s101.txt.scn` differs only in the translated text, its copies and the display names. The patch is encrypted to match the game. |

## In-game test

The word-wrap test patch replaces the first lines of `s101.txt.scn` with a ruler and an English sample.

### Test 1: our usual unencrypted patch

**The game stopped on a new game** with the error
"致命的なエラーが発生しました。ファイル : start.ks 行 : 21 … s101.txt.scn:invalid psb file."
(a fatal error while `start.ks` line 21 loads the first scenario).

- **The patch is loaded:** the game found `s101.txt.scn` in our `patch.xp3`.
- **But it's scrambled:** the game runs its decryption over every archive, ours included, so it read
  scrambled data.
- **Not our file:** the rewritten file is a valid PSB with the same structure as the original, and the first
  game accepts files from the same writer.
- **Matches the earlier patch:** the earlier English patch also stored its files encrypted.

### How the decryption works (found after test 1)

- **The cxdec pattern:** every one of the 432 files whose plain and encrypted forms are both known fits it
  exactly.
  - Each file is split at an offset into two parts.
  - Each part is XORed with one constant byte, plus at most two single bytes at offsets below 65,536.
  - All of it is chosen by the file's Adler-32 field, which KiriKiri hands to the decryption code as the
    file's "hash".
- **The split offset:** it isn't `(hash & mask) + offset` for any common mask, which doesn't matter for what
  follows.
- **What KiriKiri 2 gives the decryption code:** only that hash and the position in the file. So two files with
  the same hash get the same key stream.

**Encrypting our patch without the game's keys:**
1. **Pick a donor:** take one original file whose plain and encrypted forms are both known. Its encrypted bytes
   XOR its plain bytes give the game's exact key stream for its hash.
2. **Encrypt:** give every patched file that same hash and XOR it with that key stream.
3. **What the game does:** its decryption then turns them back into the plain files.

The largest extracted file, `sysscn/SourceHanSansJP-Heavy.otf` (4.8 MB, hash `0xe4774874`), covers any
scenario. This needs no `version.dll` and no reverse engineering. It works for any game whose decryption
depends only on the hash and the position, given one extracted original larger than the files being patched.

### Test 2: the patch encrypted with the donor's key stream

**The ruler showed: the game accepts the encrypted patch, without `version.dll`.**

- **How that patch was built:** a prototype script (outside vnt) re-encrypted the same test patch with the
  donor's key stream.
- **Built into vnt since:**
  - **Learning the key:** `unpack --from-folder` saves the key in the project.
  - **Encrypting:** `repack` uses it (the output says "encrypted to match the game's archives").
  - **Installed now:** the ruler patch vnt builds this way. Decrypting it the way the game does gives vnt's
    plain `s101.txt.scn`, the same file the prototype carried.

### Word-wrap calibration

- **Ruler:** 48 digits per row, then 48 again, then the last 4. The digit `0` advances 15.314 px in
  Source Han Sans Bold at 26 px.
  - **If the game uses fractional advances:** 48 digits fitting but not 49 means a text area of 735–750 px.
  - **If it rounds each advance to whole pixels,** as Windows GDI text measurement does: 15 px per digit,
    so 720–735 px.
  - **Either way:** the window is at least 720 px wide.
- **Width kept at 700 px:** the English sample, wrapped at 700 px, broke exactly where vnt broke it.
- **The problem it showed: the window holds 3 rows, and the game doesn't start a new page.**
  - **What happened:** the sample was 6 rows long. Its 4th row was drawn over the buttons below the window.
  - **Why:** the original scripts never put more than 3 rows in one message, so the game never needed to
    page.
  - **For translations:** every line must fit in 3 rows.

### Test 3: lines too long for the window, drawn smaller

**What vnt now does with such lines** (`minScale`):
- **Fitting:** vnt draws them smaller with the game's own size code. `%90;` draws the rest of the message at 90%,
  and `%;` goes back to the normal size.
- **Size:** the largest size from 95% down to 80% (in 5% steps) at which the line fits in 3 rows.
- **Too long even at 80%:** `vnt validate` reports the line, and it's left at full size.
- **Precedent:** the earlier English patch drew 39 lines smaller in the same way.

**Settings now:** 700 px, `maxLines` 3, `minScale` 80 (`vnt config wrap-min-scale 80`).

**The installed wrap-test patch:**
- **Line 2:** the sample, cut to 3 rows.
- **Line 3:** a line that needs 4 rows at full size, drawn at 90% (`%90;…%;`).

**Result: both lines stayed inside the window.** The shrunk line fit in 3 rows, so the game draws `%90;` text
smaller and `%;` restores the size. The test patch was then removed with `vnt uninstall`.

### Test 4: the patch encrypted with the cxdec keys (2026-11-27)

Unpacked from the archives with `--decrypt` (keys from GARbro's database, no extracted folder), the first three
lines of a new game (`scn/s101.txt.scn`) translated, and the patch built and installed by the debug build:

- "There was no explanation of any kind. It simply happened."
- "\"They\" appeared out of nowhere and began to trample the world underfoot."
- "Theft."

**Passed.** The game reads the patch, each file encrypted with the keys for its own Adler-32 (no donor), and shows
the three lines in English, inside the window and broken between words. `vnt uninstall` removed it afterwards.

## Round-trip targets

- **Extracted files are originals:** all 72 `.scn` files in `data.xp3` have a copy in `data/` matching the
  index. **Passing.**
- **PSB round trip:** read then write every `.scn` file and get an identical value tree. **Passing (72).**
- **Extraction:** 17,394 dialogue lines and 23 choices with unique IDs. No line break is a placeholder, and no
  code is left outside a placeholder. **Passing.**
- **Untouched lines:** putting every line's Japanese back into `s101.txt.scn` gives an identical value tree.
  **Passing.**
- **Wrap detection:** from the extracted files, it gives `SourceHanSansJP-Bold.otf`, 26 px and 700 px.
  **Passing.**
- **Whole pipeline:** `init` → `unpack --from-folder` → `export` → `import` → `repack` puts a wrapped English
  line into the patch. It keeps the file's `\n` escapes and updates the speech and search copies.
  - **Encryption:** the patch is encrypted with the donor's hash.
  - **What the game reads:** decrypting it with the game's key stream for that hash (taken straight from
    `data.xp3` and the extracted donor) gives the patched file.

  **Passing.**
- **Patch key:** learned from `sysscn/SourceHanSansJP-Heavy.otf` (hash `0xe4774874`). Past 64 KiB it's one
  constant byte, as cxdec predicts. **Passing.**

## How tests use it

Tests read its folder from the game map ([GAMES.md](../GAMES.md), `tests/games.json`) and are skipped when it
isn't on the PC:

- **`KiriKiriGameTests`:** the whole pipeline from the archives, with `--decrypt` and the keys from GARbro's
  database, as for every KiriKiri game; and `Nikuniku_FromExtractedFiles_PatchDecryptsTheWayTheGameDoes`, the
  `--from-folder` route with the donor's key.
- **`NikunikuTests`:** the keys from GARbro's database and every file's checksum, the search giving up with the
  plugin's block, and the scenarios read from `data.xp3` decrypted. The patch-key test (the `--from-folder` route)
  decrypts the files it needs into a temporary folder, as another tool would extract them; nothing in the game
  folder is needed besides the game's own files.

## Validation with the published vnt.exe (2026-11-27)

Without any extracted folder, with `artifacts/publish/Vnt.Cli/release_win-x64/vnt.exe` (Release, trimmed):

| Step | Result |
|---|---|
| `vnt init` | Project created. Word wrap not detected (encrypted). |
| `vnt inspect` | `Encryption  cxdec in plugin\bug02_yakata.tpm`; 73 of 73 sampled files fail their checksums |
| `vnt unpack` (no terminal) | Stops: "Run 'vnt unpack --decrypt' to work out the keys, …" |
| `vnt unpack --decrypt` | Keys from GARbro's database, checked on 291 files; 652 files, **17,874 lines in 110 scripts**, 366 interface images; word wrap 700 px, `SourceHanSansJP-Bold.otf` at 26 px, 4 lines, down to 80%. 3.2 s. |
| `vnt export` | 110 translation files, 24 speaker names |
| `import` → `validate` → `repack`, with a long line, a choice, an interface line (`main/Config.tjs`), a name (美亜) and an image | 0 errors. 66 scripts patched (the name is in 65 scenarios) and 1 image added; `patch.xp3` encrypted with the keys from GARbro's database. |
| The patch, read back decrypted with the project's keys | All 67 files pass their Adler-32. The long line wraps at a space, the choice and interface line are in, every 美亜 speaker is "Hero", and the image is the edited one byte for byte. |

## Not checked yet

- Whether the game rounds advances to whole pixels, which would pin the window between 720 and 735 px rather
  than 735 and 750 px. It doesn't matter at 700 px.
- How the name plate and choice buttons handle long English text.
- Where the text-to-speech and scene-search features appear in the game.
- UI text in `.ks` / `.tjs` / `.csv` files (phase 3).
- **How the plugin builds its control block,** which would let vnt do without GARbro's copy.

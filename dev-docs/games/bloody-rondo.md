# BLOODY RONDO

The first game on the Shiina Rio engine (椎名里緒), which vnt didn't support at first. Findings come from probes of
the game files on 2026-11-23; the game folder wasn't modified. They are the basis of the plan in
[PHASE-8-SHIINA-RIO.md](../PHASE-8-SHIINA-RIO.md).

| | |
|---|---|
| Title | BLOODY†RONDO (3rdEye, 2011), updated to 1.01b |
| Location | The `path` of `bloody-rondo` in `tests/games.json`: the install its registry key names. A copy in the repo's `games/` folder was used at first. |
| Engine | Shiina Rio v2.48 (`BR.EXE`; `RIO.INI` starts with `[椎名里緒 v2.48]`) |
| Archives | WARC 1.7 (`*.WAR`) |
| Script system | Shift-JIS text scripts (`.TXT`) for the story, compiled `.SCN` files for the system |
| Main difference from the KiriKiri games | Everything: archives, encryption, scripts and how the game finds its files |

## Files in the game folder

| File | Size | Contents (from the archive index) |
|---|---|---|
| `BR.EXE` | 0.7 MB | Game executable; its code and data are encrypted on disk (see [Encryption](#encryption)) |
| `RIO.INI` | | Engine settings: `Scn=start.scn`, `Arc=BR_S.WAR`, 800×600 window |
| `BR_S.WAR` | 0.1 MB | 6 compiled system scripts (`START.SCN`, `SRC_MAIN.SCN`, `TOPMENU.SCN`, …) |
| `BR_T.WAR` | 1.2 MB | **The story:** 88 `.TXT` scripts and 4 `.BIN` tables |
| `BR_D.WAR` | 34 MB | 75 rows: sounds and images |
| `BR_U1.WAR` | 43 MB | The 1.01 update: 120 rows of images and sounds |
| `BR_M.WAR`, `BR_G.WAR`, `BR_E1.WAR`, `BR_E2.WAR` | 0.3–0.9 GB | Music (`.ogv`) and images (`.s25`) |
| `BR_V1.WAR`, `BR_V2.WAR` | 0.7 GB each | Voices: 13,577 `.ogv` files |
| `BR_OP.mpg` | 149 MB | Opening movie |
| `BACKUP/` | | `BR.EXE.bak`, `BR.OLD` and an older `BR_T.WAR` (see [The folder's state](#the-folders-state)) |
| `BLOODY_RONDO_UPDATE_101*.exe`, NoDVD patch | | Official updaters and a NoDVD patch |
| `savedata/` | | Save files |

## WARC archives

- **Header:** `WARC 1.7`, then the index offset XOR `0xF182AD82`.
- **Index:** at the end of the file. It is encrypted only with the engine's built-in key string, which depends on
  the WARC version but not on the game, so **vnt can read every index without per-game keys.** Every archive of
  this game reads this way.
  - **Decrypting:** the key-string cipher over the first 1 KB (seeded by the engine's fixed index size,
    `0x38 × 16384` bytes here), then XOR with the index offset and with the inverted version byte.
  - **Contents:** 8 header bytes, then a zlib stream of rows: name (32 bytes, Shift-JIS), offset, stored size,
    unpacked size, file time, flags.
- **Leftover rows:** `BR_T.WAR` has 103 rows for 92 files. The other 11 rows repeat a file's name with its first
  byte changed (`ﾉRH001C.TXT`) and look like deleted entries. GARbro skips names that start with a byte of 0x80 or
  more, and repeated names.
- **Entries:** 8 bytes (compression tag XOR the unpacked size, then the unpacked size), then the data.
  - **Compression:** every compressed `.TXT` is YPK (zlib), with its data XORed with `KMKM` (byte 3 of the tag
    says so). `MOVTBL.BIN` is YH1 (Huffman). GARbro also knows YLZ (LZ), used by other games.
  - **Flags:** `0x80000000` means the contents are encrypted. The low bits are 3 on every YPK entry and 2 on raw
    and YH1 entries. `BR_T.WAR` has 92 rows `0x80000003`, 3 rows `0x80000002` and 8 rows `0x00000002`: **some
    entries are stored unencrypted**, so the engine reads unencrypted entries.
  - **Position-independent:** an entry's encryption depends on its bytes and length, not its offset, so entries
    can be copied byte for byte into a rebuilt archive.

## Encryption

- **Entry contents** use a per-game scheme. Decrypting needs:
  - **The engine's key string**, as for the index.
  - **An image the exe carries:** the engine's mascot picture, as a JPEG. One byte of it, chosen by the entry's
    length, seeds each entry's key.
  - **A 48×48 region of another image,** whose CRC goes into the key.
  - **Five helper numbers per game** for a SHA-1-like step over bytes 52–116 of each entry (scheme versions
    above 2.35). For this game, Niflheim's notes give three of them; the other two are 0.
- **Only the first 1 KB** of each entry's stored data is encrypted; the rest is compressed data XORed with `KMKM`.
- **The images can't be read from `BR.EXE` on disk:** its `.text` and `.data` sections have an entropy of 8.0
  bits per byte, and a small `.riox` section holds the loader that decrypts them at start.
- **GARbro** has a scheme for this game in its database (`Bloody Rondo`, version 2480), so it extracts every
  archive.
- **Checked with a probe:** a throwaway decryptor, written from GARbro's description and given the images from
  Niflheim's repository, extracts all 92 files of `BR_T.WAR` with the sizes the index gives. The probe and its
  inputs stay outside the repo.
- **Floating point matters:** the cipher draws its starting position with doubles and casts negative values to
  32-bit integers with wrap-around, as MSVC does. C# on .NET 9 and later saturates such casts instead.

## Scripts

### Story scripts (`.TXT` in `BR_T.WAR`)

- **Form:** Shift-JIS, CRLF, one statement per line. `SRC_MAIN.SCN` lists them as `p\op001.txt` and so on.
- **Counts** (from the original copy, `BACKUP/BR_T.WAR`):

  | Line kind | Count | Form |
  |---|---|---|
  | Message | 33,119 | Any other line; 12,426 narration lines, 20,431 starting with `「` |
  | Speaker | 20,682 | `【名前】`, on the line before the message; 5 have `,1` after the name |
  | Command | 57,554 | `$NAME,arg,…` (`$DRAW_EX`, `$VOICE`, `$L_MONT`, `$L_CHR`, `$MUSIC`, …) |
  | Comment | 7,306 | `;` or `;;` |
  | Blank | 55,320 | |

- **Messages:** the 33,119 message lines form 32,709 messages, since a run of lines is one message. 80 of the
  88 scripts have text, and 20,682 messages have a speaker, whose line always comes right before them.
- **Speakers:** 145 names. `【？？？】` is used 295 times.
- **Inline code:** only ruby, 462 times: `_t!250,2,2,りさ/里紗` draws `りさ` over `里紗`. 44 messages start
  with it.
  - **The two numbers** are the reading's and the base's lengths in characters.
  - **Four codes break the rule:** two state a reading one character short (`_t!250,5,4,クリーニング/…`,
    `_t!250,7,3,シルバーバレット/…`), and two have an empty reading (`_t!250,4,1,/ブレード刀`). vnt reads the
    reading up to the `/`.
  - **One ruby sits inside another's base:** `_t!250,2,2,モン/_t!250,5,2,デュナミス/異能`.
- **Extracted copies:** the research probe decrypted the 88 `.TXT` files from the original `BR_T.WAR` into a
  `data` folder of the repo's copy. Each file's zlib checksum confirms its contents, and its size matches the index, so GARbro
  gives the same bytes. The tests now keep only their digest (see "How tests use it").
- **Message length:** up to 89 characters, median 24.
- **Messages in a row:** 410 messages follow another message line directly; the rest are separated by blank lines
  or commands. Whether two such lines are one message or two is still to be checked in the game.
- **ASCII in messages:** rare (`『Like』`, `.700NE`).
- **No choices here:** there are no choice commands in the `.TXT` files, and only one `$LABEL`. The route files
  (`OP001A.TXT`, `OP001B.TXT`, …) are tiny; branching is driven by the `.SCN` system scripts.

### System scripts (`.SCN` in `BR_S.WAR`)

- **Compiled bytecode** with Shift-JIS strings.
- **`START.SCN` loads the archives** in this order: `br_d`, `br_t`, `br_u1`, `br_m`, `br_g`, `br_e1`, `br_e2`,
  `br_e3`, `br_v1`, `br_v2`. `br_e3.war` isn't in the folder, so the engine tolerates missing archives.
- **Choices are in `SRC_MAIN.SCN`:** about 30 short Shift-JIS strings such as `実は彼女なんだ` / `ただの従妹だ`.
  Translating them means changing strings inside compiled bytecode.
- **Font:** `ＭＳ ゴシック`, which is monospaced: half-width characters take one column and full-width ones two.
- **The engine wraps lines itself:** `START.SCN` holds the usual Japanese line-breaking lists (characters that
  can't start a line, such as `。」』`, and ones that can't end one, such as `「『（`). So it breaks lines by
  character, and English words will be split unless vnt prevents it.
- **Text codes** the engine knows (from strings): `_t!` and `_t/`, `_w0`. Only `_t!` appears in the story.
- **Menus and titles are images** (`.S25`): `TOPMENU.SCN` holds no Japanese text. vnt offers them as PNG (see
  "Interface text and pictures").
- **Disc check:** `START.SCN` asks for the game disc when it's missing; the folder also holds the official NoDVD patch.

### Standing pictures looked up by speaker name (`WINTBL.BIN`, 2026-11-27)

Found while checking NUKITASHI's face table (dev-docs/games/nukitashi.md); `rio_name_tables.py tables` in the bring-up
skill reads it.

- **What it is:** `WINTBL.BIN`, in `BR_T.WAR` with the story scripts, lists the speakers each of 44 standing pictures
  shows: `ru_01p.s25` to `ru_04p.s25` show `ルナ` and `少女`, `co_01.s25` shows `コーデリア`, `女`, `テレジア`, `女性`
  and `？？？`, and so on. 84 names, 19 different, each a speaker of the scripts. The scripts show these pictures with
  `$L_MONT,…,st\ri_03.s25,…`. `START.SCN` loads the table with `montbl.bin`, `movtbl.bin` and `voitbl.bin`.
- **Layout:** records of 404 bytes: the picture (36 bytes), 10 speaker names of 36 bytes (unused ones empty), then
  two 4-byte numbers, `348, 0` (`300, -80` for `sa_03` and `sa_04`). An empty record ends the table. 18,180 bytes.
- **What it's for:** not known. Something about the speaker's standing picture, maybe where its window or balloon
  goes (the numbers look like a position). It's keyed by the name in `【】`, so a translated name the table doesn't
  have would lose it, as NUKITASHI's faces would.
- **What vnt does:** `repack` writes translated names into the table too (every copy: `ルナ` is in 4 records), and the
  table goes into `BR_T.WAR`. A name takes at most 35 bytes there; the name plate's 18 is lower.
- **Not checked in the game:** the names checked in rounds 1 to 7 (`真紅郎`, `男１`, …) aren't in the table.

## The folder's state

- **The current `BR_T.WAR` isn't the original.** Dated 2025-03-08, it was rebuilt by another tool, and its
  `OP001.TXT` has an English test line in place of the 19th line. Decrypted, no other script differs from
  `BACKUP/BR_T.WAR` (one, `OP010B.TXT`, couldn't be read back from that copy), and `BACKUP/BR_T.WAR` is the copy
  surveyed above. That it's the untouched 1.01b file is likely but unconfirmed.
- **What it shows:** some tool rebuilt this archive with full entry encryption: flags kept, every small file
  recompressed (stored sizes grew past the unpacked ones), every entry re-encrypted. Whether the game showed the
  English line isn't recorded.
- **Restored** (2026-11-24): the user put the original back; the game folder's `BR_T.WAR` is now identical to
  `BACKUP/BR_T.WAR`.

## Where the game reads its files

- **The registry, not the exe's folder:** `RIO.INI`'s `Reg=software\3rdEye\BLOODY RONDO` names a key under
  `HKEY_CURRENT_USER` with `InstPath`, `DataPath` and `InstMode` (four zero bytes here), written by the installer.
- **Seen on 2026-11-24:**
  - **The setup:** `BR.EXE` was started from the repo's copy, but the key points at another install of the game,
    the registered install.
  - **Saves:** the game wrote its system save into the registered install's `savedata`, not the repo's.
  - **Archives:** it showed the original first line, not the check archive installed in the repo's copy, so it
    most likely read the registered install's `BR_T.WAR` too.
- **What it means for vnt:** a copied or moved game keeps reading the registered install. `init`, `inspect` and
  `install` have to read this key and use, or at least warn about, the folder it names.
- **Confirmed:** copied into the registered install, the same check archive showed. The game reads its archives from
  `InstPath`.

## Unencrypted entries work

- **What ran:** `OP001.TXT` stored raw and unencrypted (flags `0x00000002`, no compression tag) in an otherwise
  unchanged `BR_T.WAR`, with a new index encrypted by the built-in key.
- **Result** (2026-11-24): the game showed the changed script. Patches don't need the per-game keys.

## In-game checks, round 1 (2026-11-24)

From screenshots of the check messages (`rio_check_lines.py`). The game ran at 800×600, scaled up in the window.

- **Row width: 48 columns.** The engine breaks rows by itself after 48 half-width or 24 full-width characters,
  splitting words (`win` / `dow`). A full-width character is exactly twice as wide as a half-width one.
- **The last row isn't broken:** after two rows, the rest of a long message stays on the third row (52 and 59
  columns were seen), and the window shows no fourth row.
- **Layout:** each message is centered in the window, horizontally and vertically, as a block. Its rows start
  at the same x, and the widest row decides where.
- **Line breaks:**
  - **`_r` breaks the row.** It's the code vnt will use.
  - **Two message lines in a row** showed as two rows of one message, and the first (54 columns) wasn't broken
    at 48.
  - **`\n`** shows as `¥n`, since this font draws a backslash as a yen sign.
  - **`_n` disappears** without a break: `_` followed by a letter is read as a code.
- **Spaces:** kept inside a message, also at the start of a row the engine broke. Spaces at the very start of a
  message are dropped.
- **Punctuation:**
  - **Fine:** `, / ! : ? ' ( ) [ ] # % &`. The straight double quote `"` is drawn as `″`, which is this font's
    glyph for it.
  - **Full width:** `“ ” ‘ ’ …` and `―` are drawn full width, with wide gaps around them in English text.
  - **Unclear:** in the punctuation line, `{braces}` and `*` didn't show, and nothing after `star` did, although
    the row's width counted it. The screenshot may have been taken before the line finished appearing.
- **Speaker names:** `【Shinkuro】` showed in the name plate above the window. **The game crashed on a 34-byte
  name** (`【A Rather Long English Speaker Name】`). The game's own longest name is 18 bytes (`サラリーマン風の男`),
  so name plates likely have a length limit.
- **Not reached** because of the crash: the `,1` speaker line and the line-start checks.

## In-game checks, round 2 (2026-11-24)

The same `OP001.TXT` approach, stored with zlib and without encryption (flags `0x00000003`, no `KMKM` mask).

- **Compressed scripts work:** the first check message showed, so vnt may store scripts either way.
- **Rows broken by vnt with `_r` at 48 columns** show as written: no split words, every row starting at the
  same x.
- **A fourth row** is drawn, but the message stays vertically centered, so the first row is pushed above the
  window and cut off. **Three rows is the limit.**
- **The game crashed on R4:** two 60-column rows and a third row, joined with `_r`, 176 bytes in all.
  - **Lengths that worked:** English messages up to 148 bytes, rows up to 54 columns, and one 155-byte message
    (C7a) that was cut short, maybe by its symbols.
  - **The game's own lengths:** at most 156 bytes on one line, and 166 bytes in a message of two lines.
  - **Not yet known:** whether rows wider than about 54 columns or messages longer than the game's own crash it.
    Either way, rows of 48 columns and at most 3 rows (148 bytes) stay inside what the game itself uses.
- **Not reached** because of the crash: the symbols, the `,1` line, the names and the line-start checks.

## In-game checks, round 3 (2026-11-24)

- **S1–S6 (`* + = @ ~ -`)** didn't crash. Round 5 showed that `*`, `+`, `@` and `~` are silently dropped.
- **Braces crash the game:** S7 (`S7 braces: {x} end`) crashed it. This also explains round 1's punctuation line,
  where everything from `{braces}` on went wrong. Translations must never contain `{` or `}`.
- **Not reached:** the other symbols, the split line, the names and the line-start checks (round 4).

## In-game checks, round 4 (2026-11-24)

The game reached the last check without crashing.

- **Speaker names of 24 and 31 bytes didn't crash;** round 1's 34-byte name did. Whether they showed wasn't
  reported: round 7 found that the name plate shows at most 18 bytes.
- **A hard row limit of 57 columns:** a 60-column row that vnt broke with `_r` was still broken by the engine
  after 57 columns (`…1234567` / `890`).
  - **Round 2's crash, explained:** R4's two 60-column rows became five rows in all, and the game crashed.
    Four rows (R3) didn't crash.
  - **For vnt:** rows of 48 columns and 3 rows stay well inside both limits.
- **Symbols:**
  - **Fine:** `;` `^`, the backquote, `<` and `>`.
  - **Wrong:** `_` followed by a space (S8), `$` (S9) and `|` (S12) looked wrong.
- **`$` is a code anywhere:** E2, a line starting with a space and `$`, lost most of its text. Only `s` showed,
  and `ign` on a second row.
- **Not reported** (all answered in round 7):
  - **E1:** whether the line starting with a space and `;` showed.
  - **P1 and P2:** whether the split line came as two clicks with the name kept.
  - **The `,1` line:** whether it looked or sounded different.
  - **The 31-byte name:** whether it fit in the name plate.

## In-game checks, round 5 (2026-11-24)

S1–S6 again, each symbol alone and between two letters (`S1 asterisk: * and a*b end`).

- **Dropped:** `*`, `+`, `@` and `~` aren't drawn, and the rest of the line is fine (`S1 asterisk:  and ab end`).
  Round 3's "fine" for these was a misreading.
- **Fine:** `=` and `-`.
- **Round 6** tried ways to write the dropped four: doubled, tripled, after a backslash, full width, and after
  `_`. **None showed them properly,** so translations can't use `*`, `+`, `@` or `~`.

## Installing with `.BAK` (2026-11-24)

The install rule of the plan, tried in the registered install with `patch_install.py` and two one-line
patches.

- **First install:** `BR_T.WAR` was renamed to `BR_T.WAR.BAK` and the patch moved in. The game showed the
  patch's line: a `.BAK` file next to the archive doesn't disturb it.
- **Installing again:** with `BR_T.WAR.BAK` already there, it was kept unchanged (same contents and time) and
  only `BR_T.WAR` was replaced. The game showed the new patch's line.
- **Uninstall:** renaming `BR_T.WAR.BAK` back gave the original file, byte for byte, with no `.BAK` or temporary
  file left. The registered install is back to its original state.
- **An underscore hides a whole message:** the first try's test line named `BR_T.WAR.BAK`. The line showed only
  in the backlog, with an empty dialogue box; without the underscore it showed. `_T` is read as a code even in
  upper case.

## First patch built by vnt (2026-11-24)

The whole pipeline, with the published `vnt.exe`, on the registered install.
- **Steps:** `unpack --from-folder` (the probe's 88 extracted scripts), then 24 opening lines of `OP001.TXT`
  translated by hand, and 3 speaker names (`男１`, `男２`, `女１`). Then `config game` pointing at the registered install,
  `config wrap auto`, `import`, `validate`, `repack` and `install`.
- **What `vnt` reported:** 48-column fixed word wrap with 3 rows, no errors or warnings, one line split into two
  messages, 4 scripts patched (the names occur in 3 more), and `BR_T.WAR` renamed to `BR_T.WAR.BAK`.
- **In the game, all as intended:**
  - **Wrapping:** English shows wrapped between words.
  - **Names:** "Man 1", "Man 2" and "Woman 1" are in the name plates.
  - **The split:** the long narration line comes as three rows, then its last row after one more click.

## The keys inside BR.EXE (2026-11-24)

How the game's own executable gives everything the content cipher needs, so no reference files are needed.

- **Found in the running game first:** a probe read the running `BR.EXE`'s image (`ReadProcessMemory`), and the
  keys sat together in `.data`: the key string at `+0x16BA4`, then the mascot JPEG at `+0x16FFC` (33,438
  bytes). The region PNG (992 bytes, 48×48 RGBA) is at `+0x1F29C`, and the five helper numbers (`FBFBF8F6
  FBE6EDF0 00FBF0FA 0 0`) are 4 bytes after the PNG.
- **The loader's encryption is weak:**
  - **How:** `.text` and `.data` are XORed with a key that repeats every 256 bytes (`.data`'s is `.text`'s
    shifted by 16). `.rdata`, `.rsrc` and `.riox` aren't encrypted.
  - **Getting the key from the file:** `.data` is mostly zeros before encryption, so the most common encrypted
    byte at each of the 256 positions is the key. It matched all 256 bytes, for `.text` too.
  - **Decrypted with it,** `.data` equals the running game's, except for values the game changes as it runs.
- **Finding the keys in the decrypted `.data`:**
  - **Markers:** the key string marks the area, then the JPEG starts (`FF D8 FF`), then the PNG.
  - **The key string differs:** `BR.EXE`'s reads "Crypt Type Yoshikun - Copyright(C) 2000 Y.Yamada/STUDIO よしくん",
    while the index's key reads "Crypt Type 20011002 - …". vnt's first search for the full index string found
    nothing; it now looks for "Crypt Type " only.
  - **The JPEG's length:** its end marker comes 68 bytes before the end of the image the engine uses. Those 68
    bytes are Shift-JIS text: a notice forbidding use of the picture by anyone but its owners. A zero byte ends
    it, a second one pads to 4 bytes, and the PNG follows. So the image is the JPEG plus the notice, without
    its zero.
  - **The helper numbers:** where they start after the PNG isn't fixed either.
  - **Settled by decrypting:** each candidate (image length, helper position) is tried on the archive's
    encrypted entries. Exactly one decrypts all 71 YPK entries of `BR_T.WAR`: 33,438 bytes, and 4 bytes after
    the PNG.
  - **Weak per entry:** the image only picks the cipher's first key byte, through one image byte, so a wrong
    length still decrypts about one entry in ten, and a length one byte short about half. With twelve entries
    in a unit test, a shorter image passed them all. vnt now tries the notice's end first.
- **Result:** with keys taken only from `BR.EXE`, all 88 scripts decrypt identical to the extracted copies.
- **In vnt (8.6, 2026-11-24):**
  - **`vnt inspect`** shows `Keys  found in BR.EXE`.
  - **`vnt unpack`** without `--from-folder` gives the same 88 files in about a second.
  - **The search order:** the smallest executable first (the NoDVD patch, then `UNINST.EXE`, then `BR.EXE`), so
    the 47 MB update installers are never read.

## Choices (8.5, 2026-11-26)

- **Read with vnt's own keys:** all six `.SCN` files of `BR_S.WAR` decrypt (flags `0x80000003`). Only
  `SRC_MAIN.SCN` (36,629 bytes) has menus: 16 of 2 options.
- **Bytecode:** 2-byte opcodes, operands with a type byte (`04` and an int32, `12`/`92` and a zero-terminated
  name, `10` and a string, `84` and an absolute address in the file). `SRC_MAIN.SCN` holds 91 address operands.
  It ends with `6C 02`.
- **A menu is data the code jumps over:**

  ```
  58 02 84 4B 03 00 00           goto 0x34B
  02 実は彼女なんだ 00 ただの従妹だ 00   at 0x32E: the count, then the options
  CF 03 01 00 12 70 00           (declares p)
  8E 03 84 2E 03 00 00 92 70 00  p := 0x32E
  83 02 …                        the menu, which reads p
  ```

  Each menu's block has exactly one reference (the `84` operand putting it into `p`).
- **Translated menus are appended:** the new block goes after the last instruction and its reference is
  repointed; the old block stays as unused data. No other address moves.
- **In the game:**
  - **A trial** (built by a temporary test): the first menu in English, "She's actually my girlfriend" and "She's
    only my cousin, nothing more than that" (44 characters), with `OP001.TXT` cut to 8 messages so the menu came
    quickly. Both options showed, the long one nearly filling its bar (about 46 characters fit).
  - **A patch built by vnt** (`unpack`, `export`, `import`, `validate`, `repack`, `install`, with only
    `BR_S.WAR` patched): the same menu showed vnt's options, and the game carried on after the choice.
- **The opening:** `OP001.TXT` (1,326 message lines) ends right before this menu, with 真紅郎's 「え、ええと、コイツは……」.

## In-game checks, round 7 (2026-11-26)

The four checks rounds 4 to 6 left open. A temporary test built `BR_T.WAR` with `OP001.TXT` cut to its first
three and last messages and the checks in between; the last message got a translation vnt's own writer split in
two. `patch_install.py` installed it in the registered install.

- **Run by Claude, with screenshots:**
  - **Screenshots:** `PrintWindow` captures the 800 × 600 window while it's in the background.
  - **Input:** the game ignores mouse and key messages posted to its window. Real clicks (the cursor moved
    there, with the window in front) work.
- **E1, a message starting with a space and `;`, is skipped:** click 4 showed the announcement and click 5 went
  straight to the next check. The space is dropped and the line read as a comment. `validate` keeps flagging a
  translation that starts with `;` after spaces.
- **`【名前】,1` hides the name plate:** with `【ルナ】,1` the voice played and the text showed, but there was no
  name plate. The same line without `,1` showed ルナ in it. The game's five `,1` lines are voiced shouts or
  interjections (ルナ's 「逃がすか！！」, 謎の女性's 「はあっ！！」), where the speaker is probably off screen.
  vnt translates the name and keeps the `,1`, which is harmless.
- **The name plate shows at most 18 bytes:**
  - **The 31-byte name** (`Shinkurou Takamine of the Night`) gave an empty plate.
  - **A second trial** had one message for each name length from 14 to 30 bytes. Names of 14, 16 and 18 bytes
    showed in full. 19 and 20 bytes came out as a garbled yellow bar, and from 21 bytes on the plate was empty.
  - **18 bytes is also the game's own longest name** (`サラリーマン風の男`). vnt's limit went from 31 bytes to 18.
  - **The sixth game's official English names** are at most 15 bytes, except one 20-byte group name used once
    (`Mari & Aoi & Lycoris`), so 18 fits there too.
- **A split line keeps the name plate:** the second part of 真紅郎's split line, after the repeated `【真紅郎】`,
  showed his name plate. The original menu came next.

## Interface text and pictures (2026-11-27)

- **Interface text** (`START.SCN`, see nukitashi.md "Interface text" for the instructions): 4 lines. Three message
  boxes for players (the colour depth warning, a broken install, the disc request) and the `《選択肢》` label, here
  after the days of the week (`SUN` … `SAT`, `...`). No menu bar items: this engine version has no window menu.
  The other message boxes are developer errors, left out.
- **Pictures:** the 12 `.S25` files of `BR_D.WAR` vnt offers (thumbnails, glyphs and fills left out), and
  `WORDDIC2.S25` of the 1.01 update's `BR_U1.WAR`, which `START.SCN` loads as `u1\worddic2.s25`. `WORDDIC.S25` of the
  data archive is offered too, though no script names it any more. 2,705 frames in all; none incremental.
- **The screens:** `TITLE.S25` (the title menu: background, logo, buttons in three states), `SYSTEM.S25` and
  `SYSTEM2.S25` (menus, dialogs such as `終了しますか？`, settings, numbers), `CAUTION*.S25` (the warnings before
  the title), `EX*.S25` (the extras), `STAFF.S25` (the credits, one 400×11,568 frame), `WORDDIC*.S25` (the
  glossary).
- **In the game:** a patch built by the release `vnt.exe`, with the title's 最初から button painted in all three
  states (`TITLE.S25` frames 10–12) and `《選択肢》` translated, replacing `BR_D.WAR` and `BR_S.WAR`:
  - **It loaded:** the warnings, then the title.
  - **The painted button** showed exactly where 最初から was, while the background, the logo and the other buttons
    were unchanged. Quitting through the game's own dialog worked.
  - **`vnt uninstall`** put both archives back, with their sizes and dates as before.

## Routes (2026-12-24)

Read from `SRC_MAIN.SCN`'s bytecode for a route guide, and not played.

- **More instructions:**
  - `8E 03 <source> <destination>` assigns, `91 03 <variable>` adds 1.
  - `F4 01 <a> <comparison byte> <b> <address, 4 bytes with no type byte>` carries on when the comparison holds
    and jumps to the address when it doesn't. `00` is "equal" and covers nearly every use. `02` is "at least",
    going by `0xCE` (the chapter to resume, against 1). `01`, `03` and `05` appear in the staff roll's code and
    aren't worked out.
  - `59 02 <the table's end, an address of 4 bytes with no type byte> <variable> <84 address>…` jumps to the
    entry the variable's value picks.
  - `67 02 04 F0 00 00 00` after a `filename` assignment plays that script.
- **Numbered variables:** `0A`/`8A` and two bytes read and write a flag, `0E`/`8E` a system variable. A menu's
  answer goes from `g$sel` into flag 990, and the first option is 0.
- **Five counters:** flags 701 to 705 count points for ルナ, リネット, 凛子, アリス and 沙耶香. Each of the ten
  menus of the opening is followed by `OPnnnA.TXT` or `OPnnnB.TXT`, and each of those adds one point:

  | Menu | First option | Second option |
  | --- | --- | --- |
  | 1 | ルナ | 沙耶香 |
  | 2 | ルナ | 凛子 |
  | 3 | ルナ | 凛子 |
  | 4 | リネット | ルナ |
  | 5 | リネット | ルナ |
  | 6 | 沙耶香 | ルナ |
  | 7 | アリス | 沙耶香 |
  | 8 | アリス | ルナ |
  | 9 | リネット | 凛子 |
  | 10 | アリス | ルナ |

- **The route is flag 700:** after each point, while flag 700 is 0, it becomes 1 when ルナ has 4 points, and 2 to
  5 when リネット, 凛子, アリス or 沙耶香 has 3. After `OP011.TXT` a jump table sends 0 and 1 to `RU001.TXT`, 2 to
  `LI001.TXT`, 3 to `RI001.TXT`, 4 to `AR001.TXT` and 5 to `SA001.TXT`. Of the 1,024 ways through the menus,
  674 reach ルナ (96 of them with nobody at her mark), 120 沙耶香, 88 each リネット and 凛子, and 54 アリス.
- **One ending each:** a route plays its scripts in order, then `x004.TXT`, the routine at `0x8018` (the staff
  roll: the code after it reads `MUSIC_LENGTH` and `STAFF_ROLL_LINES`), `x004B.TXT`, sets system variable 700 to
  1 and returns to the title. `TOPMENU.SCN` reads that variable once.
- **The six menus inside the routes** (one in `LI`, two in `AR`, three in `SA`) are in adult scenes: each plays
  one of two scripts and rejoins, and changes no flag.

## Still to check in the game

The questions of milestone 8.0 are all answered. Unencrypted entries (round 1), English text and line breaks
(rounds 1, 2 and 4), message grouping (round 1), special characters and line starts (rounds 3 to 7), and names
(round 7).

- **`WINTBL.BIN`:** what changes when a speaker it lists, such as `ルナ`, is translated, with and without the
  translated table.
- **The routes:** that the choices lead where the bytecode says (see "Routes"), and what the title menu changes
  once a route is finished.

## How tests use it

Tests read its folder, the registered install, from the game map (`tests/games.json`, [GAMES.md](../GAMES.md))
and are skipped when it isn't on the PC:
- **`BloodyRondoTests`:** the indexes, the keys from `BR.EXE`, the scripts and the menus, read from the game's own
  archives. The 88 scripts vnt decrypts must give the SHA-256 of the probe's copies
  (`0fd03f16…cce722`, over each upper-case name and its contents), so the extracted folder isn't needed. Checked on
  2026-11-26: the registered install's `BR_T.WAR` gives the same bytes as the probe's copies. The standing picture
  table (`WINTBL.BIN`): the probe's 84 names, and a translated one.
- **`ShiinaRioGameTests`:** the whole pipeline, as for every Shiina Rio game: 32,745 lines in 82 scripts (32,709
  messages, 32 options and 4 interface texts) and 2,705 interface pictures. A translated line, name, menu option
  and interface text, and an edited picture, are read back from the patched `BR_T.WAR`, `BR_S.WAR` and `BR_D.WAR`
  with the game's keys. A translated `ルナ` is read back from the patched `WINTBL.BIN`, in all 4 records.

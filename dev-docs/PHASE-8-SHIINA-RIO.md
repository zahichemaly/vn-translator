# Phase 8 — Shiina Rio engine (plan)

**Status:** done: part 1 (8.0–8.4, 2026-11-24), 8.6, native decryption (2026-11-24), and part 2, 8.5, the choices
(2026-11-26). Every item of [Done when](#done-when) is met, and the last in-game confirmations (round 7) are in;
only the [Later](#later) list remains. The findings this plan rests on are in [bloody-rondo.md](games/bloody-rondo.md).
- **8.5:** the 32 options of `SRC_MAIN.SCN` are lines to translate; a translated menu is appended to the script
  and its one reference repointed, so no address moves. vnt's own patch showed the options in the game, and the
  game carried on after a choice.
- **8.6:** `vnt unpack` reads the test game's encrypted scripts itself, with keys it finds in `BR.EXE`; GARbro is
  only the fallback now.
- **A second game (v2.50, [libra.md](games/libra.md)):** unpacks and patches end to end, checked in the game.
  - **The 2.50 steps:** they come from a built-in list of known games.
  - **Patches that replace several archives:** built for it, and needed by 8.5 too.
  - **Its layout:** 52 columns × 4 rows, from the 1280-wide window.
- **8.0:** six rounds of checks in the game settled the design, and a seventh (2026-11-26) the last four
  questions. It cut the name limit from 31 bytes to 18 (see [8.0](#80-checks-in-the-game-before-code)).
- **8.1:** `vnt init` recognizes the test game, and `vnt inspect` reads all ten archive indexes. It reports the
  scripts, the encrypted files and the registry's install folder. The cipher matches the Python probe's
  answers, and 28 tests pass, the real-game ones included.
- **8.2:** the `.TXT` script format.
  - **Unpack:** `vnt unpack --from-folder` checks the extracted scripts against the archive index and finds
    32,709 messages in 80 of the 88 scripts, with 145 speaker names. Without a folder, it stops with the GARbro
    advice.
  - **Round trip:** every script comes back byte for byte, and takes a translation for every message.
  - **Tests:** 41 pass, the real-game ones included.
- **8.3:** patches.
  - **`repack`** builds `BR_T.WAR` from the original with the translated scripts swapped in. The independent
    Python probe reads it: all other 91 files are byte-identical, and only the translated lines differ.
  - **`install`** renames the original to `.BAK` (or keeps one), moves the patch in, and refuses a folder the
    game doesn't read. **`uninstall`** puts the original back.
  - **Tests:** all 389 pass, every real-game test included.
  - **Deferred:** several patch archives (to 8.5) and the "archive changed since unpack" warning.
- **8.4:** the game shows English.
  - **Word wrap:** set up at `init`: 48 columns, 3 rows, never drawn smaller.
  - **Long translations** are split into more messages, with the speaker repeated.
  - **Punctuation** becomes ASCII before wrapping.
  - **`validate`** checks speaker names.
  - **The trial:** 24 opening lines and 3 names, built and installed by `vnt.exe` on the registered install. In
    the game, they're wrapped between words, the names are in the name plates, and the long line came as two
    messages.
  - **Docs:** the user docs cover Shiina Rio.
  - **Tests:** all 393 pass.

The phase has two parts:
- **Part 1, the story** (8.0–8.4): the `.TXT` scripts, from checks in the game to translated lines in it.
- **Part 2, the choices** (8.5): the choice strings in the compiled `SRC_MAIN.SCN`.

## Goal

The same commands that translate KiriKiri games work on Shiina Rio (椎名里緒) games:
`init → inspect → unpack → export → translate → import → repack → install`. The test game is BLOODY†RONDO
(Shiina Rio v2.48, WARC 1.7 archives); its folder is set in `tests/games.json`.

### Done when

1. **Detection:** `vnt init` recognizes the game as Shiina Rio, and `vnt inspect` reports its archives, the WARC
   and engine versions, which entries are encrypted, and where the scripts are.
2. **Unpacking:** `vnt unpack --from-folder` takes the scripts extracted by GARbro, checks them against the
   archive index, and finds 32,709 messages (33,119 lines) in 88 scripts, with 145 speaker names.
3. **Round trip:** putting back untranslated text gives every script byte for byte, and rebuilding the archive
   with no translations gives identical entries.
4. **In the game:** translated lines and speaker names show in English, wrapped without split words, and
   `vnt uninstall` puts the original archive back.
5. **Checks:** `vnt validate` reports what the engine can't show: characters outside Shift-JIS and text it would
   read as codes.
6. **Choices (part 2):** translated choices show in the game, from the same `unpack → … → install` run.

Menus (images) and native decryption come after this phase (see [Milestones](#milestones)).

## What the test game showed

Details are in [bloody-rondo.md](games/bloody-rondo.md). In short:

- **Archives:** WARC 1.7. **Every index can be read with the engine's built-in key string,** which depends on the
  WARC version but not on the game, so listing archives needs no per-game keys.
- **Entry contents** are encrypted with a per-game scheme. It needs an image and a 48×48 region that the game's
  exe carries, plus five numbers per game. The exe is encrypted on disk, so vnt can't read them from it.
- **GARbro** knows this game's scheme and extracts everything.
- **Unencrypted entries are allowed:** 8 of `BR_T.WAR`'s entries are stored without encryption. So vnt may be
  able to write its patch without any per-game keys (checked in 8.0).
- **Entries can be copied byte for byte,** because their encryption doesn't depend on their position.
- **Scripts:** the story is in 88 Shift-JIS `.TXT` files in `BR_T.WAR`: `【名前】` speaker lines, message lines,
  `$COMMAND,…` lines and `;` comments. The only inline code is ruby (`_t!250,2,2,りさ/里紗`).
- **System scripts:** compiled `.SCN` files in `BR_S.WAR`. `SRC_MAIN.SCN` holds the choices, and `START.SCN`
  lists which archives the game loads.
- **Text:** the engine draws with ＭＳ ゴシック (monospaced) and wraps lines itself, one character at a time.
- **Earlier work:** the Chinese fan translation (Niflheim) rebuilt the whole `BR_T.WAR`. The current
  `BR_T.WAR` in the test folder was also rebuilt by some tool, with an English test line.

## Decisions (proposed)

| Topic | Decision |
|---|---|
| Code | Written from scratch, like the KiriKiri code. The references below are read, never copied or linked. |
| Project | A new `src/Vnt.ShiinaRio` project; engine ID `shiinario`, shown as "Shiina Rio". |
| Engine data | **Keys** come from the user's own game: vnt reads them from its executable. **Exception (2026-11-24, by choice):** what an executable doesn't hold, the extra steps of 2.49+ and the decode tables, ships in `vnt.exe` as a list of known games imported from GARbro's database (MIT, `THIRD-PARTY-NOTICES.md`), so users never need GARbro. The pictures and regions stay out: vnt finds those in the executable. |
| Reading contents | **Native decryption** (8.6, done): the keys come from the game's own executable. **Fallback:** files extracted by GARbro through `unpack --from-folder`, checked against the index, as for encrypted KiriKiri games. |
| Writing the patch | Translated scripts are stored **unencrypted**; only the index is encrypted, with the built-in key. No per-game keys are needed. To be confirmed in 8.0. |
| Delivering the patch | **Replace the archive that holds the scripts** (`BR_T.WAR`). All its other entries are copied byte for byte. `install` renames the original to `BR_T.WAR.BAK` in the game folder and moves the patch in; `uninstall` renames it back (see [Installing](#installing-original-renamed-to-bak)). |
| Why not a separate archive | Which archives the game loads, and in what order, is listed inside `START.SCN`, which is encrypted. A new archive would need a slot the game already looks for, and `BR_T.WAR` is only 1.2 MB, so replacing it costs nothing. |
| No hook DLL | The English fan patches for other Shiina Rio games hook the engine's file loader at a fixed address in each exe. vnt doesn't: a rebuilt archive works without one. |
| Text encoding | Scripts are written in Shift-JIS, the only encoding the engine reads. |
| Word wrap | `fixed` mode in columns, since the font is monospaced: half-width characters count 1 and full-width ones 2. Calibrated with `vnt repack --wrap-test`. |

## References

Read only. No code from these projects goes into vnt.

| Project | License | Used for |
|---|---|---|
| [GARbro](https://github.com/morkt/GARbro) `ArcFormats/ShiinaRio` | MIT | WARC reading, compression, encryption schemes |
| [Niflheim](https://github.com/Yggdrasill-Moe/Niflheim) `RioShiina` | None stated | Writing WARC archives, and the numbers and images BLOODY†RONDO's scheme uses. **Do not copy code.** |
| [Shiina-Rio-TL-Tools](https://github.com/MishaIac/Shiina-Rio-TL-Tools) | None stated | How English patches are delivered (a hook DLL and loose files), `.TXT` samples from v2.49 and v2.50 games. **Do not copy code.** |

## 8.0: Checks in the game (before code)

A probe script (kept with the bring-up skill's probes) builds test copies of `BR_T.WAR`. Each check is one
install, one look in the game and one restore. The user runs the game; the results go into
[bloody-rondo.md](games/bloody-rondo.md) and this plan is updated.

**Progress** (2026-11-24):
- **Restored:** the user put the original `BR_T.WAR` back.
- **Built:** `rio_check_lines.py` puts checks S2–S5 into `OP001.TXT`, before its first message, with the risky
  line starts last. `warc_replace.py` stores that file in a copy of `BR_T.WAR`: raw for check A (flags
  `0x00000002`), zlib for check B (`0x00000003`). Both are kept in the repo's `games/` folder (git-ignored).
- **Verified:** read back with the decrypting probe, every other entry of both copies matches the original.
- **Installed:** check A went into a copy of the game in the repo first, which the game turned out not to read
  (below). The later rounds went into the registered install. Both folders hold the original `BR_T.WAR` again.
- **A hint:** `START.SCN`'s sample message ends in four full-width spaces, as if the game pads rows itself.
- **First run, not valid:** the game showed its original first line, because it reads the install named in the
  registry, not the copy it was started from.
- **S1 passed (raw):** with check A copied into the registered install, the game showed the check
  messages. **The game reads a script stored without encryption,** so vnt's patches need no per-game keys.
  Check B (zlib) is still to run.
- **Round 1 of S2–S5** (details in games/bloody-rondo.md):
  - **Rows:** 48 columns; the engine splits words itself, and `_r` breaks a row.
  - **Two lines in a row** show as one message.
  - **Spaces** are kept inside a message.
  - **Codes:** `_` followed by a letter is a code; a backslash shows as `¥`.
  - **A 34-byte speaker name crashed the game.**
- **Round 2** (archive C, stored with zlib, so it also ran check B):
  - **Compressed scripts work.**
  - **Breaks:** rows broken with `_r` at 48 columns show correctly. A fourth row pushes the first above the
    window, so messages get at most 3.
  - **A crash:** a message of 60-column rows (176 bytes) crashed the game. vnt stays within 48 × 3 (148 bytes).
  - **Not reached** because of the crash: the symbols, the names and the line-start checks.
- **Round 3:** `* + = @ ~ -` show fine; **`{x}` crashed the game.**
- **Round 4:**
  - **Names:** 24- and 31-byte names don't crash (round 7: they don't show either).
  - **Rows:** the engine breaks any row after 57 columns, which explains round 2's crash (five rows).
  - **Symbols:** `$`, `|` and `_` look wrong.
  - **Line starts:** E2 (a space, then `$`) lost its text.
- **Rounds 5 and 6:** `*`, `+`, `@` and `~` are dropped, and no way of writing them worked.
- **Installing with `.BAK`:**
  - **Tried with `patch_install.py`:** a first install, an install over it that kept the `.BAK`, and an
    uninstall that restored the original exactly.
  - **In the game:** both the first and the updated patch showed, with the `.BAK` beside them.
- **Round 7** (2026-11-26), the four checks left open:
  - **E1:** a message starting with a space and then `;` is skipped as a comment, so `validate` keeps it an
    error.
  - **Split dialogue:** with the speaker line repeated, the second part keeps the name plate.
  - **`,1`:** hides the name plate; the voice and the text are unchanged.
  - **Long names:** the name plate shows at most 18 bytes. 19 and 20 came out garbled and longer names not at
    all, so the limit went from 31 bytes to 18.

| # | Check | Built how | Decides |
|---|---|---|---|
| S1 | **Unencrypted entries:** the game shows a changed `OP001.TXT` stored raw, without encryption (flags `0x00000002`); then one stored with zlib, unencrypted (`0x00000003`) | Every other entry copied byte for byte, the index rebuilt | Whether vnt can write patches without per-game keys. If not, 8.6 must come before 8.4. |
| S2 | **Row width:** a 100-character ruler of digits, a long English sentence, and a line of half-width spaces followed by text | As S1 | The column count, whether half-width letters are drawn at half width, and whether spaces that start a row are kept |
| S3 | **Line breaks:** two message lines in a row, and candidate break codes inside one message (`\n`, `_r`, `_n`, `\`) | As S1 | Whether two lines in a row are one message or two, and whether the engine has a line-break code |
| S4 | **Characters:** `,` `/` `_` `!` `\` and `$` inside messages; a message line starting with `;`, `$` and `【`; `“”‘’…—` | As S1 | What `CheckTranslation` must forbid and what `Inject` must escape |
| S5 | **Names:** an English speaker name in `【】`, short and long; a `【名前】,1` line | As S1 | Whether names fit the name box, and what `,1` does |
| S6 | **Archive order** (optional): a small `BR_E3.WAR` holding only a changed `OP001.TXT` | New archive, index only | Whether later archives win. Only matters for games whose scripts share a huge archive with images. |

## Architecture

### New project: `src/Vnt.ShiinaRio`

```
Vnt.ShiinaRio/
  ShiinaRioEngine.cs        detection, archives (the .BAK when present), patch naming, wiring     (8.1)
  ShiinaRioInspector.cs     the vnt inspect report                                               (8.1)
  RioIni.cs                 RIO.INI: engine version ([椎名里緒 v2.48] → 2480), Reg=, Arc=, window  (8.1)
  RegisteredInstall.cs      the registry key RIO.INI names: InstPath, DataPath                   (8.1)
  RioText.cs                Shift-JIS                                                            (8.1)
  ShiinaRioWrapDefaults.cs  starting word-wrap settings: 48 columns, 3 rows                      (8.4)
  Warc/
    WarcFormat.cs           constants, index rows, entries, compression tags                     (8.1)
    WarcKeyCipher.cs        the cipher keyed by the built-in string (the index; entries in 8.6)  (8.1)
    WarcIndex.cs            the index: layouts, decrypting and encrypting, rows                  (8.1)
    WarcReader.cs           header, index, entries; extraction, decrypting with the game's keys  (8.1)
    WarcScheme.cs           the game's keys: version, image, region, helper numbers              (8.6)
    WarcEntryKey.cs         the image factor, the SHA-1-like step, the region CRC, the date      (8.6)
    ExecutableKeys.cs       finds the keys in the game's executable and checks them              (8.6)
    RegionPng.cs            the region PNG: 8-bit RGBA, the five filters                         (8.6)
    Ypk.cs                  zlib with the KMKM mask, reading and writing                         (8.1)
    WarcWriter.cs           copies the original's data block, appends new entries, new index     (8.3)
    Yh1.cs                  Huffman, when a readable YH1 entry turns up                          (later)
  Txt/
    RioTxtParser.cs         lines: comments, commands, speakers, messages                        (8.2)
    RioTxtScriptFormat.cs   Extract / Inject / CheckTranslation                                  (8.2)
```

YH1 waits: the test game's only YH1 entry (`MOVTBL.BIN`) is encrypted, so nothing could test a reader.

`CommandServices.CreateDefault()` adds `new ShiinaRioEngine()` to the engine list, and the solution gets a
`tests/Vnt.ShiinaRio.Tests` project.

### Detection

- **Certain (1.0):** `RIO.INI` whose first section is `[椎名里緒 v…]` (Shift-JIS), or any `*.WAR` starting with
  `WARC 1.`.
- **Archives:** every `*.WAR` file with the `WARC 1.` magic. Their load order is inside `START.SCN`, which vnt
  can't read yet, so they're listed by name. That doesn't matter for this game: only `BR_T.WAR` holds scripts.
- **The folder the game really reads:**
  - **The setting:** `RIO.INI`'s `Reg=` names a registry key (under `HKEY_CURRENT_USER\Software`) whose
    `InstPath` the game uses instead of its own folder (games/bloody-rondo.md).
  - **At `inspect`** (8.1): vnt reads that key (`Microsoft.Win32.Registry`, part of .NET on Windows). When
    `InstPath` names another folder, it says so and how to switch: `vnt config game "<InstPath>"`.
  - **At `init` and `install`** (8.3, built): `init` warns the same way; `install` refuses to install where the
    game won't look.

### Reading WARC archives

- **Header:** `WARC 1.7`; index offset XOR `0xF182AD82`.
- **Index:**
  - **Reading:** a block the size of the engine's index buffer, decrypted with the built-in key over its first
    1 KB, XORed with the offset and the inverted version byte, then inflated after its 8 header bytes.
  - **Layout without per-game settings:** the name field size (32 or 16 bytes) and the buffer size (8,192 or
    16,384 rows) vary between engine versions. The reader tries the four combinations and keeps the one whose
    index inflates and whose rows fit inside the file.
- **Rows:** name (Shift-JIS), offset, stored size, unpacked size, file time, flags.
  - **Leftover rows:** names starting with a byte of 0x80 or more are skipped, as GARbro does. A game with
    Japanese file names would need a better rule, such as a leftover's name matching a real one but its first
    byte.
  - **Repeated names:** the first row counts.
- **Entries:** the 8-byte tag (YPK, YH1, YLZ or none, XOR the unpacked size), then the data.
  - **Unencrypted entries** are extracted directly.
  - **Encrypted entries** (flag `0x80000000`) are decrypted with the game's keys (8.6). When none are found,
    `unpack` explains that the files must come from GARbro through `--from-folder`, and `inspect` says the same.
- **Other WARC versions** (1.0–1.6, YLZ, the extra schemes of v2.49 and later) are reported as not supported yet
  rather than misread.
- **Floating point:** the cipher derives its start from `Math.Acos`, `Log`, `Exp` and `Pow`, and casts negative
  doubles to 32-bit integers with wrap-around, as MSVC does. .NET 9 and later saturate such casts, so the code
  casts through `long` explicitly. Every index of the test game must decrypt (a real-game test).

### Writing WARC archives

- **Input:** the original archive and the translated scripts.
- **Copied entries:** the original's whole data block (everything before its index) is copied byte for byte.
  New entries go after it, and only their rows change. Leftover rows and the replaced entries' old data stay
  where they were, so the game sees the same data it shipped with. `warc_replace.py` builds archives this way.
- **New entries:** stored unencrypted, raw or zlib, whichever S1 shows the game reads. The flags are the
  original's with the encryption bit cleared and the low bits set to match.
- **Index:** the original's 8 header bytes, the rows with new offsets and sizes, then zlib, the XORs and the
  built-in key cipher. Encrypting the original index's decrypted bytes gives back the original bytes exactly
  (checked by the probe), so the cipher's encrypting direction matches the engine.
- **No per-game keys** are needed for any of this, if S1 confirms it.

### The `.TXT` script format

Built in 8.2 (`Txt/RioTxtParser.cs`, `Txt/RioTxtScriptFormat.cs`).

- **Which files:** every `.TXT`. Files with no message lines, such as the 8 tiny route files (`OP001A.TXT`, …),
  give no text and get no translation file.
- **Reading by bytes:** lines are split on their bytes (`\n` is never a Shift-JIS trail byte), so untouched lines
  are written back exactly. A line .NET's code page 932 can't decode is read leniently, since only translated
  lines are re-encoded.
- **Lines:**
  - `;…` comment, `$NAME,…` command: kept as they are
  - `【名前】` or `【名前】,args`: the speaker of the next message
  - anything else that isn't blank: a message
- **Messages:** a run of message lines with nothing between them is one message, each line a row (round 1); 410
  messages in the game have more than one line. Translators see the rows joined by line breaks, without the
  full-width spaces some rows start with.
- **Speakers:** a speaker line names the speaker of the next message. In the test game it always comes right
  before it.
- **IDs:** `OP001.TXT#0`, numbering the file's messages from 0. There are no labels to anchor them (one `$LABEL`
  in the whole game). Context keeps the order and the line number.
- **What translators see:**
  - **Ruby:** `_t!250,2,2,りさ/里紗` becomes `[りさ]里紗`, as in `.scn` and `.ks`, and is left out of English.
    - **The reading runs to the `/`:** four lines in the game state the wrong reading length, or have none
      (`_t!250,5,4,クリーニング/通常分解`, `_t!250,4,1,/ブレード刀`).
    - **Ruby inside ruby:** it occurs once (`[モン][デュナミス]異能`).
  - **`_r`** shows as a line break, so a script vnt patched reads back as it was translated.
  - **Other `_x` codes** (none in this game) stay as they are.
  - **Literal braces** are doubled, as elsewhere.
- **Speakers:** `names.json` translates the name inside `【】`; anything after the bracket is kept.
  - **Length limit: 18 bytes,** the most the name plate shows (round 7); the game's own names are at most 18
    bytes too. 31-byte names don't crash but leave the plate empty, and a 34-byte one crashed the game (rounds
    1 and 4). `validate` and `repack` refuse longer English names, and names with characters the game can't
    show (`RioTxtScriptFormat.CheckName`).
- **Writing:**
  - **Untranslated scripts** stay byte for byte.
  - **Patched scripts** are written in Shift-JIS with CRLF, by position: only the message and speaker lines
    change.
  - **A translated message** is written as one line, its rows joined with `_r`, in place of the original's
    lines.
  - **Typographic punctuation:** `“”` and `‘’` become ASCII quotes, `…` becomes `...` and `—` becomes `--`.
    Shift-JIS has these characters only in full width, which looks wrong between half-width letters.
- **Checks** (`CheckTranslation`, which `validate` and `translate` run; `repack` refuses the same characters):
  - **Encoding:** characters Shift-JIS can't hold (`é`, emoji, …) are errors.
  - **Characters translations can't contain** (rounds 1–4):
    - **`{` and `}`:** they crash the game. Placeholders in translator text are `{…}`, so this is only about
      literal braces: the format rejects them instead of doubling them.
    - **`$`:** read as a code anywhere in a line; the rest of the line went missing.
    - **`_`:** followed by a letter it's a code, in either case: `_n` vanished, and a `_T` hid a whole message
      from the dialogue box. Followed by a space it looked wrong too.
    - **`|`:** looked wrong.
    - **`\`:** drawn as `¥`.
    - **`*`, `+`, `@` and `~`:** silently dropped (round 5), and no way of writing them worked (round 6).
  - **Fine:** `, . / ! ? : ; ' " ( ) [ ] # % & = - ^ < >` and the backquote.
  - **Line starts:** a message line can't start with `;` or `【`, even after spaces: E1 showed that the game
    drops the spaces and skips the line as a comment (round 7). So these are errors, and `Inject` refuses them.
  - **For the AI:** `TranslationRules` passes these on, so the model avoids them.

### Word wrap

- **The engine wraps by itself** after 48 columns, splitting words, and leaves everything after two rows on the
  third (round 1).
- **Mode:** `fixed`, in columns; ＭＳ ゴシック draws half-width characters at half the width of full-width ones.
- **Breaking rows:** `Inject` writes word wrap's `\n` as `_r`. Rows of at most 48 columns never reach the
  engine's own wrap, so words stay whole.
- **Defaults:** 48 columns and 3 rows, detected at `init`. Round 2 showed that a fourth row is cut off and that
  60-column rows can crash the game, so these are limits, not just defaults. `vnt repack --wrap-test` still
  works for other games.
- **Translations longer than 3 rows:**
  - **Splitting:** the message is split into further messages of up to 3 rows each, separated by a blank line,
    so the player clicks once more. The speaker line is repeated before each part, so the name plate stays.
  - **Why it's safe:** each part stays within 148 bytes, below the game's own longest line (156 bytes), and
    the voice plays with the first part.
  - **Why not shrinking:** there's no size code, and splitting can't overflow.
  - **The core change:** `WrapSettings` gets an overflow choice, shrink (KiriKiri) or split (Shiina Rio).
    `validate` doesn't warn about lines that will be split, but counts them, as it counts shrunk lines.
- **Shrinking:** no size code is known (`ScaleText` returns null), so `minScale` stays 100.

### Changes in `Vnt.Core`

Replacing a game archive is new; KiriKiri patches are always new files. Built in 8.3:

- **`IEngine.Patch`:** `PatchKind.NewArchive` (the default, KiriKiri) or `PatchKind.ReplacesArchive` (Shiina
  Rio). For Shiina Rio, `ChoosePatchFileName` names the archive that holds the scripts (`BR_T.WAR`).
- **`IEngine.CheckGameFolder`:** says why a patch installed in this folder wouldn't reach the game (default:
  nothing). `init` prints it as a warning and `install` refuses with it. Shiina Rio uses it for the registry's
  install folder.
- **Reading the original while our patch is installed:**
  - **The problem:** once installed, the game folder holds our archive, not the original.
  - **The fix:** the engine's `FindArchives` lists `BR_T.WAR.BAK` instead of `BR_T.WAR` when it exists, so
    `unpack` and `inspect` read the original. `repack` finds it with `Installer.FindOriginal`.
- **Building on the original:** `IArchiveFormat.BuildAsync` takes the original archive to copy from (null for
  XP3).
- **Installing:** the `.BAK` install mode below. KiriKiri keeps its current one.

Left for later:

- **More than one patch file:** only part 2 needs it (`BR_S.WAR` for `SRC_MAIN.SCN`), so it comes with 8.5.
  `repack` then builds one archive per replaced archive, and `install` records them all (`InstallRecord`
  already holds a list).
- **A game update or another tool may replace `BR_T.WAR`:** `unpack` could record the original archive's size
  and time, and `repack` and `install` warn when it no longer matches. Not built yet.

### Installing: original renamed to `.BAK`

Every patch file for this engine replaces a game file of the same name, so `install` always keeps the original
next to it, renamed. There's no backup folder. For each patch file, `BR_T.WAR` for example:

- **Where:** the folder the game really reads (the registry's `InstPath`, see [Detection](#detection)).
- **First install** (no `BR_T.WAR.BAK` yet):
  1. Rename the game's `BR_T.WAR` to `BR_T.WAR.BAK`.
  2. Move the built `BR_T.WAR` from the project's `build/` folder into the game folder.
- **Installing again,** for example an updated patch (`BR_T.WAR.BAK` already exists): keep `BR_T.WAR.BAK` as
  it is, and only replace `BR_T.WAR` with the new patch. The original is never overwritten, whoever made the
  `.BAK`.
- **Refusing:** with neither `BR_T.WAR` nor `BR_T.WAR.BAK` in the folder, there's nothing to replace, so it's
  the wrong folder and `install` stops.
- **If the move fails,** a `.BAK` made by this install is renamed back, so the game is never left without the
  file.
- **The patch is moved,** so `build/` no longer holds it; installing again needs a new `vnt repack`.
- **`uninstall`:** delete `BR_T.WAR` and rename `BR_T.WAR.BAK` back to `BR_T.WAR`. With no `.BAK`, it leaves
  `BR_T.WAR` alone and says so, since that may be the original.
- **`project.json`** records each installed file and its `.BAK` name (`InstalledFile.BackupFileName`).
- **The core change:** `IEngine` says which install mode the engine uses; `Installer` gains the rename mode.
- **`--from-folder`:**
  - **Checking files:** Shiina Rio's `LearnPatchEncryptionAsync` checks the extracted scripts against the index
    (name and unpacked size) and reports any that don't match.
  - **Keys:** none to learn; the message says the patch is written unencrypted.
- **Messages:** a few user-facing messages and docs talk about `patchN.xp3`; they become engine-neutral.

### `vnt inspect` for Shiina Rio

- **Engine:** the version from `RIO.INI` and the WARC version.
- **Archives:** each with its row count, leftover rows, file types, and how many entries are encrypted.
- **Scripts:** where the `.TXT` scripts are, and the system scripts.
- **Readability:**
  - **Encrypted contents:** whether they can be read: a `Keys` row says where the keys were found (8.6).
    Without them, the findings say to extract the scripts with GARbro and use `unpack --from-folder`.
  - **Unsupported variants,** such as other WARC versions or extra schemes, by name.
- **The patch:** which archive it will replace, and whether a `.BAK` of it is already in the game folder.

## Tests

- **Unit tests** (`tests/Vnt.ShiinaRio.Tests`), with handmade data only:
  - **Index cipher:** a known-answer test on a small buffer, with the expected bytes computed by the independent
    Python probe and recorded in the test.
  - **Archives:** write then read, with raw and zlib entries, leftover and repeated rows, and both name sizes.
  - **Copying:** a rebuilt archive keeps untouched entries byte for byte.
  - **Scripts:** handmade `.TXT` files cover comments, commands, speakers with and without `,args`, ruby, blank
    lines and Shift-JIS edge cases. Round trip, injection and checks.
  - **Pipeline:** the core changes run on the fake engine, which gains a "replaces an archive" mode: install over
    a game file (it becomes `.BAK`), install again (the `.BAK` is kept), unpack while installed (reads the
    `.BAK`), uninstall (the `.BAK` is renamed back).
- **Real-game tests** on BLOODY RONDO, whose folder comes from the game map ([GAMES.md](GAMES.md)); skipped when
  it isn't on the PC. They need the original `BR_T.WAR` in the folder. (At first they read GARbro's output of
  `BR_T.WAR` from a folder next to the game; since vnt finds the keys, they check its own decryption against the
  probe's digest.)
  - **Indexes:** every archive's index reads: `BR_T.WAR` has 103 rows for 92 files; `BR_V1.WAR` has 6,617 rows.
  - **Rebuild:** rebuilding `BR_T.WAR` with no changes gives identical entries and an index that decrypts to the
    same rows.
  - **Scripts:** the extracted files match the index, and 88 scripts give 32,709 messages and 145 speaker names.
    These counts come from the probe survey; if a number disagrees, measure again another way first.
  - **Round trip:** every script comes back byte for byte.

## Docs

- **`docs/`:**
  - **`index.md` and `getting-started.md`:** the supported engines.
  - **`encrypted-games.md`:** a Shiina Rio section on extracting with GARbro, then `--from-folder`.
  - **Command pages:** `commands/inspect.md`, `commands/unpack.md` and `commands/install.md` (it replaces
    `BR_T.WAR`, keeping the original as `BR_T.WAR.BAK`).
  - **`word-wrap.md`:** monospaced games.
  - **`troubleshooting.md`.**
- **`README.md`:** the supported engines.
- **`dev-docs/`:** `PLAN.md` (status, phases, layout), `games/bloody-rondo.md`, and this plan's status.
- **Skills:** `new-game-bringup` gets a Shiina Rio branch, with `warc_index.py` and `rio_txt_survey.py` as its
  probes.

## Milestones

| # | Milestone | Done when |
|---|---|---|
| | **Part 1: the story** | |
| 8.0 | **Checks in the game** with probe-built archives (S1–S6) | The answers are in games/bloody-rondo.md and this plan is updated |
| 8.1 | **Reading** *(done 2026-11-24)*: `Vnt.ShiinaRio` with detection, `RIO.INI`, the registry, the WARC reader (index cipher, YPK) and `inspect` | `vnt init` and `vnt inspect` describe the test game; every index reads in the real-game tests |
| 8.2 | **Scripts** *(done 2026-11-24)*: the `.TXT` format, and `--from-folder` checks against the index | 32,709 messages in 88 scripts from the extracted files; every script round-trips |
| 8.3 | **Writing** *(done 2026-11-24)*: the WARC writer and archive-replacing patches in the core | A rebuilt `BR_T.WAR` keeps untouched entries identical; install, unpack-while-installed and uninstall work on the fake engine |
| 8.4 | **In the game** *(done 2026-11-24)*: translated lines and names, word wrap, validate rules, docs | Items 1–5 of [Done when](#done-when) |
| | **Before part 2, by choice: native decryption** | |
| 8.6 | **Native decryption** *(done 2026-11-24)* of entry contents, moved ahead of 8.5 | `unpack` works without GARbro |
| | **Part 2: the choices** | |
| 8.5 | **Choices** *(done 2026-11-26)* in `SRC_MAIN.SCN`, with `BR_S.WAR` as a second replaced archive | Item 6 of [Done when](#done-when): translated choices show in the game |

### 8.5: Choices

- **Where:** about 30 strings in `SRC_MAIN.SCN`, compiled bytecode in `BR_S.WAR`. GARbro extracts it like the
  scripts.
- **Research first:** the `.SCN` string layout: whether strings are length-prefixed or zero-terminated, and
  whether anything points into the bytecode by offset, which longer English strings would break.
- **Script format:** a second `IScriptFormat` for `.SCN` that changes only the choice strings. IDs follow the
  strings' order (`SRC_MAIN.SCN#c03`); untranslated files stay byte for byte.
- **Patch:** `BR_S.WAR` rebuilt the same way as `BR_T.WAR`. `START.SCN` is in the same archive and is copied
  unchanged. Patches that replace several archives already work (built for the second game), so this needs no
  core change.
- **Checks in the game first,** as in 8.0: one changed choice, longer than the original, stored unencrypted.
- **Also in reach:** the `《選択肢》` label and other short strings in `START.SCN`, if the game shows them.
- **Result (done 2026-11-26; games/bloody-rondo.md, "Choices"):**
  - **Addresses are absolute,** as feared: 91 address operands in `SRC_MAIN.SCN` alone, so a longer string in
    place would move everything after it.
  - **But menus are data, jumped over:** `58 02 84 [end]` (goto), then the block (a count and the options), then
    `8E 03 84 [block] 92 p` (p := the block) and the menu instruction. Each of the 16 menus has exactly one
    reference.
  - **So translated menus are appended:** the new block goes at the end of the file and the reference is
    repointed (`Scn/ScnMenus.cs`). Nothing moves, so saved games and every jump stay valid; the old block stays as
    unused data. No disassembler was needed.
  - **Two layouts:** 2.48 keeps count then strings; 2.50 (the sixth game, 17 menus, 36 options) puts a value
    byte before each option. Both are read, and the value bytes kept.
  - **The format:** `Scn/RioScnScriptFormat.cs`, kind `choice`, IDs `SRC_MAIN.SCN#m01.1` (menu, option), the
    menu's other options in the note. Options are one line of at most 44 columns: 44 fit the menu box in the
    game (about 46 would).
  - **In the game:** a trial with a cut-down opening, then a patch built entirely by vnt, showed the English
    options, and the game carried on after the choice.
  - **Not done:** the `《選択肢》` label and other strings in `START.SCN`.

### 8.6: Native decryption

- **What it needs:** the scheme's image (a JPEG of about 33 KB) and 48×48 region, both inside the decrypted exe,
  and the game's five helper numbers.
- **The problem:** `BR.EXE` decrypts its own code and data when it starts (the `.riox` section), so they can't
  be read from the file on disk as they are.
- **Research done (2026-11-24, games/bloody-rondo.md "The keys inside BR.EXE"):**
  - **In memory:** a read of the running game found all three together in `.data`.
  - **On disk:** the loader only XORs `.text` and `.data` with a 256-byte repeating key, and `.data`'s zeros give
    the key away. Everything comes from `BR.EXE` on disk: no running game, no GARbro, no reference files.
- **Design:**
  - **Finding the executable:** the game folder's `.exe` files, small ones first. Each is decrypted by majority
    vote over its `.data` and searched for the key string. Unprotected executables work the same way: their key
    comes out as zeros.
  - **Finding the keys:** in the decrypted `.data`, the key string's start (`Crypt Type `: BR.EXE's copy goes on
    "Yoshikun", not "20011002" like the index's), then the JPEG (`FF D8 FF`), then the PNG (parsed to `IEND`). The
    image runs from the JPEG's start to between its end marker and the PNG; the helper numbers are 5 words just
    after the PNG.
  - **Choosing among candidates:** encrypted YPK entries decrypt or not, and zlib's checksum decides (`Ypk` reads
    on to the stream's end so the checksum is checked).
    - **First version:** each candidate (image length, helper position) decrypted 4 entries of the script
      archive, then up to 32. Exactly one passed for the test game, and it passed all 71 entries.
    - **Since the sixth game:** the 32 smallest entries of all the game's archives settle the version and the
      helper position. Each entry's allowed image bytes are found once (a one-byte image makes the cipher use
      that byte), then every length is checked against them, with more entries, up to 256, while lengths tie.
  - **Which image length first:** each entry tests only one byte of the image, and a wrong byte still decrypts
    many entries, so lengths can tie. The likeliest ends go first: the image is the JPEG plus a Shift-JIS notice
    after it, up to the notice's zero byte; then the JPEG alone; then the PNG's start; then every other length.
  - **The region:** the PNG, decoded with our own small reader (8-bit RGBA, zlib and the 5 filters).
  - **The cipher:** `WarcKeyCipher.DecryptEntry` and `WarcEntryKey`: the index cipher plus the image factor, the
    SHA-1-like step over bytes 52–116, the region CRC and the FILETIME date fields (our own calendar code: the
    years go past .NET's 9999).
  - **The scheme version** comes from `RIO.INI` (2.48 → 2480).
  - **In use:** `WarcReader` decrypts encrypted entries when the engine found the keys; otherwise the GARbro
    advice stays. `inspect` says which. `--from-folder` keeps working.
  - **Out of scope:** the extra schemes of v2.49 and v2.50 (seed, extra image, decode table). An entry flagged
    for them is reported as unsupported.
- **Never:** shipping the engine's images in `vnt.exe`; they're read from the user's own game.
- **Worth it because:** no GARbro step, and `START.SCN` and `SRC_MAIN.SCN` become readable, for the real
  archive order and the choices (8.5).
- **Result (2026-11-24):**
  - **The test game:** `vnt inspect` shows `Keys  found in BR.EXE`, and `vnt unpack` without `--from-folder`
    extracts all 88 scripts in about a second, identical to GARbro's copies (32,709 lines in 80 scripts).
  - **Tests:** the real-game test checks the keys found (a 33,438-byte image, the helper numbers) and every
    script. Unit tests build a made-up executable and archive, and check the cipher and `Spread` against answers
    from the independent Python probe.
- **A second game (v2.50, 2026-11-24, [libra.md](games/libra.md)):** all 132 scripts unpack, and its patches
  work in the game.
  - **Base keys:** found in its exe after small fixes. `RIO.INI` is in English there, and the picture runs 13 KB
    further than in BR.EXE, through an extra block.
  - **Choosing the picture's length** changed: each sample's allowed picture bytes are found once, then every
    length is checked against them, with samples from all archives, added while more than one length fits.
  - **v2.50's extra steps and the decode table** come from vnt's list of known games (`Warc/KnownSchemes.json`),
    imported from GARbro's database by choice (see Engine data above). 14 of its 35 games with extra steps use
    variants vnt has code for. Unknown games and other variants are refused with a message, never read wrong.
  - **Patches for 2.49+:** the game applies its steps to a patch's unencrypted files too, so `repack` applies them
    in reverse (checked in the game). Unknown games and unsupported variants are still refused.
  - **Patches that replace several archives (done ahead of 8.5):** each patched script goes into the archive the
    game reads it from (`IEngine.AssignPatchArchives`). `repack` builds one patch per archive and records them in
    `PatchFileNames`; `install` and `uninstall` handle each with its own `.BAK`. The second game needs it for
    `LIBRAES_T.WAR` and `LIBRAES_P1.WAR`.
  - **Its layout:** the engine breaks rows only at spaces, after about 56 characters, and shows 4 rows in a
    1280-wide window. Messages far longer than the window crash it. vnt suggests 52 columns × 4 rows for 1280-wide
    windows, and 48 × 3 otherwise.

### Later

- WARC 1.0–1.6, and the YLZ and YH1 compressions
- the 10 extra-step variants of v2.49+ games that are custom code (vnt has 6 of the 16, and the decode tables;
  `UshimitsuCrypt` came with NUKITASHI, [nukitashi.md](games/nukitashi.md))
- the "archive changed since unpack" warning ([Risks](#risks), 7)
- **Done since (2026-11-27):** the `《選択肢》` label and the other interface text of the `.SCN` scripts (menu
  bar, message boxes), and the `.S25` pictures as PNG files to edit (PLAN.md, "UI text and images (Shiina Rio)").

## Risks

1. **The game refuses unencrypted entries.** Then patches need the full scheme, and 8.6 comes before 8.4. Unlikely:
   the same archive already holds unencrypted entries. S1 settles it first.
2. **English layout:**
   - **The risk:** the engine wraps one character at a time and may drop spaces at a row's start, so padding
     wouldn't line up.
   - **Fallbacks:** a line-break code if S3 finds one; otherwise, change the system scripts' wrapping (the `.SCN`
     work of 8.5) or write our own hook DLL (PLAN.md's "Later").
3. **Characters the engine reads as codes** (`_`, maybe `,` or `\`). S4 lists them; `validate` and the AI rules
   keep translations clear of them.
4. **Choices need compiled-bytecode changes** (8.5). If strings are referenced by offset, longer English choices
   need every reference fixed, which means understanding much more of the `.SCN` format. Menus (images) stay
   untranslated in this phase. **Resolved:** a menu's options are found through one address, so translated
   menus are appended and nothing moves (see [8.5](#85-choices)).
5. **Other Shiina Rio games differ:** the name field size, the index size, the WARC version and extra schemes.
   The reader detects each variant and says what isn't supported, rather than guessing.
6. **Floating-point differences:** the cipher depends on exact `double` results. A last-bit difference between
   .NET and the game's C runtime would corrupt an index. Checked by decrypting every index of the test game, and
   by the game reading our index in S1.
7. **The game folder changes under us:** an official update or another tool may replace `BR_T.WAR`.
   - **At install:** the `.BAK` holds whatever was there at the first install, and later installs keep it.
   - **Before repack and install:** vnt compares the archive with what it unpacked and warns on a mismatch.

## Open questions

None left. **Answered:**
- **Choices** are part 2 of this phase (2026-11-24).
- **The earlier English test** (a `BR_T.WAR` from 2025-03-08 with an English line) no longer matters: vnt's own
  patches showed English in the game, and the original was restored on 2026-11-24.
- **GARbro** was accepted as the extraction step until 8.6; since 8.6 it's only a fallback, and vnt ships the
  data it needs from GARbro's database (2.49+ steps and decode tables).

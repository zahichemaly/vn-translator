# NUKITASHI

The third Shiina Rio game, and the second on engine v2.50. vnt couldn't read it at first: its extra step,
`UshimitsuCrypt`, wasn't supported, and vnt's key search took the wrong length for the engine's picture. Both are
fixed. Findings come from vnt's debug build, GARbro's source and the probe scripts on 2026-11-26; the game folder
wasn't modified.

| | |
|---|---|
| Title | 抜きゲーみたいな島に住んでる貧乳はどうすりゃいいですか？ (Qruppo) |
| Location | The `path` of `nukitashi` in `tests/games.json`: the install its registry key names |
| Engine | Shiina Rio v2.50 (`NUKITASHI.EXE`; `RIO.INI` starts with `[椎名里緒 v2.50]`), a 1600×900 window |
| Archives | WARC 1.7 (`NUKITASHI_*.WAR`) |
| Script system | `.TXT` story scripts: 132 in `NUKITASHI_T.WAR`, 2 in `NUKITASHI_D.WAR`; `.SCN` in `NUKITASHI_S.WAR` |
| Known game | GARbro's "Nukige Mitai na Shima ni Sunderu": extra step `UshimitsuCrypt`, and a decode table |

## Files in the game folder

| Archive | Files | Contents |
|---|---|---|
| `NUKITASHI_S.WAR` | 6 | Compiled system scripts (`START.SCN`, `SRC_MAIN.SCN`, `TOPMENU.SCN`, …) |
| `NUKITASHI_T.WAR` | 137 | **The story:** 132 `.TXT` scripts and 5 `.BIN` tables |
| `NUKITASHI_D.WAR` | 46 | Images, movies, sounds, a font (`.ttf`), and 2 `.TXT`: `DUMMY.TXT` (empty) and `ROUNDED-X-MGENPLUS-1M.TXT` (the font's license) |
| `NUKITASHI_E1/E2/G1/G2.WAR` | 89–173 each | Images (`.s25`) |
| `NUKITASHI_M.WAR`, `NUKITASHI_V.WAR` | 433, 16,005 | Music and voices (`.ogg`) |

- **Flags:** nearly every entry is `0xC0000003`: encrypted, and the decode table after unpacking.
- **Leftover rows and repeated names** in most archives, as in BLOODY RONDO; vnt skips them.
- **The registry key** `software\Qruppo\抜きゲーみたいな島に住んでる貧乳はどうすりゃいいですか？` names this folder.

## Keys

- **In `NUKITASHI.EXE`:** the helper numbers `90B989AF 60BA6AB8 86B9E6B9 F3B999B9 F2B9BCA8`, the same as GARbro's,
  so vnt finds the game in its list.
- **The picture is 46,111 bytes:** the JPEG (33,370), its notice up to the zero byte (33,398), then an extra block, as
  in Libra.
- **Why vnt took 33,398 at first:**
  - **Few samples:** from 2.49, the search uses only entries under 0x400 bytes, which the extra steps of an unknown
    game can't have changed. It also skipped every entry with the decode table, though the step after unpacking
    doesn't touch the zlib data. That left 3 samples, which allow 5,599 lengths, and the likeliest (the notice's end)
    won.
  - **What it broke:** 35 of the 132 scripts in `NUKITASHI_T.WAR`, and `PLAUNCH.SCN` and `SRC_MAIN.SCN`, failed
    with "its zlib data is damaged".
- **The fix (2026-11-26):**
  - **More samples:** entries with the decode table after unpacking count. The 14 small samples allow 2 lengths,
    38,288 and 46,111.
  - **A tie-break:** when the helper numbers name a known game whose extra steps vnt can undo, the smallest larger
    entries (up to 32), with those steps undone, settle the tie. Checked against every encrypted zlib entry of `S`,
    `T` and `D`: only 46,111 decrypts all 187.

## The extra step: UshimitsuCrypt

From GARbro's source (`ArcFormats/ShiinaRio/WarcEncryption.cs`, MIT):

- **Only after unpacking:** a file of 0x100 bytes or more gets its first 0x40 words XORed with the key, GARbro's
  `m_key` (`0x5EA13181` for this game). Nothing happens before unpacking.
- **In vnt:** `WarcExtraStep` reads `m_key` as the seed. `KnownSchemes.json` stays as GARbro's import writes it.
- **Checked:** every `.TXT` decrypts to clean Shift-JIS text. Those bytes (the first 0x100, and 0x200–0x2FF for the
  decode table) are outside what zlib's checksum covers, so a wrong step would show there.
- **Patches:** the writer applies the step in reverse, like Libra's. A patch read back through the game's keys and
  steps gives the scripts as written (a test, not checked in the game).
- **Two other games** in vnt's list use the same variant (Chuuni Hime no Teikoku, Kiki Mimi), so vnt has the code
  for their step too; neither is tested.

## Scripts

### Story scripts (`.TXT`)

From `rio_txt_survey.py`, matching what vnt finds:

- **Messages:** 49,079 in 133 scripts (`DUMMY.TXT` has none), 28,480 with a speaker.
- **Speakers:** 361 names, led by 【淳之介】 (12,418). Some name both the character and what the plate shows:
  `【文乃/吹子】`, `【防人老人/？？？】`, `【モブ女A/女子生徒A】`. vnt keeps each as one name for `names.json`.
- **Ruby:** 416 codes. vnt shows them as `[よみ]字`, except 5 the scripts write wrong, which stay as they are:
  `_t!250,4.4.・・・・/ポイント` and `_t!250,3.3.・・・/お加減` (dots for commas), `_t!250,・・/違う` (no lengths),
  `_t!250,[パートナー]オカズ` and `[_t!250,7,3,せいしょくしゃ]性触者` (brackets).
- **Scene titles:** 131 `$TITLE` commands (`$TITLE,冷泉問答-5.5-`), which vnt doesn't offer.
- **The font's license** (`ROUNDED-X-MGENPLUS-1M.TXT`, in `NUKITASHI_D.WAR`) reads as messages too. The game never
  shows it, so translating it is harmless. `repack --flag-scripts` flags it like every script with messages, so that
  patch rebuilds `NUKITASHI_D.WAR` (62 MB) besides `NUKITASHI_T.WAR`.
- **Message length:** up to 282 characters, median 25.

### Choices (`SRC_MAIN.SCN`)

- **2 menus, 5 options,** in the 2.50 layout with a value byte before each option: the heroine (`ヒナミ`, `奈々瀬`,
  `美岬`), then `――このまま倒れるわけにはいかない` / `だが、肉体の限界には敵わない――`.
- **Counted twice:** by vnt (from the goto before each block) and by a probe that looks for the menu instruction that
  reads the block.

### Interface text (`.SCN`, 2026-11-27)

The compiled system scripts hold a little text the player sees, inline in the code. `scn_ui_survey.py` in the
bring-up skill lists it; vnt finds the same (`ScnStrings`).

- **Where, by instruction:**
  - **`80 07`, a message box:** a string operand for the text, then one for the title (the game's name here).
  - **`AC 08`, a menu bar item:** the fourth operand, after a menu, flags (`0x10` for a submenu) and an ID. Here
    `ウィンドウサイズ` and `終了`, with `OK` under `終了`.
  - **`D1 02` and `D3 02`, text copied or added to a buffer:** the second operand. `(標準)` is added to the
    current window size (`1600x900(標準)`), which becomes a menu item.
  - **`《選択肢》`:** the label of choices in the text history. It sits in data after a function, between zeros:
    after `...` here and in Libra, after the days of the week in BLOODY RONDO. Nothing points at it by address.
- **Operands:** a type byte, then `04` and an int, `84` and an address, `08`/`0A`/`0C`/`0E` (or with bit 7) and 2
  bytes, or `10`/`11`/`12`/`92` and a zero-ended string.
- **In place only:** strings are inline and every address in the file is absolute, so a translation takes at most
  the Japanese's bytes and is padded with spaces. The window size menu item gets "(std)" at most, 6 bytes.
- **Left out:**
  - **Developer errors:** most message boxes report the scripts' own errors, such as `$EX,10,0:フラグ設定エラー`
    or `アクションキューバッファオーバー(1)`. They name a command, say `ERROR`, or end with エラー or オーバー, maybe
    numbered. The title of such a message box is left out too.
  - **Names the engine uses:** `椎名里緒 v2.50` (the section of `RIO.INI`), the registry path, `ＭＳ ゴシック`, and the
    line-breaking tables starting with `_`.
- **Found:** 11 texts, 9 in `START.SCN` (5 message boxes and their title, the 2 menu items, `(標準)`, the choice
  label), `スクリプトファイルが見つかりません : ` in `PLAUNCH.SCN`, and the game's name as a message box title in
  `SRC_MAIN.SCN`.
- **The menu bar shows only with `WindowSizeMenu=1`** in `RIO.INI` (it's 0 here). Libra, with 1, shows the same
  two items in its English translation, `Exit` and `Window Size`. Not checked in this game.

### Interface pictures

- **What vnt offers:** 1,180 frames in 12 `.S25` files of `NUKITASHI_D.WAR`, none incremental, among them `SYS.S25`
  (450 pictures in 453 frames: three are 0×0), `TITLE.S25` and `TITLE2.S25`, `SCENARIO.S25`, `ATTENTION.S25`. The
  system scripts also name `b\eyecom*.s25`, which the game doesn't ship.
- **Not checked in the game:** the game's folder is under Program Files, where `vnt install` needs write access.
  The same pictures were checked in the fifth and sixth games.

### Faces looked up by speaker name (`FAUTOTBL.BIN`, 2026-11-27)

`rio_name_tables.py` in the bring-up skill reads the table and counts how the scripts use faces.

- **What it is:** `FAUTOTBL.BIN`, in `NUKITASHI_T.WAR` with the story scripts, maps 14 faces to their speakers:
  `ASANE` to `麻沙音`, `JUN` to `淳之介`, … `TOUKA` to `桐香`. `START.SCN` loads it with the other tables
  (`voitbl.bin`, `movtbl.bin`, then `fautotbl.bin`).
- **Layout,** 1,208 bytes:
  - **Two lists of 14,** each ended by an empty record: the faces (`ASANE`, for `f\ASANE_01F.s25`), then the
    speakers, in the same order.
  - **A record:** a 4-byte number counting from 0, then the name. A face's record is 36 bytes (a 32-byte name), a
    speaker's 44 (a 40-byte field, all zero after the name).
  - **The first two words:** the offsets of the first face's name (8) and of the first speaker's name (0x224). The
    second stands where the first face's number would be.
- **What it's for, checked in the game:** every script starts with `$FACE_AUTO,1`. Then a line of one of the
  table's speakers that no `$FACE` gave a face gets the speaker's face by itself, found by the name in `【】`. In the
  Japanese game Junnosuke's face shows at `「くうぅ……っ！？」`, which has no `$FACE` before it (the script clears the
  face with `$FACE` right after). With `【Junnosuke】` in the scripts and the table as shipped, it doesn't; with
  `Junnosuke` in the table too, it does (rounds 3 to 5 of "In-game tests"). So a translated name the table doesn't
  have loses these faces.
- **How many lines:** 3,365 messages of the table's speakers have no face set and no `$FACE` before them
  (`rio_name_tables.py faces`), and 766 more come right after a `$FACE` that clears the face.
- **Faces `$FACE` sets don't use it:** with translated names and the table as shipped, Junnosuke's face showed where
  a `$FACE` set it, and went away when Touka spoke (round 3). A first guess, that the game checks such faces
  against the speaker through the table, was wrong.
- **What vnt does:** `repack` writes the translated names into the speakers' list too, and the table goes into
  `NUKITASHI_T.WAR` with the scripts. A name takes at most 31 bytes there, and `validate` reports a longer one; the
  18-byte limit for the name plate is lower anyway.
- **`【A/B】` names:** the table has the part before the `/` (`文乃` for `【文乃/吹子】`). If the game looks faces up
  by that part, a translation of `文乃/吹子` should start with the translation of `文乃` and a `/`. Not checked.
- **Projects unpacked before:** their `raw/` has no table. `vnt unpack` again, then `vnt import`, since unpacking
  doesn't keep the imported `names.json` in `store/`.

## Word wrap

- **What vnt suggests:** 52 columns and 4 rows, the layout checked in Libra's 1280-wide window. This window is
  1600×900. **Not checked in the game.**

## Run with the debug vnt.exe (2026-11-26)

| Step | Result |
|---|---|
| `vnt inspect`, before | `Known game  …: extra steps (UshimitsuCrypt, not supported yet), decode table`; 131 of the 134 `.TXT` scripts unreadable |
| `vnt unpack`, with UshimitsuCrypt only | `PLAUNCH.SCN in NUKITASHI_S.WAR can't be unpacked: its zlib data is damaged` (the picture's length) |
| `vnt inspect`, after | `Keys  found in NUKITASHI.EXE`, `Known game  Nukige Mitai na Shima ni Sunderu: extra steps (UshimitsuCrypt), decode table` |
| `vnt unpack`, after | 140 files from 9 archives in 1.5 s, **49,084 lines in 134 scripts** (49,079 messages and 5 options) |

## In-game tests

`vnt install` writes into the game's folder, which its installer put in a folder Windows protects, so it needs a
PowerShell run as administrator. The game reads our patch (round 2 below).

### Faces with translated names: prepared (2026-11-27)

- **The patch:** the `nukitashi` project of the debug `vnt.exe` translates six names and no lines: `淳之介` as
  `Junnosuke`, `桐香` as `Touka`, `麻沙音` as `Asane`, and their `/？？？` forms as `Junnosuke/???`, `Touka/???` and
  `Asane/???`. `build\NUKITASHI_T.WAR` has them in the scripts and in `FAUTOTBL.BIN`. Copies are in the project's
  `face-test` folder: `with-fix` (the same) and `before-fix` (the names in the scripts only, as vnt did before).
- **What to look at,** in a new game's prologue (`01_C_00.TXT`):
  - **Junnosuke's face** at `「まだぁあああ――！」`, the first line with a `$FACE` (`JUN_01F`), and again at
    `（すまない、美子――）`. It shows in the Japanese game.
  - **When Touka speaks right after that** (`「いくら煙を撒いたところで…」`, with her standing picture and no new
    `$FACE`): whether his face goes away, as it should in the Japanese game.
  - **The name plate of `Touka/???`:** `Touka/???`, `???` or `Touka`.
  - **With `before-fix`:** whether Junnosuke's face is missing or wrong at the same lines. That would show the table
    is what the game looks faces up in.

### The Japanese game, round 1 (2026-11-27)

The patch wasn't installed: the game folder still held the original `NUKITASHI_T.WAR` and no `.BAK`, and the patch
was still in `build`. So the name plates were in Japanese, and this round shows how the unpatched game behaves:

- **Junnosuke's face showed** at `「まだぁあああ――！」` and at `（すまない、美子――）`.
- **It went away when Touka spoke right after,** though no `$FACE` came in between. So with `$FACE_AUTO,1` the game
  hides a face whose owner isn't the speaker, as `FAUTOTBL.BIN` would let it.

### Faces with translated names, round 2 (2026-11-27)

`vnt install`, from a PowerShell run as administrator, put the `with-fix` patch in and kept the original as
`NUKITASHI_T.WAR.BAK`. In a new game's prologue:

- **The game read the patch:** the name plates showed `Junnosuke` and `Touka`.
- **Faces `$FACE` sets:** Junnosuke's face showed at `「まだぁあああ――！」` and `（すまない、美子――）`, and went away when
  Touka spoke right after, as in the Japanese game. They do without the translated table too (round 3).
- **Not checked:** the faces the game picks by name (`「くうぅ……っ！？」`, round 4), and what the plate shows for
  `Touka/???`.
- **Afterwards:** `vnt uninstall`, run as administrator, put the original `NUKITASHI_T.WAR` back from the `.BAK`.

### Without the translated table, round 3 (2026-11-27)

The `before-fix` build: `【Junnosuke】` and `【Touka/???】` in the scripts, `FAUTOTBL.BIN` as the game ships it
(checked byte for byte).

- **The same as round 2:** Junnosuke's face showed at `「まだぁあああ――！」` and `（すまない、美子――）`, and went away
  when Touka spoke right after.
- **So the face that `$FACE` sets doesn't go through the table.** The 9,831 messages where another speaker's face
  is still set don't show that the game matches speakers to faces: something else hides the face there (maybe the
  change of speaker, or the drawing commands in between).
- **What the table is for is still open.** One guess fits the scripts: with `$FACE_AUTO,1` the game shows the
  speaker's face by itself when no `$FACE` set one. `「くうぅ……っ！？」` (淳之介, after `桐香`'s `「ふふっ――」`) has no
  `$FACE` before it, and the script clears the face with `$FACE` right after it, which makes sense only if one shows.
  To check: whether a face shows there in the Japanese game, and not with `before-fix`.
- **`「くうぅ……っ！？」` with `before-fix`:** no face. Then `vnt uninstall` put the original archive back, to look at
  the same line in the Japanese game.

### The Japanese game, round 4 (2026-11-27)

- **`「くうぅ……っ！？」`: Junnosuke's face shows,** with no `$FACE` before it. The game picked it by itself from the
  name, through `FAUTOTBL.BIN`, since `before-fix` (the same line as `【Junnosuke】`, the table as shipped) showed
  none. So vnt's translated table is needed.

### With the translated table, round 5 (2026-11-27)

The `with-fix` build, checked in the game folder: the same scripts as `before-fix`, and `FAUTOTBL.BIN` with
`Junnosuke`, `Touka` and `Asane`.

- **`「くうぅ……っ！？」`: Junnosuke's face shows,** as in the Japanese game. The translated table brings back the face
  the game picks by name.
- **Afterwards:** `vnt uninstall`, run as administrator, put the original `NUKITASHI_T.WAR` back.

## How tests use it

Tests read its folder from the game map ([GAMES.md](../GAMES.md), `tests/games.json`) and are skipped when it isn't on
the PC:
- **`NukitashiTests`:** the keys and the known game's steps, clean text in every script, the probe's counts, round
  trips, the menus, a patch read back through the game's steps, the system pictures (`SYS.S25`: 453 frames, 3
  of them 0×0, and one replaced), and the face table (its 14 faces and speakers, which the scripts use, and
  translated names).
- **`ShiinaRioGameTests`:** the whole pipeline, as for every Shiina Rio game: 49,095 lines in 136 scripts and 1,180
  interface pictures. A translated line, name, menu option and interface text, and an edited picture, are read back
  from the patched `NUKITASHI_T.WAR`, `NUKITASHI_S.WAR` and `NUKITASHI_D.WAR` through the game's steps. A
  translated `麻沙音` is read back from the patched `FAUTOTBL.BIN`.

## Not checked yet

- In the game: the wrap width and rows of the 1600-wide window, and the name plate's length limit. It reads our
  patch and shows English names (round 2 of "In-game tests").
- Which half of a `【A/B】` name the plate shows, and so which half to translate.
- Whether the `$TITLE` scene titles show anywhere (the save screen, the backlog).

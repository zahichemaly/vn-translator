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
  shows it, so translating it is harmless.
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

### Faces looked up by speaker name (`FAUTOTBL.BIN`)

- **What it is:** `FAUTOTBL.BIN` in `NUKITASHI_T.WAR` maps 14 speaker names (`麻沙音`, `文乃`, …) to face pictures
  (`ASANE`, `FUMINO`, …, the `*_01F.S25` files).
- **The risk:** if the engine picks the face window's picture by the name in `【】`, a translated name loses its
  face. Not checked in the game; vnt doesn't change this table.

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

None yet. `vnt install` writes into the game's folder, which its installer put in a folder Windows protects, so
it needs write access there.

## How tests use it

Tests read its folder from the game map ([GAMES.md](../GAMES.md), `tests/games.json`) and are skipped when it isn't on
the PC:
- **`NukitashiTests`:** the keys and the known game's steps, clean text in every script, the probe's counts, round
  trips, the menus, a patch read back through the game's steps, and the system pictures (`SYS.S25`: 453 frames, 3
  of them 0×0, and one replaced).
- **`ShiinaRioGameTests`:** the whole pipeline, as for every Shiina Rio game: 49,095 lines in 136 scripts and 1,180
  interface pictures. A translated line, name, menu option and interface text, and an edited picture, are read back
  from the patched `NUKITASHI_T.WAR`, `NUKITASHI_S.WAR` and `NUKITASHI_D.WAR` through the game's steps.

## Not checked yet

- Everything in the game: that it reads our patch, the wrap width and rows of the 1600-wide window, and the name
  plate's length limit.
- Which half of a `【A/B】` name the plate shows, and so which half to translate.
- Whether the `$TITLE` scene titles show anywhere (the save screen, the backlog).

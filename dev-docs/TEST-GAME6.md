# Sixth test game

The second Shiina Rio game, and the first on engine v2.50. It was tested on 2026-11-24 to see whether vnt's native
decryption (milestone 8.6, built on [the fifth game](TEST-GAME5.md)) works on another game. vnt now unpacks all
132 of its scripts: the keys come from its exe, the v2.50 steps and the decode table from vnt's list of known games
(imported from GARbro's database). Patches for v2.50 aren't supported yet. Findings come from vnt's debug build and
from probes; the game folder wasn't modified. Real-game tests run when `VNT_TEST_GAME6` points to its folder.

| | |
|---|---|
| Title | Libra of the Vampire Princess, the Steam release in English, with its X-rated patch |
| Location | `D:\VNs\Libra`, outside the repo |
| Engine | Shiina Rio v2.50 (`LIBRAeS.exe`; `RIO.INI` starts with `[Rio Shiina v2.50]`) |
| Archives | WARC 1.7 (`LIBRAES_*.WAR`) |
| Script system | `.TXT` story scripts: 65 in `LIBRAES_T.WAR`, 66 in `LIBRAES_P1.WAR` (from the X-rated patch), 1 in `LIBRAES_D.WAR`; `.SCN` in `LIBRAES_S.WAR` and `LIBRAES_S-B.WAR` |

## What vnt does with it

- **At first (8.6):**
  - **`vnt init`** recognized a Shiina Rio game from its archives and suggested the 48-column wrap.
  - **`vnt inspect`** listed all 15 archives and the scripts, then `Keys  not found in the game's executables`.
  - **`vnt unpack`** stopped at the first encrypted script (`DUMMY.TXT` in `LIBRAES_D.WAR`) and pointed to GARbro.
- **After the small fixes (2026-11-24):**
  - **`vnt inspect`** shows `Engine: Shiina Rio 2.50 (from RIO.INI)` and `Keys  found in LIBRAeS.exe`, in about a
    second.
  - **Its findings** say that 112 of the 132 `.TXT` scripts use extra steps vnt doesn't support yet: 61 in
    `P1` are changed by the 2.50 steps, and 51 in `T` need the decode table. The other 20 read: 1 in `D`, 5 in
    `P1`, 14 in `T`. These counts come from the indexes, read by the Python probe.
  - **`vnt unpack`** stops at `E-AO01_03HA_R.TXT` in `LIBRAES_P1.WAR` with a message naming the 2.49+ encryption.
- **With the list of known games (2026-11-24):**
  - **`vnt inspect`** adds `Known game  Libra of the Vampire Princess: extra steps (YuruPlusCrypt), decode table`
    and has no finding about scripts it can't read.
  - **`vnt unpack`** extracts all 132 scripts in about a second: 31,875 lines in 131 of them (`DUMMY.TXT` has
    none). Every one is byte for byte the probes' own decryption.
  - **`vnt repack`** refuses v2.49+ games until a patch is checked in the game.

## Findings

- **`RIO.INI` is in English:** `[Rio Shiina v2.50]`, not `[椎名里緒 v2.50]`. vnt only knows the Japanese name, so
  it reports "its version isn't shown". There is no `Reg=` key (a Steam game), so no registry folder to check.
- **Two `.WAR` files are DLLs:** `LIBRAeS_S2.WAR` is `CSTEAM.dll` (Steam achievements) and `LIBRAES_D2.WAR` is a
  driver for a USB accessory. Neither holds keys. vnt already skips them, since they don't start with `WARC`.
- **The exe isn't protected:** `.data` is stored plain, with no XOR. The majority vote gives a zero key.
- **Engine-wide keys:** the JPEG with its notice (33,438 bytes) and the 48×48 region PNG are byte for byte the
  same as `BR.EXE`'s, and the same as the reference tool's files for another v2.50 game.
- **Per-game keys:**
  - **The helper numbers:** 4 bytes after the PNG, as in the fifth game: `FEFE08F9 BEF022E7 07F1F8F1 0621FBF1
    E61F1317`.
  - **The image is longer in v2.50:** 46,711 bytes from the JPEG's start. That is the JPEG, the notice, its zero
    byte, then 13,272 bytes of an extra block. The block isn't marked: 18,825 more random-looking bytes follow
    before the PNG, not identified.
  - **How the length was found:** for each small encrypted entry, the image byte values that let it decrypt;
    exactly one layout agrees with all of them.
- **Why vnt's search missed them at first** (fixed, see below):
  - **The image's end:** it lies 13 KB past the notice, but vnt looks at most 4 KB past the JPEG and tries ends
    near markers first.
  - **The version:** missing, so vnt tries 2.48, 2.38 and 2.30, not 2.50.
  - **Its samples:** most fail even with the right keys, because of v2.50's extra steps (below).
- **The base keys work:** with them, vnt's own cipher (checked in C#) decrypts all 51 encrypted zlib entries
  whose stored data is under 0x400 bytes, in four archives. That includes one entry where the cipher's angle is
  exactly 0, which the Python probe can't compute but C, like .NET, handles.

## Version 2.50's extra steps

From the reference tool (Niflheim), partly confirmed here:

- **The third picture:** for encrypted entries of 0x400 bytes or more, the first 0x100 bytes are XORed again
  before unpacking. Each byte comes from a table (the raw bytes of a third picture, a PNG) at a place chosen by
  the C library's `rand()`, seeded with a per-game `Seed`.
  - **Who needs it:** 154 encrypted entries in `P1`, `T`, `D` and `S`, most of the scripts among them.
  - **Not on disk:** neither the table nor the Seed is in the exe as stored. `.text` holds only the C library's
    `rand()`. The reference tool's author notes that the code doing this is unpacked into memory when the game
    starts.
- **The Seed step:** after unpacking, files of 0x400 bytes or more have 4 bytes XORed with the Seed. In this game
  they are bytes 0x204–0x207, seen in 29 scripts; the reference tool's game has 0x200–0x203. So the place differs
  between games.
- **The decode table:** entries flagged `0x40000000` (53 of the 68 in `LIBRAES_T.WAR`) go through a 0x2000-byte
  table after unpacking. Not located.
- **A check is available:** the third-picture step changes the zlib data, so zlib's checksum can confirm a Seed and
  table together, as it confirms the base keys.

## All 132 scripts decrypted (2026-11-24)

A read of the running game's memory (at the title screen), GARbro's game database (`Formats.dat`, read by a probe)
and its source together decrypt every script to clean Shift-JIS text.

- **The base keys:** as vnt finds them in the exe; GARbro's are byte for byte the same (image 33,438 + 13,273
  bytes, region, helper numbers).
- **The 2.50 step is `YuruPlusCrypt`** in GARbro's terms (one of 16 variants its 127 Shiina Rio schemes use; 4 use
  this one):
  - **Before unpacking:** entries of 0x400 bytes or more, encrypted or not, get their first 0x100 bytes XORed
    with table bytes. The table byte is picked by a xorshift generator started from Seed+4, +3, +2, +1 (not the
    C library's `rand()` the reference tool describes for Sorcery Jokers).
  - **After unpacking:** files of 0x400 bytes or more get 4 bytes at 0x204 XORed with the Seed.
  - **Confirmed by the data:** all 159 large encrypted entries of three archives start with the same two bytes
    (`a7 49`), the zlib header XORed with the same sequence.
- **Both are in the exe file:**
  - **The Seed** (`0xB22133D9`) is 100 bytes after the key string, in a small header: `0x2001`, the unpacked size,
    `0`, the Seed, `0x0A`, the packed size.
  - **A zlib block ("YPK")** follows that header and unpacks to 5,005 bytes: code the game copies into memory at
    start (the same bytes were at `0x3150000` in the running game), with the table inside it. The table is a
    160×100 PNG of 3,266 bytes, at offset 1,320, equal to GARbro's.
- **The decode table** (entries flagged `0x40000000`, 51 scripts in `LIBRAES_T.WAR`): 8 KB, XORed into bytes
  0x200–0x2FF after unpacking, word by word, with a CRC of the first 0x100 bytes (MSB first, `0x04C11DB7`).
  - **GARbro has none for Libra,** so GARbro alone leaves 256 bytes of each of these scripts damaged.
  - **The scripts settle it:** they only reach 382 of the table's words. A zero word fits 314 of those, so the
    table is mostly zeros, and the rest pin down which table it is.
  - **It is shared:** GARbro's table for 49 games (Bloody Rondo among them) fits all 382, and decodes all 51
    scripts. Another table serves 36 older games, and about 20 games have their own.
  - **Not on disk:** it isn't in the exe file and wasn't in memory at the title screen. It is engine code built at
    run time: a small loader that calls `GetCurrentProcess` and `FlushInstructionCache` and copies bytes in a loop.
- **Where things weren't:** no 8 KB window of the memory copy, at any 4-byte offset (108 million tried in 12 s
  with a C# probe), fits the decode table.

## What this means for vnt

- **Small fixes (done 2026-11-24):**
  - **`RIO.INI`:** `[Rio Shiina …]` is read like `[椎名里緒 …]`.
  - **The search reaches the PNG:** it no longer stops 4 KB past the JPEG.
  - **How the image's length is chosen:** each sample gets the set of picture bytes that let it decrypt (256
    tries), then every length is checked against all the sets at once.
  - **Samples from every archive:** `LIBRAES_D.WAR`, opened first, has few small encrypted entries.
  - **More samples while lengths tie:** one entry tells little, because its picture byte only goes through
    `Spread`, whose result mostly depends on the byte's size, and part of it is then hidden by an OR. In a unit
    test, 30 samples left a wrong length among 13,000. vnt adds samples, up to 256, while more than one length
    fits.
  - **From 2.49, entries the extra steps change are refused:** encrypted data of 0x400 bytes or more, and zlib
    files that unpack to 0x400 bytes or more. vnt never returns them with bytes wrong.
- **The list of known games (done 2026-11-24, by choice):**
  - **What it is:** `src/Vnt.ShiinaRio/Warc/KnownSchemes.json`, built into `vnt.exe`, written by
    `.claude/skills/new-game-bringup/scripts/garbro_schemes.py` from GARbro's database. It holds 126 games: 35
    with extra steps, 24 distinct tables (273 KB). The pictures and regions vnt finds in executables are left out.
  - **Matching a game:** by the helper numbers found in its exe (from 2.36), or by the exe's name as GARbro
    gives it.
  - **vnt's own findings** are added on top. Libra's decode table is the shared one, which GARbro lacks.
  - **Variants vnt has code for:** 14 of the 35 games: the xorshift ones (`ShojoMamaCrypt`, `YuruPlusCrypt`,
    `TestamentCrypt`), `MakiFesCrypt` (the C library's `rand()`), and `KeyAdlerCrypt` (an Adler-32). Only
    `YuruPlusCrypt` is checked on a real game. The other 11 variants are custom code; their games' affected
    entries are refused, naming the variant.
  - **Every entry gets the first step,** encrypted or not, as in GARbro's reader; only compressed entries get the
    second.
- **Could come from the exe instead:** this game's Seed and picture are in its exe (see above), so for games like
  it the list isn't needed. The decode table and the variant's code are not.
- **Patches (not yet):** GARbro applies both steps to every entry of 0x400 bytes or more, encrypted or not. If the
  game does the same, a patch's entries must have them applied in reverse, or stay under 0x400 bytes. `repack`
  refuses 2.49+ games until that's checked in the game.
- **Two script archives:** `T` and `P1` both hold story scripts, so a patch would replace two archives, as 8.5
  needs for the choices.

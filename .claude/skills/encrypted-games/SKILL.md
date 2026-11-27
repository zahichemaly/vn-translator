---
name: encrypted-games
description: Working with KiriKiri games whose XP3 archives are encrypted - cxdec keys vnt works out itself (CxdecKeySearch, unpack --decrypt), recognising other encryption, checking files extracted by another tool against the archive index, unpack --from-folder, the patch key vnt learns (Xp3PatchKey), and diagnosing a game that rejects our patch ("invalid psb file"). Use when vnt inspect reports checksum failures or cxdec, unpack fails on checksums or can't work out keys, a patch crashes the game, or when changing Cxdec, CxdecKeySearch, Xp3PatchKey, Xp3Writer encryption or LearnPatchEncryptionAsync.
---

# Encrypted KiriKiri games

Two worked examples, both per-game "cxdec" encryption in `plugin/<game>.tpm`:
- **SINCLIENT (dev-docs/games/sinclient.md):** vnt works out its keys from the plugin and decrypts it itself.
- **Nikuniku (dev-docs/games/nikuniku.md):** its plugin hides the real control block (it builds it while the game
  runs), so the keys come from GARbro's database, which vnt carries for the 63 such games.

## cxdec: keys vnt works out

**Try this first** when `vnt inspect` shows `Encryption  cxdec in plugin\<game>.tpm`.

- **The cipher** (`src/Vnt.KiriKiri/Xp3/Cxdec.cs`): GARbro's CxEncryption, ported (`THIRD-PARTY-NOTICES.md`). A
  game's settings: the plugin's 4 KB control block (the 4 KB starting with " Encryption control block" on a 4-byte
  boundary), a mask and offset (a file's second key starts at `(hash & mask) + offset`), and three orders that map
  the program generator's choices to instructions.
- **The search** (`CxdecKeySearch.cs`), with no list of games:
  - **Observations:** files of 128 bytes or less lie before the switch point, so one XOR byte gives their Adler-32.
  - **Orders:** searched, choosing each slot when a program first needs it; the observations prune.
  - **Mask and offset:** each medium file's switch point gives its Adler-32; all fit `(hash & mask) + offset`.
  - **Check:** 300 files spread over all sizes must decrypt to their checksums.
- **Hidden blocks** (`CxdecKnownBlocks.cs`, `KnownCxdecBlocks.json`): the 63 plain CxEncryption games GARbro stores
  a block for, imported by `scripts/garbro_cxdec.py --export` (regenerate, never edit). Tried before the search: a
  dozen small files each, games named for the folder's executables first, then the 300-file check. The saved keys
  keep the plugin's own block, which ties them to the game.
- **In the CLI:** `vnt unpack` asks first (`--decrypt` answers yes; without a terminal it's required). The keys go
  to `<project>/keys/xp3-cxdec.key`, which `inspect`, word wrap and `repack` use.
- **The patch:** each file is encrypted with the keys for its own Adler-32, so the game reads it like its own
  archives. No donor and no size limit.
- **When neither finds keys:**
  - **A changed cxdec:** GARbro has a dozen variants (Senren, Nana, Cabbage, …) with another random generator or
    extra steps. They need their own code.
  - **A hidden block GARbro doesn't have,** or a newer database that has it: re-export the list with a newer
    `Formats.dat`. Nikuniku showed the pattern: the warning text is there, the 4 KB after it isn't the block, and the
    plugin's `.decc` section is encrypted (entropy above 7).
  - **To tell which:** look the game up in GARbro's database, then run vnt's search with and without its block:

    ```
    python -I -X utf8 .claude/skills/encrypted-games/scripts/garbro_cxdec.py "%LOCALAPPDATA%\mørkt\GARbro\Formats.dat" <exe name>
    python -I -X utf8 .claude/skills/encrypted-games/scripts/garbro_cxdec.py "<Formats.dat>" --dump "<title>" <scratch>\scheme.json
    dotnet run .claude/skills/encrypted-games/scripts/cxdec_search.cs -- "<game>" [<scratch>\scheme.json]
    ```

    Keys only with GARbro's block: vnt reads the wrong block (Nikuniku). No keys either way: a changed cxdec, which
    needs its own code.
- **Tests:** `CxdecTests` (made-up games, known answers from the first probe's own port, hidden blocks),
  `SinclientTests` (the search from scratch, every file's checksum), `NikunikuTests` (the keys from GARbro's database
  and every file's checksum; the search giving up with the plugin's block).

## Other encryption, and cxdec vnt can't solve

## How it works

**What the game does:**
- **The index is plain:** file names, sizes, and each file's Adler-32 of the *decrypted* data.
- **The contents are encrypted:** the game decrypts each file after decompressing it.
- **What the decryption sees:** KiriKiri 2's extraction filter is given only the file's hash (its Adler-32
  field) and the position in the file.
  - **Same hash, same key stream:** any two files with the same hash get the same key stream.
  - **Our patch too:** the game decrypts every archive it loads. An unencrypted patch therefore reads as
    garbage, and the game reports "s101.txt.scn: invalid psb file" from `start.ks`.

**What vnt does when it can't work out the keys:**
- **Extraction:** the files come from another tool through `vnt unpack --from-folder`.
- **Learning the key:**
  - **Donor:** at `unpack --from-folder`, vnt picks the largest extracted original (same name, size and Adler-32
    as its archive entry).
  - **Key stream:** the donor's encrypted bytes XOR its plain bytes.
  - **Saved:** with the donor's hash, in `<project>/keys/xp3-patch.key`.
- **Writing the patch:** `repack` XORs every file with that key stream and stores the donor's hash. The game's
  decryption turns the files back into plain ones.
- **Limit:** the donor must be at least as large as the largest patched file.

**Code:**
- `src/Vnt.KiriKiri/Xp3/Xp3PatchKey.cs`: learning, saving, loading and applying the key.
- `Xp3Writer.cs`: the `key` overload.
- `Xp3Reader.ExtractUncheckedAsync`: reads encrypted bytes without the checksum check.
- `KiriKiriEngine.LearnPatchEncryptionAsync`.
- `Unpacker.cs`: calls it after a `--from-folder` unpack.
- **Tests:** `Xp3PatchKeyTests` (a toy cxdec-shaped cipher), `NikunikuTests.PatchKey_ComesFromTheLargestExtractedOriginal`
  and `KiriKiriGameTests.Nikuniku_FromExtractedFiles_PatchDecryptsTheWayTheGameDoes`; both decrypt the files they need
  into a temporary folder, as another tool would. A game vnt can't decrypt gets `fromFolder` in the game map
  (`tests/games.json`), the extracted folder, which the per-engine pipeline tests unpack from; none has one now.

## Steps

1. **Recognise it:**
   - **Signs:** `vnt inspect` says most sampled files failed their checksums, or `vnt unpack` stops on a
     checksum or can't work out cxdec keys.
   - **Hashed file names** (no readable paths in the index) are a different problem: the folder layout must
     come from the extraction tool.
2. **Get the files:** extracted by another tool (GARbro, KrkrExtract, KrkrDump, or `version.dll`'s dump mode),
   laid out by their archive paths.
3. **Check them against the archive** before trusting them:

   ```
   python -I .claude/skills/encrypted-games/scripts/xp3_check.py "<game>\data.xp3" "<extracted folder>"
   ```

   | Check | Good result |
   |---|---|
   | checksum sample | "encrypted" |
   | per-folder counts | the game's folders say "matches" |
   | script files without a matching extracted copy | 0 |
   | cxdec pattern | every file fits |
   | largest originals | candidates of several MB |

   **What the other counts mean:**
   - **"not in the archive":** usually leftovers of other tools, such as translated copies.
   - **"DIFFERS":** modified files. Don't use them.
4. **Unpack:** `vnt unpack --from-folder "<extracted folder>"`.
   - **Success:** it prints "The game's archives are encrypted, so 'vnt repack' will encrypt the patch to
     match, using the key of …".
   - **A warning that no extracted file matches:** extract the originals again.
   - **Detected at the same time:** word-wrap settings, from the extracted `Config.tjs` and fonts.
5. **Confirm in the game:**
   - **Build it:** `vnt repack --wrap-test` or `vnt repack --test` (its output names the key), then `vnt install`.
   - **What to do:** start a new game. The ruler and sample should show.
   - **Clean up:** `vnt uninstall` afterwards, with the game closed.

## When it doesn't work

- **The cxdec pattern doesn't fit:**
  - **What it means:** the scheme may still depend only on the hash and position, in which case the donor
    method works anyway. Confirm in the game.
  - **If it depends on anything else** (the file name, or krkrz's different filter interface): fall back to
    `version.dll`.
- **"invalid psb file" with the encrypted patch:** check, in order:
  1. The entry's Adler-32 in `build/patch.xp3` equals the donor's hash.
  2. The patched file is smaller than the donor.
  3. Decrypting the entry with the donor's key stream gives a PSB that starts with `PSB`.
     `KiriKiriGameTests.Nikuniku_FromExtractedFiles_PatchDecryptsTheWayTheGameDoes` shows how.
- **Fallback:** KirikiriTools' `version.dll`.
  - **How it works:** it skips the game's decryption for files whose Adler-32 is 0, which is how vnt writes
    unencrypted patches.
  - **Setting it up:** the user downloads it and puts it next to the game's executable; `vnt install` doesn't
    copy it yet.
- **Later work:** how a plugin like Nikuniku's builds its hidden block, and GARbro's changed cxdecs, would let vnt
  decrypt more games itself (PLAN.md, "Unsupported encryption").

---
name: encrypted-games
description: Working with KiriKiri games whose XP3 archives are encrypted - recognising it, checking files extracted by another tool against the archive index, unpack --from-folder, the patch key vnt learns (Xp3PatchKey), and diagnosing a game that rejects our patch ("invalid psb file"). Use when vnt inspect reports checksum failures, unpack fails on checksums, a patch crashes the game, or when changing Xp3PatchKey, Xp3Writer encryption or LearnPatchEncryptionAsync.
---

# Encrypted KiriKiri games

Nikuniku (dev-docs/games/nikuniku.md) is the worked example: per-game "cxdec" encryption in
`plugin/<game>.tpm`.

## How it works

**What the game does:**
- **The index is plain:** file names, sizes, and each file's Adler-32 of the *decrypted* data.
- **The contents are encrypted:** the game decrypts each file after decompressing it.
- **What the decryption sees:** KiriKiri 2's extraction filter is given only the file's hash (its Adler-32
  field) and the position in the file.
  - **Same hash, same key stream:** any two files with the same hash get the same key stream.
  - **Our patch too:** the game decrypts every archive it loads. An unencrypted patch therefore reads as
    garbage, and the game reports "s101.txt.scn: invalid psb file" from `start.ks`.

**What vnt does:**
- **Extraction:** vnt can't decrypt yet. The files come from another tool through `vnt unpack --from-folder`.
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
- **Tests:** `Xp3PatchKeyTests` (a toy cxdec-shaped cipher), and `NikunikuTests.PatchKey_ComesFromTheLargestExtractedOriginal`.
  An encrypted game's entry in the game map (`tests/games.json`) has `fromFolder`, the extracted folder, which the
  per-engine pipeline tests (`KiriKiriGameTests`) unpack from; they decrypt the patch with the project's key.

## Steps

1. **Recognise it:**
   - **Signs:** `vnt inspect` says most sampled files failed their checksums, or `vnt unpack` stops on a
     checksum.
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
   - **Build it:** `vnt repack --wrap-test` (its output names the key), then `vnt install`.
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
- **Later work:** a per-game decryption class (PLAN.md, "Unsupported encryption") would let vnt extract without
  other tools. Recover the cxdec parameters from the `.tpm` only when that's asked for.

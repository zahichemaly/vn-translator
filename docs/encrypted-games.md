---
title: Encrypted games
parent: Guides
nav_order: 4
---

# Encrypted games

Many commercial KiriKiri games encrypt their archives. For the most common kind, cxdec, vnt can work out the keys
from the game's own files and decrypt the archives itself. For the others, it works with files extracted by
another tool. Either way it builds a patch the game accepts. Shiina Rio games encrypt the files in theirs, and vnt
usually decrypts those itself: see [their own section](#shiina-rio-games) below.

## Is the game encrypted?

Run `vnt inspect`. It checks a sample of files against their checksums:

- **"The archives aren't encrypted"**: nothing special to do; use `vnt unpack` as usual.
- **"… encrypted with cxdec"**: see [Games encrypted with cxdec](#games-encrypted-with-cxdec).
- **Many files failing their checksums** otherwise means the archives are encrypted in another way. `vnt unpack`
  would stop with a message that a file can't be decompressed or fails its checksum: see
  [Other encrypted games](#other-encrypted-games).

## Games encrypted with cxdec

`vnt inspect` names the game's encryption plugin:

```
Game folder:
  Executable  SINCLIENT.exe (KiriKiri 2)
  Plugin      plugin\SINCLIENT.tpm (240 KB)
  Encryption  cxdec in plugin\SINCLIENT.tpm
```

`vnt unpack` then asks before it works out the keys:

```
The game's archives are encrypted with cxdec, by plugin\SINCLIENT.tpm. vnt can try to work out the keys from the game's own files. It usually takes under a minute, is done once for this project, and changes nothing in the game folder.
Work out the keys now? [Y/n]: y
Working out the keys...
Found the keys in 9 s and checked them on 300 files. They're saved in the project (keys\xp3-cxdec.key).
```

- **How it works:** the plugin holds a table the keys are made from, and the archives record a checksum of every
  file's decrypted contents, which tells vnt whether a guess is right. Nothing is sent anywhere.
- **Plugins that hide the table:** some games build it only while they run. For 63 of them, vnt carries the
  table and keys from the game database of [GARbro](https://github.com/morkt/GARbro) (MIT license), and uses them
  when they fit the game's files:

  ```
  Found the keys in GARbro's database (Shiniyuku Kimi, Yakata ni Mebuku Zouo) and checked them on 291 files. They're saved in the project (keys\xp3-cxdec.key).
  ```
- **Once per project:** the keys are kept in the project, so later commands read the archives right away. `vnt
  inspect` uses them too.
- **Word wrap** is detected at this first unpack, since `vnt init` couldn't read the game's settings yet.
- **The patch:** `vnt repack` encrypts it with the same keys, like the game's own archives, so the game needs no
  `version.dll`:

  ```
  Built C:\Tools\vnt\projects\SomeVN\build\patch.xp3 (encrypted to match the game's archives, with the cxdec keys of plugin\SINCLIENT.tpm)
  ```

- **Answering no:** nothing is unpacked; extract the files with another tool instead (below).
- **Without a terminal** (a script, or input from a file): `vnt unpack` can't ask, so it stops. Add `--decrypt` to
  answer yes in advance:

  ```powershell
  vnt unpack --decrypt
  ```

- **If the keys can't be found:** some games change cxdec, or hide its table and aren't in GARbro's database. vnt
  then says so, and the steps below still work:

  ```
  error: vnt couldn't work out the keys of plugin\SomeVN.tpm: the game may use a changed version of cxdec. Extract the game's files with another tool (such as GARbro or KrkrExtract) and use 'vnt unpack --from-folder'.
  ```

## Other encrypted games

### 1. Extract the files with another tool

Use a tool that supports the game's encryption, for example:

- **GARbro,** which knows many games' encryption.
- **KrkrExtract** or **KrkrDump,** which take the files from the running game, already decrypted.

Extract the game's files into an empty folder. The folder should hold only the game's own files: copies made by
other tools (for example converted images or text) can be mistaken for the originals.

### 2. Unpack from that folder

```powershell
vnt unpack --from-folder "D:\Extracted\SomeVN"
```

vnt reads the scripts from the folder instead of the archives, then compares the extracted files with the
game's archives:

```
The game's archives are encrypted, so 'vnt repack' will encrypt the patch to match, using the key of scn/s101.txt.scn (1,234,567 bytes). The game then needs no version.dll.
```

That's all: translate, import and repack as usual. `vnt repack` says when the patch is encrypted:

```
Built C:\Tools\vnt\projects\SomeVN\build\patch.xp3 (encrypted to match the game's archives, with the key of scn/s101.txt.scn)
```

Word wrap is detected from the extracted files too, if `vnt init` couldn't read the archives.

### If the patch can't be encrypted

```
warning: The game's archives look encrypted, but none of the extracted files matches its original in the archives, so the patch can't be encrypted to match. The game will probably need KirikiriTools' version.dll to load it.
```

- **Why:** vnt needs at least one extracted file that is exactly the game's original, and at least as large as
  the largest script it patches.
- **Try first:** extract again with another tool, or extract every file, not just the scripts, and unpack again.
- **Otherwise:** KirikiriTools' `version.dll`, placed in the game folder, makes many games load unencrypted
  patches.

## If the game crashes or says "invalid psb file"

The game is reading the patch with its own decryption, which scrambles it. Check that `vnt unpack` (or
`vnt unpack --from-folder`) reported that the patch will be encrypted, then run `vnt repack` and `vnt install`
again.

## Shiina Rio games

Shiina Rio games (`.WAR` archives) encrypt most files with keys of their own, the story's `.TXT` scripts
included. The keys are inside the game's program (such as `BR.EXE`): vnt finds them there, checks them by
decrypting some of the files, and then reads the scripts itself.

- **`vnt inspect`** says how many scripts are encrypted, and whether the keys were found:

  ```
  .TXT story scripts   88 in BR_T.WAR (80 encrypted)
  Keys                 found in BR.EXE
  ```

- **`vnt unpack`** then works as for any other game.
- **The patch** stores the translated scripts unencrypted, which these games read, so nothing more is needed:
  translate, import, repack and install as usual.

### If the keys aren't found

`inspect` shows `Keys  not found in the game's executables`, and `vnt unpack` stops at the first encrypted
script:

```
error: AR001.TXT in BR_T.WAR is encrypted, and vnt didn't find the game's keys in its executable. Extract the game's files with GARbro and use 'vnt unpack --from-folder'.
```

- **The game's program** has to be in the game folder, next to the `.WAR` archives.
- **Some games** keep their keys in another way, or add an encryption step vnt doesn't support. For those, use
  another tool, as below.

### Version 2.49 and later

These versions of the engine (`inspect` shows it, such as `Engine: Shiina Rio 2.50`) add encryption steps that
differ from game to game, and some files also need a decode table. Neither is in the game's program, so vnt
carries both for the games it knows: about 130, taken from the game database of
[GARbro](https://github.com/morkt/GARbro) (MIT license). You don't need GARbro for this.

- **A known game:** `inspect` names it, and `vnt unpack` works as usual:

  ```
  Keys                 found in LIBRAeS.exe
  Known game           Libra of the Vampire Princess: extra steps (YuruPlusCrypt), decode table
  ```

- **A known game with steps vnt can't undo yet:** a few games use their own code for these steps. `inspect` says
  `not supported yet`, and `vnt unpack` stops at the first script they change.
- **A game vnt doesn't know:** the findings say how many scripts it can't read, and `vnt unpack` stops at the
  first:

  ```
  error: SCRIPT.TXT in GAME_T.WAR uses the extra encryption of Shiina Rio 2.49 and later, and vnt doesn't know this game's. Extract the game's files with GARbro and use 'vnt unpack --from-folder'.
  ```

  Extract the scripts with GARbro, as below.

**Patches** for known games work as usual: these games apply their extra steps to a patch's files too, so `vnt
repack` builds the patch with the steps already undone. For a game vnt doesn't know, or one whose steps it can't
undo, `repack` stops and says so.

### Extract the scripts with GARbro

GARbro knows the keys of many Shiina Rio games. Open the archive that holds the `.TXT` scripts (`inspect` names
it) and extract its files into an empty folder. Then:

```powershell
vnt unpack --from-folder "D:\Extracted\SomeVN"
```

```
Found 32,709 lines in 80 scripts.
The 88 extracted scripts match the game's archive index; the patch stores them unencrypted, which the game reads.
```

- **The check:** vnt compares each extracted script with the archive's list of files, by name and size. A
  warning names any that don't match: they may come from another version of the game.
- **Not GARbro?** Any tool works if it gives the game's original files.

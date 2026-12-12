---
title: inspect
parent: Commands
nav_order: 2
---

# vnt inspect

Checks the game and reports what vnt found, without changing anything.

```
vnt inspect
```

## What it reports

It starts with the game folder and the engine, as precisely as the game shows it:

```
Game:   D:\Games\SomeVN
Engine: KiriKiri Z (SomeVN.exe)
```

The version (KiriKiri 2 or KiriKiri Z) comes from the game's executable. Without a recognized executable, the
line names the engine only, as recognized from the game's archives. Then:

- **Executables and plugins** in the game folder.
- **Encryption plugin:** for a game encrypted with cxdec, the plugin that does it, and whether the project already
  has the keys `vnt unpack` worked out. With them, `inspect` reads the archives decrypted.
- **Archives,** in the order the game loads them, and how each one is laid out.
- **Encryption:** vnt checks a sample of files against their checksums. Files that fail mean the archives are
  encrypted.
- **Script types:** how many scripts of each kind (`.scn`, `.ks`, `.tjs`, …) and which ones hold the story.
- **Patch loading:** how the game loads patch archives, and any game files a patch can't replace.
- **The patch name** vnt will use, such as `patch.xp3`, or `patch2.xp3` when the game already has a
  `patch.xp3`.

The report ends with its findings in plain words. For example:

```
Findings:
  - 1 file at the root of data.xp3 (startup.tjs) can't be replaced by a patch: the game finds them before it searches patch archives.
  - The archives aren't encrypted: all 25 sampled files passed their checksums.
  - Found 135 .ks scripts: the story text is in these.
  - system/Initialize.tjs loads patch.xp3 and numbered patches (patch2.xp3, patch3.xp3, ...), so the game should pick up our patch.
  - Our patch will be named patch.xp3.
```

## Games encrypted with cxdec

```
Game folder:
  Executable  SINCLIENT.exe (KiriKiri 2)
  Plugin      plugin\SINCLIENT.tpm (240 KB)
  Encryption  cxdec in plugin\SINCLIENT.tpm

Findings:
  - 52 of 52 sampled files failed their checksums: the archives are encrypted with cxdec, by plugin\SINCLIENT.tpm. 'vnt unpack' can try to work out the keys from the game's own files (it asks first); if that fails, extract the files with another tool and use 'vnt unpack --from-folder'.
```

After `vnt unpack` has worked out the keys, the line reads `cxdec in plugin\SINCLIENT.tpm; the project has its
keys`, and the scripts and patch loading are reported from the decrypted files. See
[Encrypted games](../encrypted-games.md#games-encrypted-with-cxdec).

## Shiina Rio games

The report reads `RIO.INI` and the lists of files in the game's `.WAR` archives:

```
Engine: Shiina Rio 2.48 (from RIO.INI)

Game folder:
  RIO.INI       [椎名里緒 v2.48]
  Registry key  HKEY_CURRENT_USER\software\Maker\SomeVN
  Installed in  D:\Games\SomeVN (this folder)

Archives:
  BR_T.WAR   WARC 1.7, 92 files (84 encrypted), 11 leftover rows: 88 .txt, 4 .bin

Scripts:
  .TXT story scripts   88 in BR_T.WAR (80 encrypted)
  .SCN system scripts  6 in BR_S.WAR (6 encrypted)
  Keys                 found in BR.EXE
```

- **Installed in:** the folder the game's installer registered. The game reads its files from there, so when it
  says "another folder", the findings show the `vnt config game` command that switches to it.
- **Encrypted files:** most are encrypted with the game's own keys.
- **Keys:** where vnt found those keys, checked by decrypting some of the scripts. When they aren't found, the
  findings say to extract the scripts with GARbro (see
  [Encrypted games](../encrypted-games.md#shiina-rio-games)).
- **Known game:** for games in vnt's list (engine 2.49 and later, or with a decode table), its name and what the
  list adds. The findings count any scripts vnt still can't read (see
  [Encrypted games](../encrypted-games.md#version-249-and-later)).
- **Leftover rows:** entries the archive's list still names but that aren't files any more; vnt skips them.
- **While a patch is installed,** the original archive is read from its `.BAK`, and the archive is listed as
  `BR_T.WAR (original: BR_T.WAR.BAK)`.

## SystemNNN games

These games keep their scripts and settings as loose files, so the report reads the `spt` and `init2` folders:

```
Engine: SystemNNN (bloodv7.exe)

Game:
  Program    bloodv7.exe
  Settings   init2 (.fxf files, scrambled)
  Text mode  full-width cells (codeByte 2, the default)

Scripts:
  Scripts   40 in spt, 28 with text
  Messages  38,285, with 218 speaker names
  Choices   96 options and questions

Message window (init2/printmessage.fxf):
  Font size       22
  Letter spacing  1
  Rows            5
  Name            at most 8 characters

Pictures:
  Picture packs  6 in dwq (.gtb and .gpk), with 2,086 pictures
  Kinds          788 JPEG, 604 JPEG with a mask, 265 PNG, 231 BMP, 176 packed BMP with a mask, 22 BMP with a mask
  Interface      368 pictures in bg0, ev0, sys0, ta0; 368 to edit
```

- **Text mode:** in the default mode the game draws every character in a full-width cell, so English looks spread
  out. The findings say that the patch switches the game to single-byte mode (`codeByte 1`), which draws narrow
  English letters, but shows any Japanese left untranslated as garbage.
- **Choices:** the options, and the question some choices show above them.
- **Pictures:** the packs in `dwq` and the kinds of pictures they hold. The interface is every picture of the
  system pack (`sys0`) and those the interface names in the others. vnt offers them all: the ones stored as PNG or
  JPEG as they are, and the BMPs and the ones stored with a mask as PNG, a mask as their transparency. The findings
  say how many have a mask and how many are BMPs. See [Menus and interface](../interface.md#systemnnn-pictures).
- **While a patch is installed,** each replaced file is read from its `.BAK`.

## When to run it

- **Before `unpack`,** to know what to expect.
- **When `unpack` finds no text,** to see which script types the game uses.
- **If the archives are encrypted,** follow [Encrypted games](../encrypted-games.md).

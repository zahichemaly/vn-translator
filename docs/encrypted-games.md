---
title: Encrypted games
nav_order: 6
---

# Encrypted games

Many commercial KiriKiri games encrypt their archives. vnt can't decrypt them itself, but it can work with files
extracted by another tool, and it builds a patch the game accepts.

## Is the game encrypted?

Run `vnt inspect`. It checks a sample of files against their checksums:

- **"The archives aren't encrypted"**: nothing special to do; use `vnt unpack` as usual.
- **Many files failing their checksums** means the archives are encrypted. `vnt unpack` would stop with a message
  that a file can't be decompressed or fails its checksum.

## 1. Extract the files with another tool

Use a tool that supports the game's encryption, for example:

- **GARbro,** which knows many games' encryption.
- **KrkrExtract** or **KrkrDump,** which take the files from the running game, already decrypted.

Extract the game's files into an empty folder. The folder should hold only the game's own files: copies made by
other tools (for example converted images or text) can be mistaken for the originals.

## 2. Unpack from that folder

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

## If the patch can't be encrypted

```
warning: The game's archives look encrypted, but none of the extracted files matches its original in the archives, so the patch can't be encrypted to match. The game will probably need KirikiriTools' version.dll to load it.
```

- **Why:** vnt needs at least one extracted file that is exactly the game's original, and at least as large as
  the largest script it patches.
- **Try first:** extract again with another tool, or extract every file, not just the scripts, and unpack again.
- **Otherwise:** KirikiriTools' `version.dll`, placed in the game folder, makes many games load unencrypted
  patches.

## If the game crashes or says "invalid psb file"

The game is reading the patch with its own decryption, which scrambles it. Check that
`vnt unpack --from-folder` reported that the patch will be encrypted, then run `vnt repack` and `vnt install`
again.

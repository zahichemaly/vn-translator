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

## When to run it

- **Before `unpack`,** to know what to expect.
- **When `unpack` finds no text,** to see which script types the game uses.
- **If the archives are encrypted,** follow [Encrypted games](../encrypted-games.md).

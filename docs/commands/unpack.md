---
title: unpack
parent: Commands
nav_order: 3
---

# vnt unpack

Extracts the game's scripts and interface pictures, and reads their text into the project.

```
vnt unpack [--from-folder <dir>] [--all] [--decrypt]
```

| Option | Meaning |
|---|---|
| `--from-folder <dir>` | Use files extracted by another tool instead of reading the game's archives. Needed for encrypted KiriKiri games whose keys vnt can't work out |
| `--all` | Extract every file from the archives, not just scripts and interface pictures |
| `--decrypt` | For archives encrypted with cxdec: work out their keys without asking first (for scripts, or input that isn't a terminal) |

## What it does

1. **Reads the game's archives** in the order the game loads them. When two archives hold a file with the same
   name, the later one wins, as in the game. vnt's own installed patch is never read back in.
2. **Extracts the scripts** into the project's `raw` folder. These copies are never changed.
3. **Reads every line of text** with its speaker, ready for `vnt export`. That includes the interface text: in
   KiriKiri games the menu bar, captions and message boxes of the `.tjs` scripts, in Shiina Rio games the menu
   bar, message boxes and choice label of the `.SCN` system scripts.
4. **Extracts the interface pictures** (title screen, buttons, dialogs) for editing. Story art isn't extracted.
   Pictures in a game's own formats are converted to PNG and kept in `store\originals`: one per piece of a Shiina
   Rio `.S25` file, one per layer of a KiriKiri `.pimg` menu. The pictures of a SystemNNN pack are taken out as the
   PNG and JPEG files it holds, and its BMPs and pictures with a mask as PNG, one each. See
   [Menus and interface](../interface.md).
5. **Keeps your translations:** if you unpack again (for example after a game update), translations you already
   imported stay with every line whose text didn't change, and edited pictures stay while the game's original is
   the same.

If anything goes wrong along the way, the project keeps its previous text: the new copy only replaces the old
one when everything worked.

**Shiina Rio games** encrypt their scripts with keys kept in the game's program. vnt finds them there and
decrypts the scripts itself; if it can't, it says to use `--from-folder` (see
[Encrypted games](../encrypted-games.md#shiina-rio-games)).

**KiriKiri games encrypted with cxdec:** the first `unpack` says so and asks whether to work out the keys from the
game's own files (or, for 63 games whose plugin hides them, take them from GARbro's database). It usually takes under
a minute, and the keys are kept in the project, so it's asked only once:

```
The game's archives are encrypted with cxdec, by plugin\SINCLIENT.tpm. vnt can try to work out the keys from the game's own files. It usually takes under a minute, is done once for this project, and changes nothing in the game folder.
Work out the keys now? [Y/n]: y
Working out the keys...
Found the keys in 9 s and checked them on 300 files. They're saved in the project (keys\xp3-cxdec.key).
```

- **No:** nothing is unpacked; use `--from-folder` with files another tool extracted instead.
- **Without a terminal,** `unpack` stops unless you add `--decrypt`.
- **The patch** is encrypted with the same keys, and word wrap is detected now if `init` couldn't read the game.
  See [Encrypted games](../encrypted-games.md#games-encrypted-with-cxdec).

## Example

```powershell
vnt unpack
```

```
Project: SomeVN
Extracted 757 files from 5 archives into C:\Tools\vnt\projects\SomeVN\raw
Found 50,850 lines in 154 scripts.
Left out 13 interface lines that the game also uses to look things up: translating them would break those lookups.
Found 337 interface images to edit; 'vnt export' copies them for editing.
Next: vnt export
```

- **Left out … interface lines:** the game finds something by that Japanese text, such as the picture for each
  question, so translating it would break the game's lookup. See [Menus and interface](../interface.md).

When you unpack again after importing translations, it also says how many it kept:

```
Kept 1,200 imported translations.
Kept 3 imported images.
```

## --from-folder

For games whose archives vnt can't read, extract the files with another tool first, then:

```powershell
vnt unpack --from-folder "D:\Extracted\SomeVN"
```

- **The folder** should hold only the game's own files. When two files have the same name, only the first one
  is used, with a warning.
- **Encrypted games:** vnt compares the extracted files with the game's archives and, if it can, learns how to
  encrypt the patch so the game accepts it. It tells you whether that worked.
- **Shiina Rio games,** when vnt can't find their keys: vnt checks each extracted script against the archive's
  list of files, by name and size, and warns about any that don't match. The patch needs nothing else from them.
- **Word wrap:** if `init` couldn't detect it, it's detected now from the extracted files.

The full procedure: [Encrypted games](../encrypted-games.md).

## When it finds no text

```
warning: None of the game's files is a script vnt can read, so there's no text to translate. Run 'vnt inspect' to see which script types the game uses.
Found 0 lines in 0 scripts.
```

The game keeps its text in a kind of file vnt doesn't read yet, or the archives are encrypted. Run
`vnt inspect` to see which.

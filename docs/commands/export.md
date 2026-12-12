---
title: export
parent: Commands
nav_order: 4
---

# vnt export

Writes the files to translate into the project's `translation` folder.

```
vnt export
```

## What it writes

- **One JSON file per script,** at the script's path: the lines of `scenario/ch01.ks` go to
  `translation/scenario/ch01.ks.json`.
- **`names.json`:** every speaker name, most frequent first, to translate once.
- **`images`:** a copy of each interface picture to edit, at its path in the game; for a Shiina Rio `.S25` file,
  a folder of that name with one PNG per piece, for a KiriKiri `.pimg` menu, one with a PNG per layer, in
  folders named after its groups, and for a SystemNNN pack, one with its pictures, such as `dwq\sys0.gpk`. See
  [Menus and interface](../interface.md#interface-pictures).

The format of these files: [Translation files](../translation-files.md).

## Example

```powershell
vnt export
```

```
Project: SomeVN
Wrote 154 translation files to C:\Tools\vnt\projects\SomeVN\translation (50,850 lines, 0 translated).
Speaker names: 0 of 42 translated in names.json.
Interface images: 0 of 337 edited in C:\Tools\vnt\projects\SomeVN\translation\images. Edit the ones with Japanese text, keeping each picture's name, size and format.
Next: translate the files, then run vnt import
```

## It never loses your work

You can run `export` again at any time, for example after unpacking a game update:

- **Existing translations stay.** A line keeps the translation in its file as long as its Japanese is the same.
- **Imported translations fill in** lines whose file entry is missing.
- **Changed lines:** if a line's Japanese changed or the line disappeared, its old translation moves to the
  file's `"removed"` list, so you can reuse it.

  ```
  3 translations no longer matched the game's text; they were kept under "removed" in their files.
  ```

- **Names** no longer used in the game stay at the end of `names.json`.
- **Pictures** already in `translation\images` are never overwritten, edited or not.

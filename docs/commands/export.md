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

The format of these files: [Translation files](../translation-files.md).

## Example

```powershell
vnt export
```

```
Project: SomeVN
Wrote 110 translation files to C:\Tools\vnt\projects\SomeVN\translation (50,504 lines, 0 translated).
Speaker names: 0 of 42 translated in names.json.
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

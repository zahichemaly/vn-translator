---
title: import
parent: Commands
nav_order: 7
---

# vnt import

Reads the translation files back into the project. `repack` builds the patch from what was imported, so run
`import` after every round of translating.

```
vnt import
```

## Example

```powershell
vnt import
```

```
Project: SomeVN
Imported 154 files: 1,200 of 50,850 lines translated.
Speaker names: 42 of 42 translated.
Interface images: 3 of 337 edited.
Next: vnt repack
```

**Interface pictures:** every copy in `translation\images` that differs from the game's original is imported, so
`repack` puts it into the patch. A copy that's the same as the original again undoes an earlier import. See
[Menus and interface](../interface.md#interface-pictures).

## What it skips

Lines it can't use are skipped with a warning, and the rest are imported:

| Warning | What to do |
|---|---|
| `line '…' changed in the game since it was exported, so its translation was skipped.` | Run `vnt export` to update the file, then check the line |
| `line '…': its placeholders don't match the Japanese (…), so it wasn't imported.` | Put back the missing `{placeholder}`, or remove the extra one |
| `line '…': its reviewed text's placeholders don't match the Japanese (…), so it wasn't imported.` | The same, in the line's `reviewed` English |
| `… lines with unknown IDs ignored.` | An `id` was edited or a line was added by hand. Leave the `id` fields as exported |
| `line '…' appears more than once; only the first one was used.` | Remove the duplicate |
| `names.json: the name '…' appears more than once; only the first one is used.` | Remove the duplicate name |
| `images/…: it's a JPEG file; save it as PNG, like the original, so the game can read it. It wasn't imported.` | Save the picture again in the original's format |
| `images/…: it's 400×43 but the original is 337×43; the game may cut it off or place it wrong.` | Imported anyway. Check it in the game, or bring it back to the original's size |
| `images/…: vnt can't read it (…); save it again as an ordinary PNG. It wasn't imported.` | A picture vnt converts back into the game's format (a Shiina Rio `.S25` piece, a KiriKiri `.pimg` layer) is damaged; save it again |
| `… images in images/ aren't one of the game's interface images, so they were ignored` | Keep each edited copy at its original's path and name |

## Statuses

Each line's `status` is settled when it's imported:

- **An empty translation:** `untranslated`.
- **A translation you wrote:** `reviewed`.
- **AI translations** stay `machine` until a person changes them, and then become `reviewed`.
- **Reviewed text:** a line with English in its `reviewed` field counts as reviewed, and the game shows that English
  in place of the translation. Its `status` keeps describing the `translation` beside it. See
  [Reviewing a translation](../translation-files.md#reviewing-a-translation).
- **Errors:** a line `vnt translate` couldn't translate has an `error` saying why. Once you write or review the line,
  `import` removes the `error` from its translation file.

To check the translations without importing them, use [validate](validate.md).

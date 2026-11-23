---
title: import
parent: Commands
nav_order: 6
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
Imported 110 files: 1,200 of 50,504 lines translated.
Speaker names: 42 of 42 translated.
Next: vnt repack
```

## What it skips

Lines it can't use are skipped with a warning, and the rest are imported:

| Warning | What to do |
|---|---|
| `line '…' changed in the game since it was exported, so its translation was skipped.` | Run `vnt export` to update the file, then check the line |
| `line '…': its placeholders don't match the Japanese (…), so it wasn't imported.` | Put back the missing `{placeholder}`, or remove the extra one |
| `… lines with unknown IDs ignored.` | An `id` was edited or a line was added by hand. Leave the `id` fields as exported |
| `line '…' appears more than once; only the first one was used.` | Remove the duplicate |
| `names.json: the name '…' appears more than once; only the first one is used.` | Remove the duplicate name |

## Statuses

Each line's `status` is settled when it's imported:

- **An empty translation:** `untranslated`.
- **A translation you wrote:** `reviewed`.
- **AI translations** (once `vnt translate` exists) stay `machine` until a person changes them, and then become
  `reviewed`.

To check the translations without importing them, use [validate](validate.md).

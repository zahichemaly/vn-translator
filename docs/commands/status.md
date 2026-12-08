---
title: status
parent: Commands
nav_order: 8
---

# vnt status

Shows translation progress per script.

```
vnt status
```

## Example

```
Project: SomeVN
SCRIPT              LINES  TRANSLATED  REVIEWED  MACHINE
scenario/ch01.ks      412         412       412        0
scenario/ch02.ks      538         120       120        0
scenario/ch03.ks      497           0         0        0

Total: 532 of 1,447 lines translated (36.8%).
Speaker names: 12 of 42 translated.
Interface images: 3 of 337 edited.
```

| Column | Meaning |
|---|---|
| LINES | Lines in the script |
| TRANSLATED | Lines with a translation |
| REVIEWED | Lines written or checked by a person, or with English in their `reviewed` field |
| MACHINE | Lines written by AI and not checked yet |

## What it counts

- **The translation files,** as they are now: what you've written so far, imported or not.
- **Interface pictures** whose copy in `translation\images` differs from the game's original.
- **Before the first export,** it counts the unpacked text instead, and says so:

  ```
  Counted from the unpacked scripts; run 'vnt export' to create the translation files.
  ```

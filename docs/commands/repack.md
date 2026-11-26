---
title: repack
parent: Commands
nav_order: 10
---

# vnt repack

Builds the patch: puts the imported translations into copies of the game's scripts and packs them into a patch
archive in the project's `build` folder.

```
vnt repack [--wrap-test [--script <path>]]
```

| Option | Meaning |
|---|---|
| `--wrap-test` | Build a test patch for checking word wrap in the game, instead of the real patch |
| `--script <path>` | With `--wrap-test`: the script to put the test in, by path or file name. Default: the first story script |

## What it does

1. **Wraps each translation** to fit the game's message window, breaking lines at spaces. Lines too long for
   the window are drawn smaller when the project allows it, or, in Shiina Rio games, split into more messages.
   See [Word wrap](../word-wrap.md).
2. **Patches the scripts:** only the translated lines and speaker names change. Everything else in a script
   stays exactly as it was, and scripts with nothing translated aren't included.
3. **Adds the edited interface pictures** that `import` took from `translation\images` (see
   [Menus and interface](../interface.md#interface-pictures)).
4. **Builds the patch archive,** such as `build/patch.xp3`. For encrypted games it's encrypted to match the
   game's own archives.

It builds from what was **imported**, so run `vnt import` first. The game folder isn't touched; that's
[install](install.md).

## Example

```powershell
vnt repack
```

```
Project: SomeVN
Patched 12 scripts with 1,200 translated lines and 42 speaker names.
Added 3 edited interface images.
3 lines too long for the message window at the normal size are drawn smaller to fit (down to 90%).
Built C:\Tools\vnt\projects\SomeVN\build\patch2.xp3
Next: vnt install
```

## The patch name

The name is chosen at the first `repack` so the game loads the patch after its own archives: `patch.xp3`, or
the next free number (`patch2.xp3`, `patch3.xp3`, …) if the game already has patches. It's saved in the
project and stays the same from then on.

**Shiina Rio games:**
- **The name:** the patch has the name of the game's archive that holds the scripts, such as `BR_T.WAR`.
- **Several archives:** when the translated scripts come from more than one archive, `repack` builds one patch
  for each, such as `LIBRAES_T.WAR` and `LIBRAES_P1.WAR`. Each script goes into the archive the game reads it
  from.
- **What's in it:** a copy of that archive, built from the original, with the translated scripts swapped in.
  Every other file in it stays exactly as the game shipped it.
- **Tables of speaker names:** some games look speakers up by name, such as the table that picks each speaker's
  face. `repack` writes your translated names into it too, so translated speakers keep their faces, and says so
  ("Wrote the translated names into FAUTOTBL.BIN too"). In a project unpacked with an older vnt, run
  `vnt unpack` and `vnt import` again first.
- **Installing it:** `vnt install` keeps the original as `BR_T.WAR.BAK` (see [install](install.md#shiina-rio-games)).
- **Engine 2.49 and later:** the game's extra encryption steps reach the patch's files too, so `repack` applies
  them in reverse, for the games in vnt's list (see [Encrypted games](../encrypted-games.md#version-249-and-later)).
  For other games it stops and says why.

```
Patched 4 scripts with 24 translated lines and 3 speaker names.
1 line too long for the message window is split into several messages, one click each.
Built C:\Tools\vnt\projects\SomeVN\build\BR_T.WAR
```

## --wrap-test

Builds a test patch that replaces the first lines of a story script with:

1. **A ruler** of repeated `1234567890`, which the game breaks wherever its window ends.
2. **A sample paragraph,** wrapped with the current settings.
3. **A line drawn smaller,** when lines may shrink to fit, to check that it fits.
4. **A closing line.**

```powershell
vnt repack --wrap-test
```

```
Project: SomeVN
Built a word-wrap test patch: C:\Tools\vnt\projects\SomeVN\build\patch.xp3
Current word wrap: 1151 px with C:\Windows\Fonts\meiryo.ttc at 35 px (pitch -1), up to 3 lines, longer ones drawn down to 80%.

1. Run 'vnt install' and start a new game: the first lines of scenario/scenario01-1.ks are replaced.
2. The first line is a ruler of repeated "1234567890" that the game breaks wherever its window ends.
   Count the characters on its first row: complete groups x 10 plus the last digit (a final 0 counts as 10).
3. Set wrap.width in project.json to that count x 20.74 px (the width of one digit).
4. The second line is a sample wrapped with the current settings (at most 3 lines), to check the result.
5. The third line is too long for the window at the normal size, so it's drawn at 90%: it should fit in 3 lines.
6. When done, run 'vnt repack' and 'vnt install' again to build the real patch.
```

Use `--script` if the first story script isn't what a new game shows first. How to read the results:
[Word wrap](../word-wrap.md#checking-the-width-in-the-game).

## When it stops

- **"Nothing to repack: no translations have been imported yet":** run `vnt import` first.
- **"… would both be stored as '…' in the patch":** two scripts in different folders have the same file name.
  KiriKiri patches store files by name only, so only one of them can be patched.

---
title: repack
parent: Commands
nav_order: 10
---

# vnt repack

Builds the patch: puts the imported translations into copies of the game's scripts and packs them into a patch
archive in the project's `build` folder.

```
vnt repack [--flag-scripts | --test | --wrap-test] [--script <path>]
```

| Option | Meaning |
|---|---|
| `--flag-scripts` | Replace the first dialogue line of every script with the script's name, to see in the game where each script starts ([below](#flag-scripts)) |
| `--test` | Build a test patch from `test-run.json` instead of the real patch: a ruler, narration, speakers, long lines, choices and interface text in English ([below](#test)) |
| `--wrap-test` | Build a test patch for checking word wrap in the game, instead of the real patch |
| `--script <path>` | With `--test` or `--wrap-test`: the script to put the test in, by path or file name. Default: the first story script |

## What it does

1. **Wraps each translation** to fit the game's message window, breaking lines at spaces. Lines too long for
   the window are drawn smaller when the project allows it, or, in Shiina Rio games, split into more messages.
   See [Word wrap](../word-wrap.md).
2. **Patches the scripts:** only the translated lines and speaker names change. Everything else in a script
   stays exactly as it was, and scripts with nothing translated aren't included.
3. **Adds the edited interface pictures** that `import` took from `translation\images` (see
   [Menus and interface](../interface.md#interface-pictures)). Edited pieces of a Shiina Rio `.S25` file or layers
   of a KiriKiri `.pimg` menu go into a copy of that file, with its other pictures as they were. Edited pictures of
   a SystemNNN pack go into a copy of the pack, built with a new index (`.gtb`) beside it.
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

## --flag-scripts

Shows in the game where each script starts. It builds the patch as usual, except that the first dialogue line of
every script is replaced by the script's name, as the translation folder names it without `.json`: `OP001.TXT` for
`OP001.TXT.json`, `scenario/01_02.ks` for `scenario/01_02.ks.json`. It needs only `vnt unpack`.

```powershell
vnt repack --flag-scripts
vnt install
```

- **Where a new game starts:** start a new game, and the first line names the script it opens with. It often isn't
  the first one by name: a game may open in `OP001.TXT` rather than `AR001.TXT`. Give that name to
  [`--test`](#test) with `--script`, so the test lines are the first ones a new game shows.
- **Following the story:** each time the game moves on to another script, its first line shows the new name, so you
  can tell which file holds the scene on screen. A script the game enters partway through, at a label, shows its name
  only if play passes its first line.
- **The line is replaced:** the name takes the place of the line's own text, translated or not, and isn't wrapped.
  The line keeps its speaker, so the name plate shows as before.
- **Everything else is the real patch:** imported translations, speaker names and edited pictures go in as usual,
  and nothing in the project's files changes. Run `vnt repack` and `vnt install` again for the patch without the
  names.
- **Scripts without dialogue,** such as those with only choices or interface text, aren't flagged; the output lists
  them.
- **Characters the game can't show:** Shiina Rio games read `_` as the start of a code, so a name shows it
  full-width, as in `E-KYO01＿01.TXT`. The output says which names have such characters.

```
Project: SomeVN
Flagged 80 scripts: the first dialogue line of each shows the script's name instead, as in the translation folder.
Not flagged, no dialogue line: 2 scripts (SRC_MAIN.SCN, START.SCN)
Built C:\Tools\vnt\projects\SomeVN\build\BR_T.WAR
Next: run 'vnt install' and start a new game: the first name you see is the script it opens with.
When done, run 'vnt repack' and 'vnt install' for the patch without the names, or 'vnt uninstall'.
```

With translations imported, the output adds a line such as "Also in the patch: 1,200 translated lines and 42 speaker
names."

## --test

Shows how vnt's English looks in the game before you translate anything. It builds a test patch in which a few
lines of the game are replaced by fixed English, one line for each case in `test-run.json`, and needs only
`vnt unpack`:

```powershell
vnt repack --test
vnt install
```

- **Your files stay as they are:** nothing in the translation files or the project's store changes. The test patch
  replaces the real one in the `build` folder until you run `vnt repack` again.
- **Where the lines go:** the dialogue cases replace the first lines of the first story script, one each, in the
  order of `test-run.json`, whatever those lines were: a new game shows the ruler, then T1, T2 and so on, then the
  game's own lines. Use `--script` if a new game starts in another script; [`--flag-scripts`](#flag-scripts) shows
  which one it is.
- **Speakers:** each line shows its case's `speaker` as the name plate, or no name plate when the case has none,
  whoever spoke the game's line. The name is for that line only: other lines of the same character keep their names.
  A test name isn't one the game knows, so it shows without a face, and a voice the game's line had may still play.
  Where a script can't change a line's speaker, the line keeps its own and the output says so.
- **Not in the opening:** choices, titles and interface text aren't dialogue lines, so they can't be among the first
  lines. They take the first of their kind in the game, such as the first choice menu, and the output lists them
  under "Elsewhere" with where they are, so you can save before them.
- **Exactly as written:** each text goes in as it is in `test-run.json`, never repeated or shortened, and without the
  game line's own formatting codes. Like a real translation, it's wrapped to the window, and a line too long for the
  window is drawn smaller or split into more messages where the game allows; the output says how many rows each
  takes. A case with `"wrap": false`, such as the ruler, isn't wrapped.
- **Skipped cases:** a case whose text the game can't show (characters it refuses, a choice longer than its menu
  box, a name too long for the name plate) is skipped with the reason, and the next case takes its line. A kind of
  text the game doesn't have, such as scene titles, is listed as not in this game.

### The cases

The first `vnt repack --test` creates `test-run.json` in the project folder with these cases. Each text starts with
a marker such as `T1:` so you can match what's on screen with the list vnt prints.

| Case | What to look at |
|---|---|
| ruler | The window's width: 100 digits (`1234567890` ten times, written out), not wrapped, which the game breaks where its window ends ([Word wrap](../word-wrap.md#checking-the-width-in-the-game)) |
| T1 narrator | No name plate on narration |
| T2 speaker | The name plate shows "Testa" |
| T3 long-name | The name plate fits a long name, "Maximilian Testa" |
| T4 wrap | A sentence over a few rows: words never cut, nothing past the right edge |
| T5 overflow | A long paragraph, more than any window holds: drawn smaller, split into messages, or running past the window |
| T6 symbols | Quotes, apostrophes, `%`, `&` and other punctuation |
| T7 typography | Curly quotes, an ellipsis and a dash: does the game's font have them? (Shiina Rio turns them into straight quotes, `...` and `--`, as for real translations) |
| T8 short | A nearly empty window |
| T9, T10 choice | The choice box, with a short option and one of 44 characters, the most Shiina Rio's box holds |
| T11 title | A scene title, in save slots and the backlog |
| T12 interface | A menu bar item or message box |

Also check the backlog, a save slot, and skip and auto mode.

### Editing test-run.json

Change a text, remove cases or add your own, then run `vnt repack --test` again.

```json
{ "id": "my-check", "speaker": "Rose", "text": "T20: Trying a longer greeting here." }
```

| Field | Meaning |
|---|---|
| `id` | The case's name in vnt's output |
| `kind` | `dialogue` (the default), `choice`, `title` or `system` (interface text) |
| `speaker` | Dialogue only: the name its name plate shows. Left out: narration, no name plate |
| `text` | The English, put into the patch exactly as written |
| `wrap` | `false`: not word-wrapped, so the game breaks it itself (the ruler). Left out: wrapped like a translation |
| `note` | Interface text: prefer a line whose note contains this, such as `menu` |

A `test-run.json` made by an earlier version, with `"speaker": "none"` or `"any"`, is refused with a message: delete
it to get the current cases.

**Your own default cases:** a `test-run-template.json` next to `vnt.exe` is used instead of the built-in cases for
new projects.

### Example

```
Project: SomeVN
Created test-run.json with the default cases. Edit it to change the test lines.
Built a test patch: C:\Tools\vnt\projects\SomeVN\build\patch2.xp3
It replaces the real patch until you run 'vnt repack'. The cases are in test-run.json.
Current word wrap: 1151 px with C:\Windows\Fonts\meiryo.ttc at 35 px (pitch -1), up to 3 lines, longer ones drawn down to 80%.

In scenario/scenario01-1.ks (start a new game), from its first line, one after another:
  ruler            #label000002.0  narration, not wrapped: the game breaks it where its window ends
  T1 narrator      #label000003.0  narration, 1 row
  T2 speaker       #label000004.0  name plate "Testa", 1 row
  T3 long-name     #label000005.0  name plate "Maximilian Testa", 1 row
  T4 wrap          #label000006.0  narration, 2 rows
  T5 overflow      #label000007.0  narration, 5 rows, more than the window's 4: it runs past the window
  …
  T8 short         #label000010.0  narration, 1 row

Elsewhere (save before it):
  T12 interface    others/AfterInit.tjs#142.0  menu item

Not in this game:
  T9 choice        no choices
  T10 long-choice  no choices
  T11 title        no scene titles

The ruler: count the characters on its first row: complete groups x 10 plus the last digit (a final 0 counts as 10).
Set the width with 'vnt config wrap-width <n>', where n is that count x 20.74 px (the width of one digit).

Next: run 'vnt install' and start a new game. Also check the backlog, a save slot, and skip and auto mode.
When done, run 'vnt repack' and 'vnt install' for the real patch, or 'vnt uninstall'.
```

## --wrap-test

The ruler alone, with the steps to measure the window. `--test` has the same ruler and much more; `--wrap-test`
stays as the short version.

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
- **"None of the test cases found a line to replace":** with `--test`, every case was skipped or found no line;
  the message lists why for each. Choose another script with `--script`, or edit `test-run.json`.
- **"… has fewer than three dialogue lines":** the script given with `--script` is too short for a test.
- **"No script has a dialogue line that can show its name":** with `--flag-scripts`, no script has dialogue, or the
  game can't show any of the names; the message says which for each.
- **"… would both be stored as '…' in the patch":** two scripts in different folders have the same file name.
  KiriKiri patches store files by name only, so only one of them can be patched.

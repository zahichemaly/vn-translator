---
title: Word wrap
parent: Guides
nav_order: 4
---

# Word wrap

Games break Japanese text anywhere, but English must break at spaces. vnt breaks each translation into rows
that fit the game's message window when it builds the patch, so you never have to.

## What it does

- **Breaks at spaces,** so a word is never split, unless a single word is wider than a whole row.
- **Keeps your own line breaks.**
- **Ignores placeholders:** they take no space and a row never breaks inside one.
- **Wraps dialogue only,** by default. Choices and names are short and left as they are.
- **Fits long lines:** when a line needs more rows than the window shows, it's drawn smaller so it fits, or, in
  Shiina Rio games, split into more messages (see below).

## Set up for you

`vnt init` reads the message window's width, font size, letter spacing and number of rows from the game's
settings, and copies the game's font into the project if it has one. That's a starting point: many games lay out
their window elsewhere, so check it once in the game.

## Checking the width in the game

1. **Build and install the test patch:**

   ```powershell
   vnt repack --wrap-test
   vnt install
   ```

2. **Start a new game.** The first lines are replaced by test lines.
3. **Count the ruler:** the first line is `1234567890` repeated. Count the digits on its first row: complete
   groups × 10, plus the last digit shown (a final 0 counts as 10).
4. **Work out the width:** the count × the digit width that `repack --wrap-test` printed. For example, 55 digits
   × 20.74 px = 1,141 px. In `fixed` mode a digit is 1 character wide, so the width is the count itself.
5. **Check the rows:** the sample paragraph should fill the window without running past its right edge, and no
   row should cover the window's buttons.
6. **Close the game and apply it:**

   ```powershell
   vnt config wrap-width 1141
   vnt repack
   vnt install
   ```

If the count matches what was detected, there's nothing to change.

**`vnt repack --test`** has the same ruler as its first line, followed by a line that fills the window, one too long
for it, and the other test cases ([repack --test](commands/repack.md#test)). It prints the same steps for counting
the ruler.

## Lines too long for the window

Some games draw extra rows over the window's buttons instead of starting a new page. vnt avoids that:

- **The number of rows** the window shows is `maxLines` in the project's `project.json`. If the test showed a row
  covering the buttons, lower it.
- **Shrinking:** a line that needs more rows is drawn at a smaller size, from 95% down in steps of 5%, at the
  largest size that fits. `vnt config wrap-min-scale 80` allows down to 80%; 100 turns shrinking off.
- **The test patch** shows a line drawn smaller when shrinking is on. Check that it fits.
- **Lines that don't fit even then:** `vnt validate` lists them, so you can shorten them.

Shrinking needs a font the game draws at any size. Games that use fixed-size pre-rendered fonts don't shrink
lines, and vnt sets that up for you.

## Shiina Rio games

vnt breaks these games' rows itself, counted in columns, and `vnt init` sets up their word wrap from the game's
window size:

```
Word wrap: 48 columns, up to 3 lines (detected from the game; check it with 'vnt repack --wrap-test').
```

| Window | Rows | Why |
|---|---|---|
| 800×600 | 48 columns, 3 rows | A fixed-width font. The game breaks rows after 57 columns, even inside words; a fourth row pushes the first out |
| 1280 wide | 52 columns, 4 rows | A proportional font. The game breaks rows between words, after about 56 characters; a fifth row runs into the buttons |

- **Columns:** a letter, digit or space is one column; a Japanese character takes two.
- **Under the game's own width:** vnt's rows end before the game would break them, so the game never breaks them
  again.
- **Long lines become more messages:** these games can't draw text smaller. A translation that needs more rows
  than the window shows is split into more messages, one click each, with the speaker's name shown again. That
  also keeps every message short enough: in 1280-wide games, a message far longer than the window crashes the
  game. `repack` and `validate` count them:

  ```
  1 line too long for the message window is split into several messages, one click each.
  ```

- **Punctuation:** curly quotes, `…` and `—` are written as `"`, `'`, `...` and `--`, and measured that way.

## SystemNNN games

In their own text mode, these games draw every character in a cell as wide as a Japanese one, so English looks
spread out. Every patch switches the game to its single-byte mode (`codeByte 1` in `game.fxf`), which draws
English in narrow, evenly spaced letters, and the rows are counted in those letters:

```
Word wrap: 48 columns, up to 4 lines (detected from the game; check it with 'vnt repack --wrap-test').
```

- **Rows:** the window shows 5. A speaker's name takes the first, so a spoken line has 4.
- **Columns:** every character is one column.
- **Long lines** aren't drawn smaller or split: `validate` lists those that need more rows, to shorten.
- **Only plain ASCII shows:** single-byte mode draws each byte as one character, so `validate` reports accented
  letters, full-width characters and `#`, which starts the game's codes. Curly quotes, `…` and dashes are written as
  `"`, `'`, `...`, `--` and `-`.
- **Japanese left untranslated** shows as garbage in this mode, the backlog's heading too: translate every line,
  and the interface lines from the settings files.
- **Settings texts and music titles** (the backlog's heading, its entry for a choice, the music room's tracks) can't
  hold spaces or commas: the game reads one only up to the first. Join words with `_`; vnt writes any space left
  that way.
- **The game's own mode instead:** set `"profile": { "codeByte": 2 }` in `project.json`. The patch then narrows the
  letter spacing (`space -10` in `printmessage.fxf`), which also gives 48 columns, but the game doesn't draw a
  period right after a letter, and the backlog's rows run off the screen.

## The settings

The `wrap` section of `project.json`:

```json
"wrap": {
  "mode": "proportional",
  "width": 1151,
  "font": "C:\\Windows\\Fonts\\meiryo.ttc",
  "fontSize": 35,
  "pitch": -1,
  "maxLines": 3,
  "minScale": 80,
  "kinds": [ "dialogue" ]
}
```

| Setting | Meaning | Command |
|---|---|---|
| `mode` | `proportional`: measured in pixels with the game's font. `fixed`: counted in characters, with Japanese characters counting 2. `off`: no wrapping | `vnt config wrap auto` or `off` |
| `width` | The text width of the message window, in pixels (proportional) or characters (fixed) | `vnt config wrap-width <n>` |
| `font` | The font file used to measure text, in the project folder or anywhere on disk | edit the file |
| `fontSize` | The game's text size in pixels | edit the file |
| `pitch` | The game's extra space after each character, in pixels; negative brings letters closer | edit the file |
| `maxLines` | How many rows the message window shows | edit the file |
| `minScale` | The smallest size, in percent, for lines too long for the window | `vnt config wrap-min-scale <n>` |
| `kinds` | Which lines are wrapped: `dialogue`, `choice`, `title`, `name`, `system` | edit the file |

- **Games using a Windows font:** if the game draws text with a font installed in Windows (such as Meiryo) and
  vnt chose `fixed` mode, switch to `proportional` and point `font` at the font in `C:\Windows\Fonts`. English
  letters have different widths, so measuring with the real font is more accurate.
- **After editing `project.json` by hand,** run `vnt repack --wrap-test` again to check.
- **`vnt config wrap auto`** detects the settings again and replaces your changes.

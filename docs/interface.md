---
title: Menus and interface
nav_order: 5
---

<!-- {% raw %} -->

# Menus and interface

Besides the story, a player sees the game's interface: the title menu, buttons, the window's menu bar, yes/no
questions and settings screens. vnt extracts the interface text and pictures of KiriKiri games along with the
story, so you can translate them in the same project.

## Interface text

`vnt unpack` reads the text of the window's menu bar, captions, tooltips and message boxes from the game's `.tjs`
scripts. It's exported with the story, one translation file per script, with `"kind": "system"` and a `note`
saying where the text appears:

```json
{
  "id": "sysscn/Override.tjs#934.1",
  "kind": "system",
  "source": "ファイル(&F)",
  "translation": "&File",
  "status": "reviewed",
  "context": { "order": 7, "line": 934, "note": "caption" }
}
```

- **Shortcut keys:** in a menu, `&` before a letter marks the key that opens it, as in `ファイル(&F)`. Keep one:
  write `&File`, or `File(&F)`.
- **Placeholders:** values the game fills in, such as `{$name}`, codes like `{%d}`, and tabs (`{\t}`, which line
  up a menu item's shortcut on the right) must stay in your translation.
- **No word wrap:** interface text keeps the line breaks you type.
- **AI translation:** `vnt translate` translates these lines too, told that they're interface text to keep short.
- **What isn't offered:**
  - **Text the game also looks things up by.** Some games find the picture for each question by its Japanese
    text, so translating it would swap the picture for a plain dialog. `unpack` leaves such text out and says how
    many lines it left out.
  - **Text in scripts the game reads before any patch,** such as the scripts at the root of `data.xp3`.
    `unpack` warns about them.
  - **Text built from pieces** while the game runs, and messages only developers see in debug tools aren't all
    found.

## Interface pictures

Many games draw their menus and buttons as pictures, so their Japanese can't be translated as text. `vnt unpack`
extracts the interface pictures (title screen, buttons, dialogs, captions) and `vnt export` copies them into the
project's `translation\images` folder, at the same paths as in the game:

```
translation\images\
  uipsd\dialog@終了しますか%layer.png      the "Quit the game?" question
  uipsd\title@全ボタン%cref;normal.png     the title screen's buttons
  image\...
```

1. **Find the pictures with Japanese** in `translation\images`. Many have none; leave those alone.
2. **Edit the copy** in any image editor and save it **under the same name, at the same size and in the same
   format** (a PNG stays a PNG). Games place interface pictures by their size, so a larger one may be cut off.
3. **Run `vnt import`.** It takes every copy that differs from the original, after checking the game can read it:
   - **Another format:** refused, with what to save it as.
   - **Another size:** imported with a warning.
4. **Run `vnt repack`:** the edited pictures go into the patch with the translated scripts.

```
Interface images: 3 of 337 edited.
```

- **Undoing an edit:** copy the original back from the project's `raw` folder and run `vnt import`.
- **Story art isn't extracted:** backgrounds, character sprites, event CGs, transition masks and thumbnails.
- **KiriKiri's own `.tlg` pictures** aren't offered: ordinary image editors can't open them.
- **Game updates:** after `vnt unpack` again, your imported pictures are kept unless the game changed the
  original. Then vnt warns, and your copy waits in `translation\images` for you to check.

## Which games

Interface text and pictures are read from **KiriKiri** games. Shiina Rio games give story text only, for now.

<!-- {% endraw %} -->

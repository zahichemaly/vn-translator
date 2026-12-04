---
title: Menus and interface
parent: Guides
nav_order: 2
---

<!-- {% raw %} -->

# Menus and interface

Besides the story, a player sees the game's interface: the title menu, buttons, the window's menu bar, yes/no
questions and settings screens. vnt extracts the interface text and pictures of KiriKiri and Shiina Rio games
along with the story, so you can translate them in the same project.

## Interface text

`vnt unpack` reads the interface text the game's scripts hold. It's exported with the story, one translation file
per script, with `"kind": "system"` and a `note` saying where the text appears:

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

- **KiriKiri:** the window's menu bar, captions, tooltips and message boxes in the game's `.tjs` scripts.
- **Shiina Rio:** the window's menu bar, message boxes for players (such as the request to insert the game disc),
  and `《選択肢》`, the label of the choices you made in the text history. They're in the compiled `.SCN` system
  scripts.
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
  - **Text built from pieces** while the game runs, and messages only developers see, such as errors about the
    scripts' own commands, aren't all found.

### Shiina Rio: a limit for each line

A Shiina Rio system script stores its text inside compiled code, where nothing can move. A translation replaces
the Japanese in place, so it can take at most as many bytes: each Japanese character makes room for two English
letters. The `note` says how many characters fit:

```json
{
  "id": "START.SCN#t007",
  "kind": "system",
  "source": "ウィンドウサイズ",
  "translation": "Window size",
  "context": { "order": 7, "note": "menu item in the window's menu bar; at most 16 characters" }
}
```

- **A shorter translation** is filled with spaces.
- **A longer one** is an error in `validate`, and `repack` refuses it.
- **One line:** no line breaks.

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

- **Undoing an edit:** copy the original back (see below) and run `vnt import`.
  - **KiriKiri:** from the project's `raw` folder; for a layer of a `.pimg` menu, from `store\originals`.
  - **Shiina Rio:** from `store\originals`.
- **Story art isn't extracted:** backgrounds, character sprites, event CGs, transition masks and thumbnails.
- **KiriKiri's own `.tlg` pictures** aren't offered on their own: ordinary image editors can't open them. The
  ones inside a `.pimg` menu are (see below).
- **Game updates:** after `vnt unpack` again, your imported pictures are kept unless the game changed the
  original. Then vnt warns, and your copy waits in `translation\images` for you to check.

### KiriKiri menus in `.pimg` files

Some KiriKiri games build every menu from a `.pimg` file in `uipsd`: the layers of the menu's Photoshop design,
which image editors can't open. Next to each is a `.func` file saying which layer does what, naming layers by
their groups, such as `title/buttons/main/off`. vnt converts each layer that has a picture into a PNG, in a
folder named after the file, under the same groups:

```
translation\images\
  uipsd\
    title.pimg\
      title\
        ロゴ.png                  the logo
        buttons\
          main\
            off.png               the title menu's buttons
            over.png              the same, under the mouse
            on.png                the same, clicked
    option.pimg\
      ...
```

- **Buttons come in states:** most groups have three versions, `off`, `over` (under the mouse) and `on` (clicked),
  or in Japanese `オフ`, `オンマウス` and `オン`. Edit each one, or the Japanese comes back when the player points
  at a button.
- **Many layers are just a whole button bar:** the title menu's seven buttons are one picture. Keep the words
  where the Japanese was: the game reacts to clicks in fixed areas.
- **Edit and save as PNG,** with transparency where the original has it, at the same size.
- **Saving again without changes** doesn't count as an edit: vnt compares the pixels, not the files.
- **In the patch:** `repack` writes the edited layers into a copy of the `.pimg`, and every other layer stays as
  it was.
- **Layers without a picture** aren't offered: in the design they mark where buttons react, or held text the
  game draws itself.
- **Two layers with the same groups and name** get their layer number after the name, in brackets.

### Shiina Rio pictures

Shiina Rio games keep their pictures in `.S25` files, which image editors can't open. Each file holds the pieces of
one screen: the background, every button in each of its states (normal, highlighted, pressed), captions and
numbers. vnt converts each piece into a PNG, in a folder named after the file, with the piece's number:

```
translation\images\
  TITLE.S25\
    0000.png        the title screen's background
    0011.png        the START button
    0012.png        the START button, highlighted
  SYS.S25\
    ...
```

- **Where they come from:**
  - **The game's data archive,** the one named like `BR_D.WAR`: the title screen, menus, save and settings
    screens, warnings and the credits.
  - **Any `.S25` the system scripts load,** wherever it is: a patch's new title screen, an update's new screen.
  - **Left out:** thumbnails of CGs and scenes, the glyphs the game draws for ruby text, and plain black or white
    screens.
- **Many pieces:** a game has hundreds to a few thousand. Most have no Japanese; sort by size or look at the
  thumbnails in Explorer to find the ones that do. Buttons come in several states: edit each one.
- **Edit and save as PNG,** with transparency where the original has it. Any kind of PNG works.
- **Saving again without changes** doesn't count as an edit: vnt compares the pixels, not the files.
- **In the patch:** `repack` writes the edited pieces into a copy of the `.S25` file, and the game draws each where
  the original was. The archive that holds the file, usually the data archive, is then one of the archives the
  patch replaces.
- **Files extracted by another tool** (`unpack --from-folder`): their `.S25` files aren't offered, since vnt can't
  tell which archive each came from.

## Which games

Interface text and pictures are read from **KiriKiri** and **Shiina Rio** games.

<!-- {% endraw %} -->

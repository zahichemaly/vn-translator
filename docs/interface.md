---
title: Menus and interface
parent: Guides
nav_order: 3
---

<!-- {% raw %} -->

# Menus and interface

Besides the story, a player sees the game's interface: the title menu, buttons, the window's menu bar, yes/no
questions and settings screens. vnt extracts the interface text and pictures of KiriKiri, Shiina Rio and SystemNNN
games along with the story, so you can translate them in the same project.

## Interface text

`vnt unpack` reads the interface text the game's scripts hold. It's exported with the story, one translation file
per script, with `"kind": "system"` and a `note` saying where the text appears:

```json
{
  "id": "sysscn/Override.tjs#934.1",
  "kind": "system",
  "source": "ファイル(&F)",
  "translation": "&File",
  "reviewed": "",
  "status": "reviewed",
  "context": { "order": 7, "line": 934, "note": "caption" }
}
```

- **KiriKiri:** the window's menu bar, captions, tooltips and message boxes in the game's `.tjs` scripts, a
  flowchart's headings, summaries and labels, and the outfit and expression names of a sprite viewer
  ([below](#kirikiri-the-sprite-viewers-names)).
  - **KAGEX games** also get their menus of display and troubleshooting settings, each option of those menus, the
    error messages for saves and system data, and the Yes and No buttons of the plain question dialog.
  - **KAGEX's dialogs and notices** too: the font, zoom and gamepad dialogs, the box that asks for a zoom value, the
    movie-quality menu, the sample text the settings screen shows at the chosen speed, the notice a setting shows
    once changed, and the About box's version line.
  - **An option of a list** has the note "an option of a list": an option of a settings menu, or a key of the
    gamepad dialog. The game splits it at colons, so its translation can't contain `:` (`validate` says so); use
    another word, or `：`.
  - **A piece of a message** that the game joins to other text, such as the game's title, has a note that shows the
    whole message, with the piece as `(this)`: `message box, a piece of: System.title + (this)`. Keep the spaces
    at its ends that the joined text needs, as in ` is already running.`
- **Shiina Rio:** the window's menu bar, message boxes for players (such as the request to insert the game disc),
  and `《選択肢》`, the label of the choices you made in the text history. They're in the compiled `.SCN` system
  scripts.
- **SystemNNN:** the few texts the game draws from its settings files in `init2`, such as the text history's heading
  and its entry for a choice, and the music room's track titles (`nya/listenbgmlist.xtx#1` for the first; keep
  them short, as the list is narrow). Each is one word: write `_` for a space (see
  [validate](commands/validate.md#systemnnn-games)).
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

### KiriKiri: the sprite viewer's names

Some KiriKiri games have a sprite viewer in their extras, with a button for each outfit and expression of a
character. The names on those buttons come from the game's sprite information files (`…_info.txt`), one per
character, and are offered from there:

```json
{
  "id": "info/02：如月紅a_info.txt#11",
  "kind": "system",
  "source": "ジト目",
  "translation": "Half-lidded",
  "context": { "order": 4, "line": 11, "note": "sprite viewer: an expression, on a small button" }
}
```

- **The game picks sprites by these names,** so vnt never changes those files. `repack` teaches the viewer to
  show your English instead, and the story keeps working.
- **One translation per name:** a name such as `通常` comes up in several characters' files, and the viewer shows
  the same English for it everywhere. `validate` warns when two files translate it differently.
- **Numbered names:** when a character has `笑顔` and `笑顔２`, the viewer shows the first as `笑顔１`; it gets your
  translation of `笑顔` with " 1" after it.
- **Short and on one line:** the buttons are small, and a line break is an error.
- **Only when vnt can hook the viewer:** in games whose viewer draws these names some other way, they aren't
  offered.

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
  - **SystemNNN:** from the project's `raw` folder; for a BMP or a picture stored with a mask, from
    `store\originals`.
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

### SystemNNN pictures

SystemNNN games keep their pictures in packs in the `dwq` folder, each an index and the pictures it lists, such as
`sys0.gtb` and `sys0.gpk`. vnt offers each interface picture in a folder named after the pack: as the file the pack
holds when that's a PNG or JPEG, and as a PNG when the pack stores it as a BMP or with a separate mask, which becomes
the PNG's transparency:

```
translation\images\
  dwq\
    sys0.gpk\
      ta_md7_title01.png        the title screen's New Game button, in its states
      ta_md7_dialog01.png       the "Quit the game?" question
      ta_sysmenu_bt01.png       a system menu button, stored with a mask
    bg0.gpk\
      bg_md7_config1.png        the settings screen, with its labels
```

- **Where they come from:**
  - **The system pack,** `sys0`: menus, buttons, dialogs, the settings, save and load screens, and notices.
  - **Pictures the interface names in the other packs:** the backgrounds of the settings, save, load and gallery
    screens, which the game's settings files or the script that draws those screens name.
  - **Left out:** story art, such as backgrounds, event pictures, sprites and thumbnails.
- **Pictures with a mask:** many buttons and captions are a BMP, a packed BMP or a JPEG with a separate mask that
  says how see-through each pixel is. `vnt inspect` says how many the interface has.
- **BMPs:** the game reads its BMPs in its own order, which image editors would show upside down, so vnt offers them
  as PNGs the right way up.
- **Edit and save in the same format:** a PNG stays a PNG and a JPEG a JPEG. Keep a PNG's transparency where the
  original has it: for a picture with a mask, the game draws only what the transparency lets through.
- **In the patch:** `repack` writes the edited pictures into a copy of the pack, with every other picture as it
  was, and a new index to go with it. A picture that had a mask goes in as a PNG, which the game reads with its
  transparency. A BMP goes back in the game's own order, or as a PNG if you gave it transparency. `vnt install`
  replaces both files, keeping the originals as `.BAK`.

## Which games

Interface text and pictures are read from **KiriKiri**, **Shiina Rio** and **SystemNNN** games. A SystemNNN game's
interface text is the few texts it draws from its settings files.

<!-- {% endraw %} -->

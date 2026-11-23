---
title: config
parent: Commands
nav_order: 11
---

# vnt config

Changes a setting.

```
vnt config <setting> <value>
```

| Setting | Value | What it changes |
|---|---|---|
| `game` | a folder | The active project's game folder, if the game moved |
| `workspace` | a folder | Where new projects are stored |
| `wrap` | `auto` or `off` | Detects word-wrap settings from the game again, or turns word wrap off |
| `wrap-width` | a number | The message window's text width, as measured with `vnt repack --wrap-test` |
| `wrap-min-scale` | 50 to 100 | The smallest size, in percent, that lines too long for the window may be drawn at. 100 never shrinks |

`game`, `wrap`, `wrap-width` and `wrap-min-scale` change the active project, or the one named with
`--project`. `workspace` is a setting of vnt itself.

## game

```powershell
vnt config game "E:\Games\SomeVN"
```

```
Game folder for 'SomeVN' set to E:\Games\SomeVN
```

You get a warning if the new folder doesn't look like a game of the project's engine.

## workspace

```powershell
vnt config workspace "D:\VN Projects"
```

```
Projects are now stored in D:\VN Projects
The 2 projects in C:\Tools\vnt\projects weren't moved. Move their folders here to keep using them.
```

Existing projects aren't moved. Move their folders yourself if you want to keep using them.

## wrap

```powershell
vnt config wrap auto
vnt config wrap off
```

- **`auto`** reads the message window's settings from the game again and replaces the current ones, including a
  width you set by hand.
- **`off`** turns word wrap off: translations go into the game exactly as written, with only the line breaks
  you typed.

## wrap-width

```powershell
vnt config wrap-width 612
```

```
Word wrap: 612 px with fonts/font8_24.tft at 24 px (pitch -2), up to 3 lines
```

The width is in pixels or in columns, whichever the project measures in; `vnt repack --wrap-test` tells you
which and how to work it out. See [Word wrap](../word-wrap.md#checking-the-width-in-the-game).

## wrap-min-scale

```powershell
vnt config wrap-min-scale 80
```

```
Word wrap: 612 px with fonts/font8_24.tft at 24 px (pitch -2), up to 3 lines, longer ones drawn down to 80%
```

Lines that need more rows than the message window shows are drawn smaller, down to this size, so they fit. See
[Word wrap](../word-wrap.md#lines-too-long-for-the-window).

`wrap-width` and `wrap-min-scale` need word wrap to be on. If it's off, turn it on first with
`vnt config wrap auto`.

## Settings without a command

The font, font size, letter spacing and the number of rows are edited in the `wrap` section of the project's
`project.json`. See [Word wrap](../word-wrap.md#the-settings).

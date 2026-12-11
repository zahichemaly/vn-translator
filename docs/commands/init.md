---
title: init
parent: Commands
nav_order: 1
---

# vnt init

Creates a project for a game and makes it the active project.

```
vnt init <game_dir> [--name <name>]
```

| Argument or option | Meaning |
|---|---|
| `<game_dir>` | The game's folder, the one with its `.xp3` (KiriKiri) or `.WAR` (Shiina Rio) archives, or its `spt` folder (SystemNNN) |
| `--name <name>` | The project's name. Without it, `init` asks for one in a terminal, and uses the game folder's name in a script |

## What it does

1. **Recognizes the engine** from the game's files. KiriKiri games are recognized by their `.xp3` archives,
   Shiina Rio games by their `RIO.INI` or `.WAR` archives, SystemNNN games by their `spt` folder of scripts and
   their `init2` (or `init`) folder of settings.
2. **Asks for the project's name** in a terminal; press Enter to keep the game folder's name. A name already in
   use is asked for again, and characters a folder name can't have are replaced with `_`.
3. **Creates the project folder** `projects/<name>/` next to `vnt.exe`, with a `project.json` that remembers the
   game folder.
4. **Makes it the active project,** so later commands need no paths.
5. **Detects word wrap:** reads the message window's size and font from the game and saves them. If the game
   has its own font file, it's copied into the project's `fonts/` folder.

The game folder isn't touched. Nothing is written there until [install](install.md).

## Example

```powershell
vnt init "D:\Games\SomeVN"
```

```
Project name [SomeVN]:
Created project 'SomeVN' (KiriKiri) in C:\Tools\vnt\projects\SomeVN
Word wrap: 764 px with fonts/font8_24.tft at 24 px (pitch -2), up to 3 lines (detected from the game; check it with 'vnt repack --wrap-test').
It's now the active project. Next: vnt unpack
```

## Good to know

- **Running it again** for the same game folder doesn't create a second project. It makes the existing one
  active:

  ```
  Project 'SomeVN' already exists for this game. It's now the active project.
  ```

- **Two games with the same folder name:** in a terminal, `init` asks for another name. In a script it stops
  with "A project named 'SomeVN' already exists"; choose another name with `--name`.
- **"No supported game engine found":** the folder isn't a KiriKiri game, or it's the wrong folder. Point it at
  the folder that holds `data.xp3` or other `.xp3` files.
- **"warning: The game reads its files from …":** a Shiina Rio game reads the folder its registry entry names,
  which isn't the one you gave. This happens with a copied or moved game. Run `vnt config game "<that folder>"`
  so the patch goes where the game looks.
- **"Word wrap: not detected":** common for encrypted games. It's detected again when `vnt unpack` works out the
  game's keys or reads files with `--from-folder`, or you can set it up by hand (see [Word wrap](../word-wrap.md)).
- **The game moved?** Use `vnt config game <path>` instead of creating a new project.

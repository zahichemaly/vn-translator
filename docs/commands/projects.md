---
title: projects, use, open, delete
parent: Commands
nav_order: 12
---

# vnt projects, vnt use, vnt open, vnt delete

Commands for working with more than one game.

## vnt projects

Lists all projects and marks the active one with `*`.

```
vnt projects
```

```
  NAME       ENGINE    GAME FOLDER
* SomeVN     KiriKiri  D:\Games\SomeVN
  OtherGame  KiriKiri  D:\Games\OtherGame

Projects folder: C:\Tools\vnt\projects
```

Under the header, each row shows the project's name, its engine and its game folder.

## vnt use

Makes another project the active one.

```
vnt use <name>
```

```powershell
vnt use OtherGame
```

```
Active project: OtherGame
```

To run a single command on another project without switching, add `--project <name>` to that command instead:

```powershell
vnt status --project OtherGame
```

## vnt open

Opens the active project's folder in Explorer, where the `translation` folder holds the files to translate.

```
vnt open
```

```
Opened C:\Tools\vnt\projects\SomeVN
```

What's inside the folder: [Project folder](../project-folder.md).

## vnt delete

Deletes the active project, after saying what will happen and asking.

```
vnt delete
```

```
Project: SomeVN
Its folder goes to the Recycle Bin, with its translations (1,234 of 5,678 lines translated):
  C:\Tools\vnt\projects\SomeVN
Its patch is uninstalled first, and the game files it replaced are put back.
The game itself isn't deleted.
It's the active project, so no project will be active.
Delete 'SomeVN'? [y/N]: y
Removed patch.xp3 from D:\Games\SomeVN
Deleted 'SomeVN'. Its folder is in the Recycle Bin, if you want it back.
No project is active now. Choose one with 'vnt use <name>', or create one with 'vnt init <game_dir>'.
```

- **The patch first:** an installed patch is uninstalled, so the game is left as it was. Close the game first: a
  running game locks the patch.
- **The Recycle Bin:** the project's folder goes there, with its translations, so it can be restored. Where it can't
  go there, such as on a network drive, Windows asks whether to delete it for good; answering no keeps the project.
- **The game isn't deleted:** nothing else in the game folder is touched.
- **Another project:** `vnt delete --project OtherGame` deletes that one, and the active project stays active.
- **No question:** `--yes` (or `-y`) deletes without asking. Without a terminal to answer in, such as in a script,
  nothing is deleted unless `--yes` is given.

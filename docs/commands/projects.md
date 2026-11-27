---
title: projects, use, open
parent: Commands
nav_order: 12
---

# vnt projects, vnt use, vnt open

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

---
title: Home
layout: home
nav_order: 1
permalink: /
description: "User documentation for VNT, a command-line tool that translates Japanese visual novels into English."
---

# VNT

`vnt` is a command-line tool for translating Japanese visual novels into English. It extracts a game's text
into JSON files for translation, then builds the translated text into a patch that the game loads. The game's
own files are never lost: `vnt install` adds the patch, keeping any game file it replaces, and `vnt uninstall`
puts everything back.

## What it supports

- **Engines:**
  - **KiriKiri** (KiriKiri 2 and KiriKiri Z) games, which use `.xp3` archives.
  - **Shiina Rio** games, which use `.WAR` archives.
- **Story text:**
  - **KiriKiri:** compiled `.scn` scenarios and KAG `.ks` scripts.
  - **Shiina Rio:** `.TXT` scripts, and the choices in the compiled `.SCN` system scripts.
  - **Both:** speaker names too.
- **Encrypted games:** KiriKiri games encrypted with cxdec are decrypted with keys vnt works out from the game's
  own files, and others are supported with files extracted by another tool; Shiina Rio games are decrypted with the
  keys in the game's program (see [Encrypted games](encrypted-games.md)).
- **Word wrap:** English lines are broken to fit the game's message window. A line too long for it is drawn
  smaller (KiriKiri) or split into more messages (Shiina Rio).
- **AI translation:** `vnt translate` fills empty lines with Claude, GPT or a model on your own machine, guided by
  a translation brief you edit and the game's story and characters from VNDB.
- **Menus and interface:** the interface pictures, to edit in an image editor, and the interface text (see
  [Menus and interface](interface.md)).
  - **KiriKiri:** the menu bar, captions and message boxes in `.tjs` scripts.
  - **Shiina Rio:** the menu bar, message boxes and the choice label in the `.SCN` system scripts; the `.S25`
    pictures are converted to PNG and back.

## What you need

- **Windows** and `vnt.exe`. It's a single file: put it in any folder; nothing needs to be installed.
- **The game,** installed in a folder you can point vnt at.

## In seven commands

```powershell
vnt init "D:\Games\SomeVN"   # create a project for the game
vnt unpack                   # extract the game's text
vnt export                   # write the files to translate
                             # ...translate the JSON files in the project's translation folder...
vnt import                   # read the translations back
vnt repack                   # build the patch
vnt install                  # put the patch into the game
```

New to vnt? Follow [Getting started](getting-started.md). Looking for one command? See [Commands](commands.md).

## Getting help

- **`vnt --help`** lists every command.
- **`vnt help <command>`** describes one command and its options.
- **[Troubleshooting](troubleshooting.md)** explains the common messages and what to do about them.

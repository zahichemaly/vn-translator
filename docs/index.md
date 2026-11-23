---
title: Home
layout: home
nav_order: 1
permalink: /
description: "User documentation for vnt, a command-line tool that translates Japanese visual novels into English."
---

# vnt

`vnt` is a command-line tool for translating Japanese visual novels into English. It extracts a game's text
into JSON files for translation, then builds the translated text into a patch that the game loads. The game's
own files are never modified: the patch is a separate file that `vnt install` adds and `vnt uninstall` removes.

## What it supports

- **Engine:** KiriKiri (KiriKiri 2 and KiriKiri Z) games, which use `.xp3` archives.
- **Story text:** compiled `.scn` scenarios and KAG `.ks` scripts, with speaker names.
- **Encrypted games:** supported with files extracted by another tool (see [Encrypted games](encrypted-games.md)).
- **Word wrap:** English lines are broken to fit the game's message window, and lines too long for it are drawn
  smaller.
- **AI translation:** `vnt translate` fills empty lines with an AI model, guided by a translation brief you edit.
  The command, the model choice and API keys are in; the Claude, GPT and local-model providers come next.
- **Not yet:** menu and UI text in `.tjs` files.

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

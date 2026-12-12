---
title: Home
layout: home
nav_order: 1
permalink: /
description: "User documentation for VNT, a desktop app and command-line tool that translates Japanese visual novels into English."
---

<div class="vnt-hero">
<img src="favicon.ico" alt="" width="104" height="104">
<div markdown="1">

# VNT

VNT translates Japanese visual novels into English. It extracts a game's text into JSON files for translation,
then builds the translated text into a patch that the game loads. Use it as a desktop app or as the `vnt`
command-line tool; both work on the same projects.

[Get started](getting-started.md){: .btn .btn-primary }
[Download](https://github.com/zahichemaly/vn-translator/releases/latest){: .btn }
[Desktop app](desktop-app.md){: .btn }
[Commands](commands.md){: .btn }

</div>
</div>

## How it works

1. **Create a project**

   `vnt init` points vnt at the game's folder. Nothing is written there until you install the patch.
2. **Extract the text**

   `vnt unpack` reads the game's scripts, and `vnt export` writes the files to translate.
3. **Translate**

   Fill in the JSON files in any text editor, or let `vnt translate` fill them with an AI model. `vnt import`
   reads them back.
4. **Build and play**

   `vnt repack` builds the patch and `vnt install` puts it into the game. `vnt uninstall` puts everything back.
{: .vnt-steps }

The same in seven commands:

```powershell
vnt init "D:\Games\SomeVN"   # create a project for the game
vnt unpack                   # extract the game's text
vnt export                   # write the files to translate
                             # ...translate the JSON files in the project's translation folder...
vnt import                   # read the translations back
vnt repack                   # build the patch
vnt install                  # put the patch into the game
```

The game's own files are never lost: `vnt install` adds the patch, keeping any game file it replaces, and
`vnt uninstall` puts everything back.

The desktop app has the same steps as pages, with editors for the lines instead of a text editor. See
[Desktop app](desktop-app.md).

## What it supports

- **Engines**

  - **KiriKiri** (KiriKiri 2 and KiriKiri Z) games, which use `.xp3` archives.
  - **Shiina Rio** games, which use `.WAR` archives.
  - **SystemNNN** games (Black Cyc's engine), which keep their scripts as loose `.spt` files.
- **Story text**

  - **KiriKiri:** compiled `.scn` scenarios and KAG `.ks` scripts.
  - **Shiina Rio:** `.TXT` scripts, and the choices in the compiled `.SCN` system scripts.
  - **SystemNNN:** the messages and choices of the compiled `.spt` scripts.
  - **All three:** speaker names too.
- **Encrypted games**

  KiriKiri games encrypted with cxdec are decrypted with keys vnt works out from the game's own files, and others
  are supported with files extracted by another tool. Shiina Rio games are decrypted with the keys in the game's
  program. See [Encrypted games](encrypted-games.md).
- **Word wrap**

  English lines are broken to fit the game's message window. A line too long for it is drawn smaller (KiriKiri)
  or split into more messages (Shiina Rio). In SystemNNN games, the patch also switches the game to its
  single-byte mode, which draws English letters narrow. See [Word wrap](word-wrap.md).
- **AI translation**

  `vnt translate` fills empty lines with Claude, GPT or a model on your own machine, guided by a translation brief
  you edit and the game's story and characters from VNDB. See [translate](commands/translate.md).
- **Menus and interface**

  The interface pictures, to edit in an image editor, and the interface text. See
  [Menus and interface](interface.md).

  - **KiriKiri:** the menu bar, captions and message boxes in `.tjs` scripts.
  - **Shiina Rio:** the menu bar, message boxes and the choice label in the `.SCN` system scripts; the `.S25`
    pictures are converted to PNG and back.
  - **SystemNNN:** the few texts the game draws from its settings files, such as the backlog's heading, and the
    menus' pictures in its `.gpk` packs, offered as the PNG and JPEG files they are, or converted to PNG and back.
{: .vnt-cards }

## What you need

- **Windows** and the zip from the [latest release](https://github.com/zahichemaly/vn-translator/releases/latest):
  `vnt.exe`, and the desktop app in its `app` folder. Unzip it into any folder; nothing else needs to be installed.
- **The game,** installed in a folder you can point vnt at.

## Where to go next

- **[Getting started](getting-started.md)**

  A first translation from start to finish, one step at a time.
- **[Desktop app](desktop-app.md)**

  The same steps with pages and buttons, and editors for the translations.
- **[Guides](guides.md)**

  The desktop app, the translation files, menus and pictures, word wrap, encrypted games and the project folder.
- **[Commands](commands.md)**

  Every command with its options and examples.
- **[Troubleshooting](troubleshooting.md)**

  The common messages and what to do about them.
{: .vnt-cards .vnt-links }

## Getting help

- **`vnt --help`** lists every command.
- **`vnt help <command>`** describes one command and its options.
- **[Troubleshooting](troubleshooting.md)** explains the common messages and what to do about them.

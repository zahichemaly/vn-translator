---
title: Getting started
nav_order: 2
---

# Getting started

A first translation from start to finish. Each step links to the command's own page for the details.

{: .tip }
**Rather click than type?** The desktop app in the same zip does every step below with pages and buttons, and
edits the translations for you. Install vnt as below, then open `app\vnt-app.exe` and see
[Desktop app](desktop-app.md).

## Install vnt

Download `vnt-<version>-win-x64.zip` from the
[latest release](https://github.com/zahichemaly/vn-translator/releases/latest) and unzip it into a folder of its
own, such as `C:\Tools\vnt`. Then add that folder to your `PATH`, so `vnt` runs from any folder:

```powershell
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";C:\Tools\vnt", "User")
```

Open a new PowerShell window and check that it runs:

```powershell
vnt --version
```

- **What's in the zip:** `vnt.exe`, the desktop app in the `app` folder, the license and the third-party notices.
  Keep them together.
- **Nothing else to install:** both programs carry their own copy of .NET.
- **Your projects** are kept in a `projects` folder next to `vnt.exe`, so choose a folder you can write to (not
  `Program Files`).
- **If Windows warns** that it protected your PC, see [Troubleshooting](troubleshooting.md#installing).

## <span class="vnt-step-number">1</span> Create a project

Point vnt at the game's folder:

```powershell
vnt init "D:\Games\SomeVN"
```

```
Project name [SomeVN]:
Created project 'SomeVN' (KiriKiri) in C:\Tools\vnt\projects\SomeVN
Word wrap: 764 px with fonts/font8_24.tft at 24 px (pitch -2), up to 3 lines (detected from the game; check it with 'vnt repack --wrap-test').
It's now the active project. Next: vnt unpack
```

- **A project** is a folder that holds everything for one game: the extracted text, your translations and the
  patch. It's created in the `projects` folder next to `vnt.exe`, under the name you give (press Enter to keep
  the game folder's name).
- **The active project:** every later command works on it, so you don't type paths again.
- **Word wrap** is set up from the game's own settings. You check it in the game later (step 8).
- **Shiina Rio games** read their files from the folder the installer registered, which may not be the one you
  gave. If `init` warns about this, run the `vnt config game` command it shows.

More: [init](commands/init.md).

## <span class="vnt-step-number">2</span> Check the game (optional)

```powershell
vnt inspect
```

It reports the game's archives, whether they're encrypted, which script types hold the text, and the name the
patch will get. Nothing is changed. If it says the archives are encrypted, read
[Encrypted games](encrypted-games.md) before going on.

More: [inspect](commands/inspect.md).

## <span class="vnt-step-number">3</span> Extract the text

```powershell
vnt unpack
```

```
Project: SomeVN
Extracted 110 files from 3 archives into C:\Tools\vnt\projects\SomeVN\raw
Found 50,504 lines in 110 scripts.
Next: vnt export
```

{: .note }
**Shiina Rio games** encrypt their story scripts with the game's own keys, which `unpack` finds in the game's
program. If it can't, it says so: see [Encrypted games](encrypted-games.md#shiina-rio-games).

More: [unpack](commands/unpack.md).

{: .tip }
**Optional: see vnt's English in the game first.** `vnt repack --test` builds a test patch with a few lines of
fixed English (narration, a speaker, a long line, choices, a ruler for the window's width), without changing your
files. `vnt install` it, start a new game and look; then `vnt uninstall`. More:
[repack --test](commands/repack.md#test).

{: .tip }
**Optional: find where a new game starts.** `vnt repack --flag-scripts` replaces the first line of every script
with the script's name. `vnt install` it and start a new game: the first line names the script it opens with, often
not the first one by name. More: [repack --flag-scripts](commands/repack.md#flag-scripts).

## <span class="vnt-step-number">4</span> Write the files to translate

```powershell
vnt export
```

```
Project: SomeVN
Wrote 110 translation files to C:\Tools\vnt\projects\SomeVN\translation (50,504 lines, 0 translated).
Speaker names: 0 of 42 translated in names.json.
Next: translate the files, then run vnt import
```

The project's `translation` folder now has one JSON file per script, plus `names.json` for speaker names. It also
has an `images` folder with the interface pictures, such as the title buttons, to edit in an image editor (see
[Menus and interface](interface.md)). `vnt open` opens the project folder in Explorer.

More: [export](commands/export.md).

## <span class="vnt-step-number">5</span> Translate

Open the JSON files in any text editor and fill in each `"translation"`:

```json
{
  "id": "scenario/ch01.ks#label12.0",
  "speaker": "春香",
  "source": "おはよう！{[l]}今日もいい天気だね。",
  "translation": "Morning!{[l]} What lovely weather again today.",
  "reviewed": "",
  "status": "untranslated",
  ...
}
```

- **Keep every `{placeholder}`.** They're the game's own codes (here a wait for a click).
- **Don't break lines** to fit the window. vnt does that when it builds the patch.
- **Speaker names** are translated once, in `names.json`.

More: [Translation files](translation-files.md). To have an AI model fill the lines first, see
[translate](commands/translate.md). To edit the lines in a list instead, with the placeholders and problems shown,
use the desktop app's Lines page ([Desktop app](desktop-app.md#editing-translations)).

## <span class="vnt-step-number">6</span> Read the translations back

```powershell
vnt import
vnt validate
```

`import` copies your translations into the project and skips any it can't use, with a warning. `validate` lists
problems such as missing placeholders and lines too long for the message window. `vnt status` shows how far
along you are.

More: [import](commands/import.md), [validate](commands/validate.md), [status](commands/status.md).

## <span class="vnt-step-number">7</span> Build and install the patch

```powershell
vnt repack
vnt install
```

```
Project: SomeVN
Patched 12 scripts with 1,200 translated lines and 42 speaker names.
Built C:\Tools\vnt\projects\SomeVN\build\patch2.xp3
Next: vnt install
```

Start the game: your translations show where the Japanese was.

More: [repack](commands/repack.md), [install](commands/install.md).

## <span class="vnt-step-number">8</span> Check the word wrap once

The message window's width is a starting guess. Check it once per game:

```powershell
vnt repack --wrap-test
vnt install
```

Start a new game. The first lines show a ruler of digits and a sample paragraph. Count the digits on the
ruler's first row and multiply by the digit width that `repack --wrap-test` printed (for example 36 digits ×
17 px = 612). Close the game, set the width, then build the real patch again:

```powershell
vnt config wrap-width 612
vnt repack
vnt install
```

{: .note }
**Shiina Rio and SystemNNN games** draw text in a fixed-width font, 48 half-width characters to a row, and vnt
sets that up at `init`. Here the test is only a check.

More: [Word wrap](word-wrap.md).

## <span class="vnt-step-number">9</span> Keep going

Translate more lines, then run `vnt import`, `vnt repack` and `vnt install` again. To remove the patch from the
game, close the game and run `vnt uninstall`.

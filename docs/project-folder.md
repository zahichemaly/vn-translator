---
title: Project folder
parent: Guides
nav_order: 6
---

# Project folder

Where vnt keeps its settings and your projects, and what's in a project.

## Where projects are

```
C:\Tools\vnt\                wherever you unzipped vnt
  vnt.exe                    the command-line tool
  bin\                       the desktop app, vnt-app.exe, with the files it needs
  vnt.settings.json          remembers the active project
  projects\
    SomeVN\                  one folder per game
    OtherGame\
```

- **Next to `vnt.exe`** by default, so vnt and its projects can be moved or copied together.
- **Shared with the desktop app:** it uses the folder above `bin\`, so both programs see the same settings and
  projects.
- **If that folder can't be written to** (for example under Program Files), settings go to `%APPDATA%\vnt\` and
  projects to `Documents\VN Translator\projects`.
- **Somewhere else:** `vnt config workspace <folder>` stores new projects there. `vnt projects` shows where they
  are now.

## Inside a project

```
SomeVN\
  project.json               the project's settings
  translation\               the files you translate, plus names.json
    images\                  copies of the interface pictures, to edit
  glossary.json              optional: terms to translate the same way every time
  prompt.md                  the translation brief for vnt translate
  context\                    story.md and characters.md (from VNDB or by hand), and VNDB's answer
  cache\                      saved AI answers, a waiting batch, and measured usage for estimates
  raw\                       the scripts and interface pictures extracted from the game, never changed
  store\                     vnt's own copy of every line and the imported translations
    images.json              the interface pictures, with their format and size
    images\                  the imported edited pictures
    originals\               Shiina Rio: the pictures in the game's .S25 files, as PNG
  build\                     the patched scripts and the patch archive
  backup\                    game files that install replaced, put back by uninstall
  fonts\                     the game's font, used for word wrap
  keys\                      encrypted games only: the game's keys, or how to encrypt the patch
```

- **Yours to edit:** `translation\`, its `images\` (see [Menus and interface](interface.md)) and `glossary.json`
  (see [Translation files](translation-files.md)),
  `prompt.md` and `context\` (see [translate](commands/translate.md#the-translation-brief-promptmd)), and the
  `wrap` and `translation` sections of `project.json` (see [Word wrap](word-wrap.md#the-settings) and
  [config](commands/config.md#settings-without-a-command)).
- **API keys are never here:** they're kept in `%LOCALAPPDATA%\vnt`, so a project folder can be shared.
- **Managed by vnt:** everything else. `raw\` and `store\` are rebuilt by `vnt unpack`, `build\` by
  `vnt repack`.
- **Backups:** the whole project is one folder. Zip it to back it up or move it to another computer; if the game
  is in a different place there, run `vnt config game <path>`.

## project.json

```json
{
  "formatVersion": 1,
  "engine": "kirikiri",
  "gameDirectory": "D:\\Games\\SomeVN",
  "createdAt": "2026-11-23T15:02:04+00:00",
  "patchFileName": "patch2.xp3",
  "installed": {
    "installedAt": "2026-11-23T15:45:02+00:00",
    "files": [ { "fileName": "patch2.xp3" } ]
  },
  "wrap": { "mode": "proportional", "width": 1151, "...": "..." }
}
```

| Field | Meaning |
|---|---|
| `engine` | The game's engine, found by `vnt init` |
| `gameDirectory` | The game folder. Change it with `vnt config game <path>` |
| `patchFileName` | The patch's name in the game folder, chosen at the first `vnt repack` |
| `installed` | What `vnt install` put into the game folder, so `vnt uninstall` removes exactly that |
| `wrap` | Word-wrap settings; see [Word wrap](word-wrap.md#the-settings) |

The project's name is its folder name.

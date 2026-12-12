---
title: Troubleshooting
nav_order: 5
---

# Troubleshooting

Common messages and what to do about them. Errors start with `error:` and stop the command; warnings start with
`warning:` and let it finish.

## Installing

| What you see | What to do |
|---|---|
| Windows says it protected your PC when `vnt.exe` or `vnt-app.exe` starts | They aren't code-signed, so Windows warns about an unknown publisher. Choose **More info**, then **Run anyway**. To stop the warning for good, right-click the downloaded zip, choose **Properties**, tick **Unblock**, and unzip it again |
| `vnt` isn't recognized as a command | Its folder isn't on your `PATH` yet: add it as in [Getting started](getting-started.md#install-vnt), then open a new PowerShell window. Or run it by its full path, such as `C:\Tools\vnt\vnt.exe` |

## Desktop app

| What you see | What to do |
|---|---|
| `The desktop app isn't beside vnt.exe: there's no …\app\vnt-app.exe.` (`vnt app`) | Only `vnt.exe` was copied. Unzip the whole release into vnt's folder, `app` folder included |
| The app shows no projects, though `vnt projects` lists them | The `app` folder isn't next to `vnt.exe`, so the app uses its own folder. Move `app` back next to `vnt.exe` |
| Settings says `vnt.exe` is another version: "they come from different releases" | Only one of them was updated. Unzip one release over the folder, so both are the same version. Coming from 0.7, the old app is in a `bin` folder: delete it, and open `app\vnt-app.exe` |
| **Save** is greyed out, with "Save waits for the translation to finish." | A translation is running. Save when it's done; your changes and its lines are both kept |
| "A translation finished. Save your changes, then select Read again to see its lines." | Save first, then **Read again** shows the lines it translated |

## Projects

| Message | What to do |
|---|---|
| `No active project. Create one with 'vnt init <game_dir>' or choose one with 'vnt use <name>'.` | Create a project with `vnt init`, or pick one from `vnt projects` with `vnt use` |
| `No project named '…'. Run 'vnt projects' to see your projects.` | Check the name with `vnt projects` |
| `A project named '…' already exists. Choose another name with --name <name>.` | Another game has the same folder name: `vnt init <game_dir> --name <other name>` |
| `No supported game engine found in …` | The folder isn't a KiriKiri, Shiina Rio or SystemNNN game, or it's the wrong folder. Use the one with the `.xp3` or `.WAR` files, or the `spt` folder |
| `warning: The game reads its files from …` (Shiina Rio) | The game uses the folder its installer registered, not this one: run the `vnt config game` command the message shows |
| `The game folder wasn't found: … If the game moved, run 'vnt config game <path>'.` | The game moved or was renamed: `vnt config game <new folder>` |

## Extracting text

| Message | What to do |
|---|---|
| `None of the game's files is a script vnt can read, so there's no text to translate.` | Run `vnt inspect` to see which script types the game uses. vnt reads `.scn` and `.ks` scripts (KiriKiri), `.TXT` scripts (Shiina Rio) and `.spt` scripts (SystemNNN) |
| `… is encrypted, and vnt didn't find the game's keys in its executable.` (Shiina Rio) | Check that the game's program is in the game folder. Otherwise extract the scripts with GARbro and use `vnt unpack --from-folder` ([Encrypted games](encrypted-games.md#shiina-rio-games)) |
| `… uses an extra encryption step vnt doesn't support.` (Shiina Rio) | Extract the scripts with GARbro and use `vnt unpack --from-folder` ([Encrypted games](encrypted-games.md#shiina-rio-games)) |
| `… uses the extra encryption of Shiina Rio 2.49 and later, and vnt doesn't know this game's.` | vnt's list of known games doesn't have it. Extract the scripts with GARbro and use `vnt unpack --from-folder` ([Encrypted games](encrypted-games.md#version-249-and-later)) |
| `… uses an extra encryption step of … that vnt doesn't support yet.` | The game uses its own code for these steps. Extract the scripts with GARbro and use `vnt unpack --from-folder` |
| `warning: … of the extracted scripts don't match the game's archive index` | The files come from another version of the game, or are damaged. Extract them again from the game you're translating |
| `The … scripts hold no text vnt recognizes.` | The scripts are a kind vnt doesn't handle yet. `vnt inspect` shows which |
| `Run 'vnt unpack --decrypt' to work out the keys, …` | The archives are encrypted with cxdec and `unpack` can't ask without a terminal. Add `--decrypt` ([Encrypted games](encrypted-games.md#games-encrypted-with-cxdec)) |
| `vnt couldn't work out the keys of …: the game may use a changed version of cxdec.` | Extract the game's files with another tool and use `vnt unpack --from-folder` ([Encrypted games](encrypted-games.md#other-encrypted-games)) |
| `… failed its checksum after decryption with the cxdec keys of ….` | The game changed since the keys were worked out, or the archive is damaged. Delete `keys\xp3-cxdec.key` in the project and run `vnt unpack` again |
| `… can't be decompressed. The archive may be encrypted.` | See [Encrypted games](encrypted-games.md) |
| `… failed its checksum. The archive may be encrypted or damaged.` | See [Encrypted games](encrypted-games.md). If the game isn't encrypted, check its files (reinstall or verify them) |
| `Skipped … files with the same name as a file already used …` | The `--from-folder` folder has extra copies made by other tools. Point it at a folder with only the game's own files |
| `Nothing to export yet. Run 'vnt unpack' first.` | Run `vnt unpack` |

## Translations

| Message | What to do |
|---|---|
| `No translation files found. Run 'vnt export' first.` | Run `vnt export` |
| `line '…' changed in the game since it was exported, so its translation was skipped.` | The game was updated: run `vnt export`, then check the line |
| `line '…': its placeholders don't match the Japanese (…), so it wasn't imported.` | Put the `{placeholders}` back as in the Japanese ([Translation files](translation-files.md#writing-translations)) |
| `… needs 4 lines even drawn at 80%, but the message window shows 3` | Shorten the line, or allow smaller text ([Word wrap](word-wrap.md#lines-too-long-for-the-window)) |
| `the game crashes on braces`, `the game drops '*'` and the like (Shiina Rio) | Reword the line: these games can't show `{ } $ _ \ * + @ ~ [ ]` or the vertical bar ([validate](commands/validate.md#shiina-rio-games)) |
| `the name '…': it's longer than 18 bytes, the most the game's name plate shows` (Shiina Rio) | Shorten the name in `names.json` to 18 letters at most |
| A JSON error when importing | A translation file has a typo, such as a missing comma or an unescaped `"`. The message gives the file and position |

## Building and installing

| Message | What to do |
|---|---|
| `Nothing to repack: no translations have been imported yet. Run 'vnt import' first.` | Run `vnt import` |
| `No patch has been built yet. Run 'vnt repack' first.` | Run `vnt repack` |
| An error that a file is in use, or access is denied, during `install` or `uninstall` | Close the game. A running game keeps its archives open |
| `Nothing is installed for this project.` | There's no patch to remove |
| `The game reads its files from …, so a patch installed here won't show.` (Shiina Rio) | Run the `vnt config game` command the message shows, then `vnt repack` and `vnt install` |
| `Neither … nor ….BAK is in …, so the patch has nothing to replace.` (Shiina Rio) | It's the wrong folder: check it with `vnt inspect` |

## In the game

| What you see | What to do |
|---|---|
| The game still shows Japanese | Run `vnt install` after `vnt repack`, and check that the lines were imported (`vnt status`) |
| The game crashes or says "invalid psb file" | The game decrypts the patch too. See [Encrypted games](encrypted-games.md) |
| English runs past the right edge of the window | The width is too large. Check it with `vnt repack --wrap-test` ([Word wrap](word-wrap.md#checking-the-width-in-the-game)) |
| Rows stop well before the right edge | The width is too small. Check it the same way |
| A row covers the window's buttons | Lower `maxLines` in `project.json`, and allow smaller text with `vnt config wrap-min-scale 80` |
| Garbage letters where Japanese was (SystemNNN) | The patch shows English in the game's single-byte mode, which can't draw Japanese. Translate the lines still in Japanese, the interface lines from `init2` too, and repack ([Word wrap](word-wrap.md#systemnnn-games)) |

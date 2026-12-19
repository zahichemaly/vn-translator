# UI text and images (KiriKiri first)

The story pipeline translates dialogue and choices. A player also sees the interface: the title menu, buttons,
the window's menu bar, yes/no questions and settings screens. This plan adds that text and the interface's
pictures to the same pipeline, starting with KiriKiri and the first test game.

## What the first test game shows (2026-11-24)

A read-only survey of `data.xp3` and `patch.xp3` (findings in [beyond-clouds.md](games/beyond-clouds.md)):

- **Most of the interface is pictures.** The title buttons, every yes/no question, the settings captions and the
  save screen are PNG layers cut from Photoshop files (`uipsd/*.png`, 232 files, laid out by `uipsd/*.csv`).
  Others are in `image/` (eye-catch pieces, the title logo, the ending) and `main/`, `main/ui/`, `sysscn/`,
  `system/`.
- **Text in `.tjs` scripts:** the window's menu bar (`system/Menus.tjs`, `new KAGMenuItem(this, "システム(&S)", …)`),
  captions and tooltips (`.caption = "…"`, `caption:"…"`), and message boxes (`askYesNo("…", "確認", …)`).
- **Most Japanese in `.tjs` isn't shown:** layer names, debug messages, exceptions, and keys. Keys are the
  danger: `sysscn/MyYesNoDialog.tjs` maps every question to a picture by its exact Japanese
  (`"終了しますか？" => "AskExit"`), so translating the `askYesNo` text in `MainWindow.tjs` alone would swap the
  picture dialog for a plain text one.
- **Art lives elsewhere:** `bgimage/`, `fgimage/` (`.tlg` sprites), `evimage.xp3` (1,042 CGs at its root, which
  `patch.xp3` replaces by file name), `rule/`, `thum/`.

## Decisions

| Topic | Decision |
|---|---|
| Which `.tjs` strings | Only string literals in places that are shown: arguments of known calls (`KAGMenuItem`, `MenuItem`, `askYesNo`, `inform`, `confirm`, `messageBox`, and only the caption of KAGEX's `getSysArgRadioMenu`/`getSysArgCheckMenuItem` and the first argument of `createButton`), the caption part of each `"value:caption"` option of a radio menu's list, and values of known properties (`caption`, `hint`, `title`, `message`) and tables (`…HelpText`, `…MessageMap`), and only when they hold Japanese. Since 2026-12-16 also literals joined with `+` as a whole value, and a literal a variable holds when the same block shows it. Since 2026-12-18 also the shown arguments of `inputString`, the font dialog and KAGEX's dialog items, KAGEX's notices, samples and version line, a format string (`"…".sprintf()`) as a value, and a piece of a shown message joined to code with `+` (its note shows the message). Everything else stays as it is. |
| Lookup keys | Text the game also uses as a key anywhere in its `.tjs` scripts (`"…" =>`, `["…"]`, `case "…":`, `== "…"`) isn't offered for translation, because changing one copy breaks the lookup. `unpack` collects the keys across all scripts first. |
| Kind | UI text is `system`, with a `note` saying where it's shown (menu item, caption, tooltip, message box). It isn't word-wrapped. |
| IDs | `path#line.n`: the n-th string literal starting on that line, counting every literal, so the rules can change without moving IDs. |
| Codes | `${…}` and `&…;` in `@"…"` strings, `%s`-style codes and tabs become placeholders; `\n` is a line break. Translations are written back with TJS escapes. |
| Files a patch can't replace | Scripts at the root of `data.xp3` give no lines, since the patch can't reach them. |
| Images | The engine says which images are part of the interface (KiriKiri: `.png`, `.jpg`, `.bmp` outside the art folders and archives, judged where the game first has the file). `.tlg` isn't editable yet. |
| Image workflow | `unpack` extracts them into `raw/` and lists them in `store/images.json`. `export` copies them to `translation/images/` for editing. `import` takes the copies that changed, checks the format and size, and keeps them in `store/images/`. `repack` puts them into the patch by file name. `status` and `validate` report them. |
| AI | UI lines go through `vnt translate` like any other; the `.tjs` format adds a rule for short interface labels and `&` shortcut keys. Images are edited by hand. |

## Status (2026-11-24): built

- **Code:** `Vnt.KiriKiri/Tjs/` (`TjsLexer`, `TjsScriptFormat`), `Vnt.Core/Images/ImageInfo.cs`,
  `Vnt.Core/Storage/ImageFiles.cs`, `IEngine.IsUiImage`, `IScriptFormat.FindLookupKeys`, and the image steps in
  `Unpacker`, `Exporter`, `Importer`, `Repacker`, `StatusReporter` and `Validator`.
- **Art folders** (KiriKiri), not offered as interface pictures: `bgimage`, `fgimage`, `evimage`, `cgimage`,
  `stand`, `chara`, `face`, `kao`, `eff`, `effect(s)`, `particle`, `rule`, sound and video folders, `thum…`, and
  `bg`, `fg`, `ev`, `cg` alone or before a non-letter (`cg-sam`). The same names count as archives (`evimage.xp3`).
- **Counts, checked by an independent regex probe** (`tjs_ui_crosscheck.py`, not kept in the repo; it reads one
  line at a time, so it misses calls split over lines and `@"…"` strings):

  | Game | Interface lines | Lookup keys left out | Pictures | Probe agrees on |
  |---|---|---|---|---|
  | First | 346 in 44 scripts | 13 | 337 | 320 lines |
  | Second (from extracted files) | 291 in 36 scripts | 8 | 0 | 261 lines |
  | Third | 93 in 6 scripts | 2 | 219 | 74 lines |

- **Tests:** the format's rules and escapes, a write-and-read-back of all 359 of the first game's lines (before keys
  are left out), images through the whole pipeline on the fake engine, and the first game's menu caption and
  "quit?" picture in a built `patch2.xp3`.
- **Confirmed in the first game:** the menu bar showed English and the "quit?" question showed the edited picture.
- **Next:** the items under "Not in this step", starting with `.csv` titles.

## Not in this step

- **`.csv` tables** such as music and scene titles: their columns differ per game, so they need a profile setting.
- **Strings built at run time** (`"「" + name + "」まで戻りますか?"`) and strings formatted with `.sprintf`.
- **`.tlg` images** (KiriKiri's own format): needs a TLG decoder and encoder.
- **Picture dialogs in other engines.**

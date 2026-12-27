---
title: Desktop app
parent: Guides
nav_order: 1
---

# Desktop app

VN Translator App does everything the `vnt` commands do, with pages and buttons instead, and adds editors for the
translations. It comes in the same zip as `vnt.exe`, and both work on the same projects.

## Start it

- **Open `app\vnt-app.exe`** in the folder you unzipped vnt into, such as `C:\Tools\vnt\app\vnt-app.exe`. To keep it
  at hand, right-click it and choose **Pin to Start**, or **Pin to taskbar** (on Windows 11, under **Show more
  options**).
- **From PowerShell:** `vnt app` opens it on the active project. See [app](commands/app.md).
- **Nothing to install:** it carries its own copy of .NET and of Windows' app framework (the Windows App SDK). It
  needs Windows 10 version 1809 or later.
- **If Windows warns** that it protected your PC, see [Troubleshooting](troubleshooting.md#installing).
- **Keep `app\` next to `vnt.exe`:** that's how the app finds vnt's settings and projects.
- **Updating from 0.7:** the app was in a `bin\` folder then. Delete it after unzipping the new release, and pin
  `app\vnt-app.exe` again if you had pinned the app.

## One set of projects

The app and `vnt.exe` read the same settings and the same `projects` folder, so you can switch between them at any
point.

- **A project created in one** shows in the other.
- **Opening a project in the app** makes it the active project, as `vnt use` does.
- **Lines saved in the app** are what `vnt import` reads, and the app shows what `vnt translate` wrote.
- **API keys** saved in either are used by both.
- **One at a time:** don't change a project from both at once, such as translating in the app while `vnt translate`
  runs. After changing files outside the app, select **Read again** on the page.

## The pages

The pane on the left lists your projects, then the open project's pages in the order you use them.

| Page | What it's for | Command |
|---|---|---|
| **Projects** | Every project as a card. **New project** starts one; right-click a card to delete a project | `projects`, `use`, `delete` |
| **New project** | Pick the game folder, or drop it on the window. The engine is recognized at once | `init` |
| **Overview** | The steps from checking the game to installing the patch, each with its state and the button for it, and the progress per script | `status` |
| **Check the game** | The game's archives, encryption and script types | `inspect` |
| **Unpack** | Extract the text, then write the files to translate | `unpack`, `export` |
| **Game context** | The game's story and characters from VNDB, for the AI model | `context` |
| **Translate** | Fill lines with an AI model: what to translate, the options, the estimate, batches | `translate` |
| **Edit** | The editors: lines, speaker names, glossary, brief and context, interface images, test patch | (the files) |
| **Review** | Problems in the translations, each with a button to its line, and the progress per script | `validate`, `status` |
| **Build and install** | Import, build the patch, install and uninstall, or all at once with **Build and install**; the test patches and the word-wrap check | `import`, `repack`, `install`, `uninstall` |
| **Project settings** | The game folder, word wrap and the AI model | `config` |
| **Settings** | The projects folder, API keys, and the version | `config workspace`, `config api-key` |

## Editing translations

The pages under **Edit** replace a text editor for the project's files.

- **Lines:** every line of every script in one list, with the selected line edited below it.
  - **Filters:** by script, speaker, status (machine, reviewed, untranslated, refused or failed, with problems, not
    saved) and text, which searches the Japanese, the English and the speaker.
  - **The list** shows each line's number in its script, counted from 1, and the English the game will show: the
    reviewed English when there is some, otherwise the translation. A line keeps its number in every filter.
  - **The editor:** the Japanese, with each `{placeholder}` as a button that puts it where the cursor is; the
    **Translation** and, beside it, the **Reviewed** English; and the line's problems, checked again as you type.
    For a line the AI step couldn't translate, it also says why (the line's `error`); saving English you wrote,
    reviewed or approved clears it.
  - **Reviewed:** your corrected English, kept beside the translation (such as the AI model's). The game shows it in
    place of the translation, and the line counts as reviewed. Empty it to go back to the translation. See
    [Reviewing a translation](translation-files.md#reviewing-a-translation).
  - **Approve and next:** marks a line the AI model wrote as checked, without changing it, and goes to the next one.
- **Speaker names:** each name with the number of lines it speaks, and a button to see those lines.
- **Glossary:** terms to translate the same way every time, with how many lines use each one and a link to them.
- **Brief and context:** `prompt.md`, `story.md` and `characters.md`, which the AI model reads with every request.
- **Interface images:** the pictures to translate, side by side with the game's. Edit one in an image editor and
  select **Check again**, or replace it with another picture.
- **Test patch:** the lines of the test patch (`repack --test`), to try vnt's English in the game.

| Key | In the line editor |
|---|---|
| Ctrl+Enter | Approve the line and go to the next |
| Ctrl+Down, Ctrl+Up | Go to the next or the line before, without approving |
| Enter | In the list: go to the English box you typed in last, Translation or Reviewed |
| Ctrl+S | Save |

### Saving

- **Changes wait for Save** or Ctrl+S, and the page counts them: "2 lines not saved".
- **Leaving the page or closing the window** with changes asks whether to save them.
- **A line you type, change, approve or give reviewed English becomes `reviewed`,** and `vnt translate` never
  replaces it unless you ask it to. Reviewed English is never replaced at all. A line you empty becomes
  `untranslated`.
- **While a translation runs,** Save waits for it to finish. Saving writes only the lines you changed, so the AI
  model's new lines are kept too.
- **Interface images** are saved as soon as you replace or restore one.

When you're done, **Build and install** reads your edits and builds the patch.

## Translating with an AI model

1. **Choose the model** on Project settings.
2. **Add its API key** on Settings, unless it's a model on your own machine.
3. **Translate:** choose what to translate and select **Translate**.

- **It goes on** when you leave the page, with its progress in the title bar. Other changes wait for it.
- **Cancel** keeps every line already translated, and **Translate** again carries on.
- **Closing the window** during a translation asks first.

More about the models, the brief and batches: [translate](commands/translate.md).

## Deleting a project

Right-click its card on Projects and choose **Delete…**, or use the last card on Project settings.

- **The patch first:** an installed patch is uninstalled, so the game is left as it was.
- **The Recycle Bin:** the project's folder goes there, so it can be restored. The game's folder isn't deleted.

From the command line: [`vnt delete`](commands/projects.md#vnt-delete).

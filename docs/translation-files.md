---
title: Translation files
parent: Guides
nav_order: 2
---

<!-- {% raw %} -->

# Translation files

What `vnt export` writes into the project's `translation` folder, and how to fill it in. The files are plain
JSON (UTF-8), so any text editor works. The [desktop app](desktop-app.md) edits them too, line by line, with the
placeholders and problems shown.

## One file per script

The lines of `scenario/ch01.ks` are in `translation/scenario/ch01.ks.json`:

```json
{
  "formatVersion": 1,
  "script": "scenario/ch01.ks",
  "units": [
    {
      "id": "scenario/ch01.ks#label12.0",
      "kind": "dialogue",
      "speaker": "春香",
      "source": "おはよう！{[l]}\n今日もいい天気だね。",
      "translation": "Morning!{[l]} What lovely weather again today.",
      "reviewed": "",
      "status": "reviewed",
      "context": { "order": 1, "label": "*label12" }
    }
  ]
}
```

| Field | What it is | Edit it? |
|---|---|---|
| `id` | The line's ID, used to match it with the game | No |
| `kind` | `dialogue`, `choice`, `title`, `name` or `system` | No |
| `speaker` | Who says the line, as the game shows it | No: translate names in `names.json` |
| `source` | The Japanese | No |
| `translation` | Your English, or the AI model's | **Yes** |
| `reviewed` | The English as a person reviewed it. When it's filled, the game shows it in place of `translation`; empty until then | **Yes** |
| `status` | Where `translation` stands: `untranslated`, `reviewed`, `machine` (written by AI), or `refused` and `failed` (AI couldn't). A line with `reviewed` text counts as reviewed | No: `import` sets it |
| `error` | Only on a line the AI step couldn't translate: why. Never shown in the game | No: vnt clears it |
| `context` | Where the line is in the script; for interface text, a `note` saying where it's shown | No |

Lines appear in the order the game shows them.

**Interface text** (`"kind": "system"`) comes from the game's menus, captions and message boxes, with a `note`
such as `menu item` or `message box`. Keep it short, and keep the `&` that marks a menu's shortcut key. See
[Menus and interface](interface.md).

**Unnamed speakers:** some games let a character speak without showing a name. Those lines have no `speaker`,
and their `note` says who speaks, such as `spoken by 徹, whose name the game doesn't show`. The game keeps showing no
name there.

**Choices** (`"kind": "choice"`) are the options of a menu the player picks from. In Shiina Rio games they come
from the system script `SRC_MAIN.SCN`: each option is one line, labelled with its menu (`menu 3`), and its `note`
shows the menu's other options, such as `Option 1 of 2: 実は彼女なんだ / ただの従妹だ`. Keep each to one line of at
most 44 characters.

## Writing translations

- **Placeholders:** text in braces, like `{[l]}`, is a code the game needs (a wait for a click, a font change,
  a pause). Keep every one of them in your translation. You can move them, but `import` skips a translation
  whose placeholders don't match the Japanese.
- **Line breaks:** you don't need any. vnt breaks lines to fit the message window when it builds the patch.
  Breaks you type (`\n` in JSON) are kept, for example in a poem.
- **Literal braces:** to show `{` or `}` in the game, write `{{` or `}}`. Not in Shiina Rio games, which can't
  show braces at all ([validate](commands/validate.md#shiina-rio-games) lists the characters they can't show).
- **Readings (ruby):** the Japanese may show a reading before a word, like `[よ]読む`. English doesn't need it;
  just translate the word.
- **Leave it empty** to keep a line in Japanese. Untranslated lines stay exactly as they were in the game.
- **AI translations** from [vnt translate](commands/translate.md) have the status `machine` and an `origin` that
  names the model. Edit them like any other line; `import` then marks them `reviewed`.

## Reviewing a translation

To correct a line and keep the first version beside it, such as the AI model's, write your English in `reviewed`
and leave `translation` as it is:

```json
"translation": "Morning! The weather's nice again today.",
"reviewed": "Morning!{[l]} What lovely weather again today.",
"status": "machine",
```

- **The game shows `reviewed`** when it's filled, and `translation` when it's empty. Empty it again to go back to
  the translation.
- **It counts as reviewed:** `vnt status` and the desktop app count the line as reviewed, whatever its `status`
  says about `translation`.
- **It's checked like a translation:** `import` and `validate` check the English the game shows, so the
  placeholders go in `reviewed` too.
- **The AI never changes it:** `vnt translate` doesn't send a line with reviewed text, and with
  `--retranslate --include-reviewed` it redoes only the `translation` beside it.
- **Older files** have no `reviewed` field. They work as before, and the field is added, empty, the next time vnt
  writes the file. You can also add it by hand to a line.
- **Quotes and backslashes:** they're JSON, so write `\"` for a double quote and `\\` for a backslash. Most
  editors with JSON support handle this for you.

## When the AI step can't translate a line

[vnt translate](commands/translate.md#refusals-and-failures) never puts an error into `translation`. It leaves the
line's `translation` empty (or keeps the English a person wrote) and says why in `error`:

```json
"translation": "",
"status": "failed",
"error": "Failed the checks after retries: its placeholders don't match the Japanese (missing {[l]}).",
```

- **What it can say:**
  - **Refused:** `The model refused (policy).`
  - **A note in place of English:** `The model answered "[Not translated]" in place of a translation.`, with the
    status `refused`.
  - **Failed the checks:** `Failed the checks after retries: …`, with the check that failed.
  - **The request failed:** `The request failed: …`, with the provider's error; the line's status stays as it was.
- **It goes away by itself:** when a later `vnt translate` translates the line, or when you write or review the
  line and run `vnt import`. The desktop app clears it when you save a line you wrote, reviewed or approved.
- **Finding the lines:** `vnt validate` lists each line with an `error`, with the reason, and the desktop app shows
  it above the line's placeholders.
- **Older files** have no `error` field, and a line without one has none.

## names.json

Speaker names, translated once and used everywhere they appear:

```json
{
  "formatVersion": 1,
  "names": [
    { "source": "春香", "translation": "Haruka", "lines": 812 },
    { "source": "？？？", "translation": "???", "lines": 40 }
  ]
}
```

- **`source`** is the name as the game shows it, and **`lines`** is how many lines that speaker has.
- **Most frequent first,** so the main characters come first.
- **Leave a name empty** to keep it in Japanese.
- **Names the game looks things up by:** some Shiina Rio games find a speaker's face or standing picture by the
  name. `repack` writes your translations into those tables too, so nothing else is needed.

## Interface pictures

`translation\images` holds a copy of each interface picture, at its path in the game (for Shiina Rio, one PNG
per piece of each `.S25` file). Edit the ones with Japanese in an image editor, keeping the name, size and
format; `import` takes the ones that changed. See [Menus and interface](interface.md#interface-pictures).

## The removed list

When a line's Japanese changes in a game update, or the line disappears, `vnt export` moves your old
translation to a `"removed"` list at the end of the file instead of deleting it. Copy what you can reuse into the
new line, then delete the entry when you're done with it.

## glossary.json

An optional file in the project folder (next to `project.json`, not in `translation`) for terms that must always
be translated the same way:

```json
{
  "formatVersion": 1,
  "terms": [
    { "source": "魔導書", "translation": "grimoire", "note": "Never \"magic book\"." }
  ]
}
```

`vnt validate` warns about a translated line whose Japanese contains a term when its translation doesn't use the
agreed English. `note` is for you; vnt doesn't read it.

## Working with others

- **Share the `translation` folder** (or the whole project folder). Everything is plain text, so it works with
  Git and other version control.
- **Don't edit the `store` folder:** that's vnt's own copy, updated by `import`.
- **Check before importing:** `vnt validate` reads the translation files as they are, without changing the
  project.

<!-- {% endraw %} -->

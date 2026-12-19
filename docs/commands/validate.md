---
title: validate
parent: Commands
nav_order: 9
---

# vnt validate

Checks the translation files for problems, without importing them.

```
vnt validate
```

Each line is checked as the game will show it: its `reviewed` English when it has some, otherwise its
`translation` ([Reviewing a translation](../translation-files.md#reviewing-a-translation)).

## Errors

Errors would show wrong in the game, or keep a line from being imported. `validate` exits with code 1 when
there are any.

- **Placeholders that don't match the Japanese:** a `{placeholder}` is missing, added or changed.
- **Text the game would misread,** such as characters it treats as formatting.
- **Speaker names the game can't show,** in `names.json`, for example names too long for the game.
- **Interface pictures in another format** than the game's original, in `translation\images`, or a PNG vnt can't
  read: the game couldn't read them (see [Menus and interface](../interface.md#interface-pictures)).

## KiriKiri games

- **An option of a list** (its `note` says "an option of a list"), such as an option of a settings menu or a key of
  the gamepad dialog, can't contain `:`: the game splits each option at its colons, so the rest of it would be lost.
  Use other words, or `：`.

## Shiina Rio games

These games can't show some characters, so `validate` reports each one as an error, and `repack` refuses the line:

| Characters | Why |
|---|---|
| `{` `}` | The game crashes |
| `$` | The game reads it as a code and loses the rest of the line |
| `_` | It starts the game's codes |
| The vertical bar | It isn't drawn correctly |
| `\` | It's drawn as `¥` |
| `*` `+` `@` `~` `[` `]` | The game leaves them out |
| `é` and other letters outside Shift-JIS | The game reads only Shift-JIS |

- **Line starts:** a line can't start with `;`, even after spaces (the game skips it as a comment), or with `【`
  (a speaker name).
- **Converted for you:** curly quotes, `…` and `—` become `"`, `'`, `...` and `--`. In the game's font they would be
  drawn twice as wide as the letters around them.
- **Speaker names** must be 18 bytes at most (18 plain letters, or 9 Japanese ones), the most the name plate
  shows. Longer names come out garbled or not at all, and much longer ones crash the game. A game that also looks
  speakers up by name, such as the table that picks each speaker's face, has room for 31 or 35 bytes there;
  `validate` reports a name that doesn't fit.
- **Choices** are one line of at most 44 characters, which fits the menu box.
- **Interface text** (menu bar, message boxes) is one line, no longer than the Japanese in bytes: its `note` says
  how many characters fit (see [Menus and interface](../interface.md#shiina-rio-a-limit-for-each-line)).
- **Long lines** aren't warnings: `repack` splits them into more messages (see
  [Word wrap](../word-wrap.md#shiina-rio-games)), and `validate` counts them.

## SystemNNN games

The patch switches these games to their single-byte mode, which draws English well but shows only plain ASCII
(see [Word wrap](../word-wrap.md#systemnnn-games)). `validate` reports as an error:

| Characters | Why |
|---|---|
| `#` | It starts the game's codes, so the game can't show it. Write "number" or "No." instead |
| `é`, `★`, full-width and Japanese characters | The game draws them as garbage |

- **Converted for you:** curly quotes, `…`, `—` and `–` become `"`, `'`, `...`, `--` and `-`.
- **Speaker names** follow the same rule.
- **Choices** are one line of at most 48 characters: the game shows each option on one row of the message window.
- **Settings texts and music titles,** such as `init2/backlog.fxf#barMessage` and `nya/listenbgmlist.xtx#1`, are one
  word of at most 127 characters, with no space or comma: the game reads such a text only up to the first. Join
  words with `_`.

## Warnings

Warnings are worth a look but don't stop anything:

- **Lines `vnt translate` couldn't translate:** a line with an `error`, with the reason (refused, failed the checks,
  or the request failed). The summary says how many there are. Run `vnt translate` to try them again, or translate
  them yourself and run `vnt import`. See
  [Translation files](../translation-files.md#when-the-ai-step-cant-translate-a-line).
- **A note in place of the English:** the English is only a note such as `[Not translated]` or `[Omitted]`, which
  the game would show. `vnt translate` translates such a line again when the AI step wrote it.
- **Too long for the message window:** a line needs more rows than the window shows, even drawn at the smallest
  allowed size. Shorten it, or see [Word wrap](../word-wrap.md#lines-too-long-for-the-window).
- **Glossary terms not used:** the Japanese has a term from the project's `glossary.json`, but the translation
  doesn't use the agreed English. See [Translation files](../translation-files.md#glossaryjson).
- **A sprite viewer name translated two ways:** the viewer shows one English for each name, the first one, so
  pick one (see [Menus and interface](../interface.md#kirikiri-the-sprite-viewers-names)).
- **Interface pictures of another size** than the original: the game may cut them off or place them wrong.
- **Pictures that aren't the game's,** in `translation\images`: a copy renamed or moved, which `import` ignores.

## Example

```
Project: SomeVN
error: scenario/ch01.ks#label12.0: placeholders don't match the Japanese: …
warning: scenario/ch02.ks#label40.3: needs 4 lines even drawn at 80%, but the message window shows 3

Checked 1,200 translated lines: 1 error, 1 warning.
Not translated yet: 49,304 lines and 30 speaker names.
5 lines too long for the message window at the normal size will be drawn smaller to fit.
```

For a game whose long lines are split into more messages, the last line reads instead:

```
1 line too long for the message window will be split into several messages, one click each.
```

Each problem names the line by its `id`, so you can search for it in the translation files. Problems with
pictures name the picture, such as `images/uipsd/dialog@終了しますか%layer.png`, and the count of checked lines
adds `and 3 edited images`.

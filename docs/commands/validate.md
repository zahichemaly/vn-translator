---
title: validate
parent: Commands
nav_order: 7
---

# vnt validate

Checks the translation files for problems, without importing them.

```
vnt validate
```

## Errors

Errors would show wrong in the game, or keep a line from being imported. `validate` exits with code 1 when
there are any.

- **Placeholders that don't match the Japanese:** a `{placeholder}` is missing, added or changed.
- **Text the game would misread,** such as characters it treats as formatting.

## Warnings

Warnings are worth a look but don't stop anything:

- **Too long for the message window:** a line needs more rows than the window shows, even drawn at the smallest
  allowed size. Shorten it, or see [Word wrap](../word-wrap.md#lines-too-long-for-the-window).
- **Glossary terms not used:** the Japanese has a term from the project's `glossary.json`, but the translation
  doesn't use the agreed English. See [Translation files](../translation-files.md#glossaryjson).

## Example

```
Project: SomeVN
error: scenario/ch01.ks#label12.0: placeholders don't match the Japanese: …
warning: scenario/ch02.ks#label40.3: needs 4 lines even drawn at 80%, but the message window shows 3

Checked 1,200 translated lines: 1 error, 1 warning.
Not translated yet: 49,304 lines and 30 speaker names.
5 lines too long for the message window at the normal size will be drawn smaller to fit.
```

Each problem names the line by its `id`, so you can search for it in the translation files.

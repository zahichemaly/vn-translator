---
title: config
parent: Commands
nav_order: 12
---

# vnt config

Changes a setting.

```
vnt config <setting> [<value>...]
```

| Setting | Value | What it changes |
|---|---|---|
| `game` | a folder | The active project's game folder, if the game moved |
| `workspace` | a folder | Where new projects are stored |
| `wrap` | `auto` or `off` | Detects word-wrap settings from the game again, or turns word wrap off |
| `wrap-width` | a number | The message window's text width, as measured with `vnt repack --wrap-test` |
| `wrap-min-scale` | 50 to 100 | The smallest size, in percent, that lines too long for the window may be drawn at. 100 never shrinks |
| `model` | none, or the provider and model | The AI model `vnt translate` uses |
| `api-key` | none, or a provider | Saves, lists or removes an AI provider's API key |

`game`, `wrap`, `wrap-width`, `wrap-min-scale` and `model` change the active project, or the one named with
`--project`. `workspace` and `api-key` are settings of vnt itself.

## game

```powershell
vnt config game "E:\Games\SomeVN"
```

```
Game folder for 'SomeVN' set to E:\Games\SomeVN
```

You get a warning if the new folder doesn't look like a game of the project's engine.

## workspace

```powershell
vnt config workspace "D:\VN Projects"
```

```
Projects are now stored in D:\VN Projects
The 2 projects in C:\Tools\vnt\projects weren't moved. Move their folders here to keep using them.
```

Existing projects aren't moved. Move their folders yourself if you want to keep using them.

## wrap

```powershell
vnt config wrap auto
vnt config wrap off
```

- **`auto`** reads the message window's settings from the game again and replaces the current ones, including a
  width you set by hand.
- **`off`** turns word wrap off: translations go into the game exactly as written, with only the line breaks
  you typed.

## wrap-width

```powershell
vnt config wrap-width 612
```

```
Word wrap: 612 px with fonts/font8_24.tft at 24 px (pitch -2), up to 3 lines
```

The width is in pixels or in columns, whichever the project measures in; `vnt repack --wrap-test` tells you
which and how to work it out. See [Word wrap](../word-wrap.md#checking-the-width-in-the-game).

Setting it also records that the width was checked in the game, so `vnt translate` stops warning that it wasn't.
If the detected width was already right, set it to the same number.

## wrap-min-scale

```powershell
vnt config wrap-min-scale 80
```

```
Word wrap: 612 px with fonts/font8_24.tft at 24 px (pitch -2), up to 3 lines, longer ones drawn down to 80%
```

Lines that need more rows than the message window shows are drawn smaller, down to this size, so they fit. See
[Word wrap](../word-wrap.md#lines-too-long-for-the-window).

`wrap-width` and `wrap-min-scale` need word wrap to be on. If it's off, turn it on first with
`vnt config wrap auto`.

## model

Chooses the AI model that [translate](translate.md) uses. Without values, it asks:

```
vnt config model
```

```
Choose the provider:
  1. Anthropic (Claude)
  2. OpenAI (GPT)
  3. Local model (an OpenAI-compatible server on this machine)
Number: 1
No Anthropic API key yet. Paste it: ********
Saved, encrypted for your Windows account.
Models on your account (newest first):
  1. Claude Opus 5.5    claude-opus-5-5    1M context    $4 / $20 per million tokens (input / output)
  …
Number: 1
Saved: Claude Opus 5.5 (claude-opus-5-5).
Price: $4 / $20 per million tokens (input / output).
```

- **The list comes from the provider,** so new models appear without updating vnt. vnt only knows the prices of
  common models; others show "price unknown".
- **A local model** asks for the server's address (LM Studio's `http://localhost:1234/v1` is suggested) and the
  model's context size in tokens.
- **For scripts,** set it directly:

  ```powershell
  vnt config model anthropic claude-opus-5-5
  vnt config model openai <model id>
  vnt config model local http://localhost:1234/v1 <model name>
  ```

- **Saved in** the `translation` section of the project's `project.json`, with the model's limits and price.
  Running it again changes the model and keeps your other translation settings.

Translating with Anthropic, OpenAI and local models arrives in the next updates of vnt. Until then the choice is
saved, and `vnt translate` says the provider isn't supported yet.

## api-key

Cloud providers need an API key, created in the Anthropic Console or on the OpenAI platform. Local models need
none.

```
vnt config api-key anthropic
```

```
Paste your Anthropic API key: ********
Saved, encrypted for your Windows account.
```

- **Never on the command line:** vnt asks for the key and doesn't show it, so it doesn't end up in your shell's
  history. In a script, pipe it in: `Get-Content key.txt | vnt config api-key anthropic`.
- **Where it's kept:** `%LOCALAPPDATA%\vnt\keys.json`, encrypted for your Windows account. A copy of the file is
  useless on another account or PC, and keys never go into project folders.
- **Which keys are set:** `vnt config api-key` lists the providers, showing only the last 4 characters.
- **Removing one:** `vnt config api-key anthropic --remove`.
- **Environment variables win:** `ANTHROPIC_API_KEY` or `OPENAI_API_KEY`, when set, are used instead of the saved
  key.

## Settings without a command

The font, font size, letter spacing and the number of rows are edited in the `wrap` section of the project's
`project.json`. See [Word wrap](../word-wrap.md#the-settings).

The `translation` section has more settings for `vnt translate`:

| Setting | Meaning | Default |
|---|---|---|
| `batchLines` | Lines sent in one request | 60 |
| `contextLines` | Earlier lines sent with each request, for continuity | 8 |
| `concurrency` | Requests sent at once | 4, or 1 for a local model |
| `maxCost` | Stop a run before its cost goes over this many dollars | none |
| `prices` | `input` and `output` dollars per million tokens, for models vnt has no price for | from vnt's table |

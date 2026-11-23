---
title: translate
parent: Commands
nav_order: 5
---

<!-- {% raw %} -->

# vnt translate

Fills the empty lines of the translation files with an AI model, a scene at a time, so you review and edit
instead of starting from nothing.

```
vnt translate [options]
```

> **Coming next:** translating with Claude, GPT and local models arrives in the next updates of vnt. This version
> has the command, the model choice, API keys and the translation brief; `vnt translate --show-prompt` already
> shows exactly what will be sent.

| Option | Meaning |
|---|---|
| `--names` | Translate the speaker names still empty in `names.json`, to review before any lines |
| `--scripts <pattern>` | Only these scripts, by path or file name; comma-separated, `*` and `?` allowed |
| `--limit <lines>` | At most this many lines, for trials and for comparing models |
| `--model <id>` | Use another model of the same provider for this run, without changing the setting |
| `--retranslate` | Also redo lines an earlier run translated |
| `--include-reviewed` | With `--retranslate`: also replace lines a person wrote or reviewed |
| `--no-cache` | Ask the model again instead of reusing saved answers |
| `--show-prompt` | Print the instructions and the first request, and send nothing |

## Before the first run

1. **Choose a model:** `vnt config model` ([config](config.md#model)). If you haven't, `vnt translate` asks
   for one when you run it in a terminal.
2. **Check the word wrap in the game** ([Word wrap](../word-wrap.md#checking-the-width-in-the-game)). The model is
   told how long a line may be, and that comes from the message window's width.
3. **Translate the names first:** `vnt translate --names`, then review `names.json`, so every line uses the same
   names.
4. **Edit the translation brief,** `prompt.md` in the project folder (see below).
5. **Read what will be sent:** `vnt translate --show-prompt`.
6. **Try a little:** `vnt translate --limit 50`, read the result, adjust `prompt.md`, then run the rest.

## What it does

1. **Picks the lines to fill:** empty ones only, unless you ask for more. Lines a person wrote are never replaced
   unless you add `--retranslate --include-reviewed`.
2. **Sends a scene at a time,** up to 60 lines per request, with the 8 lines before them for continuity.
3. **Checks every answer:** each line is there once, isn't empty, keeps its `{placeholders}`, follows the game's
   rules, and fits the message window.
4. **Asks again** with the reason when a line fails a check, up to two times. A line too long for the window gets
   one request for a shorter version.
5. **Saves after every request,** so stopping it (Ctrl+C) loses at most the requests in flight. Running it again
   carries on with the lines still empty.

Each filled line gets the status `machine` and records which model wrote it. When you edit one and run
`vnt import`, it becomes `reviewed`.

```
Project: SomeVN
Translating with claude-opus-5-5. The script's text is sent to Anthropic.
[1/12] scenario/ch01.ks *label12: 60 translated ($0.21 so far)
…
Translated 698 of 700 lines in 13 requests.
1 line was refused by the model and left empty (status "refused"):
  scenario/ch04.ks#label80.3
Cost: about $2.41 (412,000 input tokens (380,000 from the provider's cache), 96,000 output tokens).
Next: read the results in the translation folder, then run vnt import
```

## Refusals and failures

- **Refused:** when the model declines a request, vnt splits it to find the lines that cause it, so the rest of
  the scene is still translated. Those lines stay empty with the status `refused`, for you or another model.
- **Failed:** lines that still fail the checks after the retries stay empty with the status `failed`.
- **Errors:** a busy or rate-limited provider is waited for and asked again. Other errors stop the run;
  everything translated so far is already saved.

## The translation brief (prompt.md)

`prompt.md` in the project folder is what a lead translator would hand a team: tone, honorifics, how each
character speaks. vnt creates it from a template at `vnt export`, and sends it with every request.

- **Edit it freely.** Text inside `<!-- -->` comments is a note for you and isn't sent.
- **Your own template:** a `prompt-template.md` next to `vnt.exe` is used instead of the built-in one for new
  projects.
- **What vnt adds itself,** so you can't break it by editing:
  - the game's story and characters, from `context/story.md` and `context/characters.md` when you write them
  - the translated speaker names and your `glossary.json` terms
  - its own rules: keep placeholders, no line breaks, the line length, and the answer format
- **After editing,** new lines use the new brief. `--retranslate` redoes lines an earlier run translated.

## Cost and privacy

- **Cost:** shown as it runs, from the provider's token counts and the model's price. Set `maxCost` in the
  `translation` section of `project.json` to stop a run before it costs more.
- **Saved answers:** answers are kept in the project's `cache` folder, so running the same request again costs
  nothing. `--no-cache` asks again.
- **Privacy:** with a cloud provider, the script's text is sent to it, and vnt says so before the first request.
  With a local model, nothing leaves your machine.

<!-- {% endraw %} -->

---
title: translate
parent: Commands
nav_order: 6
---

<!-- {% raw %} -->

# vnt translate

Fills the empty lines of the translation files with an AI model, a scene at a time, so you review and edit
instead of starting from nothing. It works with Claude (Anthropic), GPT (OpenAI), or a model running on your own
machine (LM Studio, Ollama and other OpenAI-compatible servers).

```
vnt translate [options]
```

| Option | Meaning |
|---|---|
| `--names` | Translate the speaker names still empty in `names.json`, to review before any lines |
| `--scripts <pattern>` | Only these scripts, by path or file name; comma-separated, `*` and `?` allowed |
| `--limit <lines>` | At most this many lines, for trials and for comparing models |
| `--model <id>` | Use another model of the same provider for this run, without changing the setting |
| `--retranslate` | Also redo lines an earlier run translated |
| `--include-reviewed` | With `--retranslate`: also replace lines a person wrote or reviewed |
| `--no-cache` | Ask the model again instead of reusing saved answers |
| `--estimate` | Show the expected tokens and cost (or time, for a local model), without translating |
| `--check` | Send one short request to test the provider, the model and the answer format |
| `--batch` | Use the provider's batch API: about half the price, results within 24 hours. Run it again to collect |
| `--batch-status` | Show how far the submitted batch is, without collecting it |
| `--show-prompt` | Print the instructions and the first request, and send nothing |

## Before the first run

1. **Choose a model:** `vnt config model` ([config](config.md#model)). If you haven't, `vnt translate` asks
   for one when you run it in a terminal, and for the API key if it has none.
2. **Check the word wrap in the game** ([Word wrap](../word-wrap.md#checking-the-width-in-the-game)). The model is
   told how long a line may be, and that comes from the message window's width.
3. **Get the game's story and characters:** `vnt context search` ([context](context.md)). In a terminal,
   `vnt translate` offers to do this when you have none.
4. **Translate the names first:** `vnt translate --names`, then review `names.json`, so every line uses the same
   names.
5. **Edit the translation brief,** `prompt.md` in the project folder (see below).
6. **Look before you spend:** `vnt translate --show-prompt` shows what will be sent; `--estimate` what it will
   cost; `--check` whether the model answers properly.
7. **Try a little:** `vnt translate --limit 50`, read the result, adjust `prompt.md`, then run the rest.

## What it does

1. **Picks the lines to fill:** empty ones, and lines an earlier run filled with a note such as `[Not translated]`
   in place of English, unless you ask for more. Lines a person wrote are never replaced
   unless you add `--retranslate --include-reviewed`. A line's `reviewed` English is never replaced at all: with
   those options, only the `translation` beside it is redone, and the game still shows the reviewed English.
2. **Sends a scene at a time,** up to 60 lines per request, with the 8 lines before them for continuity. Local
   models with small context windows get fewer.
3. **Checks every answer:** each line is there once, isn't empty, keeps its `{placeholders}`, follows the game's
   rules, and fits the message window. The model also copies the start of each line's Japanese before its
   English, which keeps it on the right line. If it drifts onto the next line anyway (usually after splitting a
   long line in two), vnt sees it.
4. **Asks again** with the reason when a line fails a check, up to two times. A line too long for the window gets
   one request for a shorter version.
5. **Saves after every request,** so stopping it (Ctrl+C) loses at most the requests in flight. Running it again
   carries on with the lines still empty.

**Quotation marks:** a line that is one 「…」 or 『…』 quotation is sent without the brackets, and vnt puts
quotation marks around the English itself. Every spoken line gets the same style, and the model never has to
write them. Choose the style with `quotes` in the `translation` section of `project.json`: `straight` ("…", the
default), `curly` (“…”, if the game's font has them) or `off`. A quote inside such a line gets single quotes
('…' or ‘…’), so the marks never double up: when the model writes double ones there, vnt turns them into single.

Each filled line gets the status `machine` and records which model wrote it. When you edit one and run
`vnt import`, it becomes `reviewed`. To keep the model's line beside your correction, write yours in the line's
`reviewed` field instead ([Reviewing a translation](../translation-files.md#reviewing-a-translation)).

```
Project: SomeVN
Translating with claude-opus-5-5. The script's text is sent to Anthropic.
[1/12] scenario/ch01.ks *label12: 60 translated ($0.21 so far)
…
Translated 698 of 700 lines in 13 requests.
1 line was refused by the model and left empty (status "refused", and "error" says why):
  scenario/ch04.ks#label80.3
Cost: about $2.41 (412,000 input tokens (380,000 from the provider's cache), 96,000 output tokens).
Next: read the results in the translation folder, then run vnt import
```

## Refusals and failures

Only English goes into `translation`. When vnt can't translate a line, it leaves `translation` empty and writes
the reason into the line's `error` field ([Translation files](../translation-files.md#when-the-ai-step-cant-translate-a-line)).

- **Refused:** when the model declines a request, vnt splits it to find the lines that cause it, so the rest of
  the scene is still translated. Those lines stay empty with the status `refused`, for you or another model.
- **Notes in place of English:** a model sometimes answers with a note such as `[Not translated]`, `[Omitted]` or
  `[Content removed]` instead of declining. vnt treats such a line as refused. When most of an answer is notes,
  the whole request counts as refused and is split like one. English that only contains brackets, such as
  `[Phone rings]` or a line whose Japanese is itself in brackets, is translated as usual.
- **Claude's fallback:** with Claude models, Anthropic retries a refused request on another Claude model when it
  can. The summary says how many lines a fallback model wrote, and each line's `origin` names its model.
- **Failed:** lines that still fail the checks after the retries stay empty with the status `failed`.
- **Errors:** a busy or rate-limited provider is waited for and asked again. Other errors stop the run;
  everything translated so far is already saved, and the unfinished lines of the failed request get the error.
  With `--batch`, a request the batch didn't answer is asked again normally; if that fails too, its lines say
  both.
- **Running it again** picks up the empty lines, and any line an earlier run filled with such a note. A line that's
  then translated loses its `error`. So does a line you write or review yourself, once you run `vnt import` (the
  desktop app clears it when you save).
- **Finding them later:** `vnt validate` lists each line with an `error` as a warning, with the reason, and says
  how many there are.

```json
{
  "id": "scenario/ch04.ks#label80.3",
  "source": "……",
  "translation": "",
  "status": "refused",
  "error": "The model answered \"[Not translated]\" in place of a translation.",
  "context": { "order": 3, "label": "*label80" }
}
```

## Estimate, check and batch

```powershell
vnt translate --estimate
```

```
Estimate for 24,538 lines in 866 requests with claude-opus-5-5:
  Input:  about 1,871,913 tokens, 727,465 of them the instructions read from the cache (counted by Anthropic)
  Output: about 1,213,281 tokens (estimated; it gets more accurate once a run has translated some lines)
  Cost:   about $28.99, or about $14.49 with --batch, at $4 / $20 per million tokens (input / output)
```

- **`--estimate`:** with Claude and a key, Anthropic's free token counter counts the instructions and a few sample
  requests. The output size is a guess until a run has measured it. For a local model, it shows the time instead,
  once a run has measured the model's speed.
- **`--check`:** sends two short lines and reports whether the model answered, which model it was, and whether it
  kept the answer format and the placeholders. Use it after choosing a local model.
- **`--batch`:** submits every request at once to Anthropic's or OpenAI's batch API, at about half the price.
  Batches usually finish within an hour and at most 24 hours. Run `vnt translate --batch` again to collect them;
  lines whose answers had problems are then asked again normally. Local servers have no batch mode.

## Local models

1. Start the server, for example LM Studio's (`http://localhost:1234/v1`) with a model loaded.
2. `vnt config model`, choose **Local model**, enter the address, pick the model and its context size.
3. `vnt translate --check` to see that it follows the answer format.

Nothing leaves your machine. Instruction-following models do best; smaller ones translate worse and slower. A
server that can't do JSON-schema answers is asked without it; if answers still break, set
`"structuredOutput": "json"` in the `translation` section of `project.json`.

## The translation brief (prompt.md)

`prompt.md` in the project folder is what a lead translator would hand a team: tone, honorifics, how each
character speaks. vnt creates it from a template at `vnt export`, and sends it with every request.

- **Edit it freely.** Text inside `<!-- -->` comments is a note for you and isn't sent.
- **Your own template:** a `prompt-template.md` next to `vnt.exe` is used instead of the built-in one for new
  projects.
- **What vnt adds itself,** so you can't break it by editing:
  - the game's story and characters, from `context/story.md` and `context/characters.md`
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

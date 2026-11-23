# Phase 7 — AI translation (plan)

**Status:** milestones 7.1–7.5 built (2026-11-23), tested offline against the APIs' documented answers; not yet
run against the live services. The real-game trial (7.6) is next; see [Built in 7.1](#built-in-71) and
[Built in 7.2–7.5](#built-in-7275). This expands the
"AI translation (planned)" section of [PLAN.md](PLAN.md) with what phases 1–6 built and what the test games
showed.

## Goal

`vnt translate` fills the empty lines of the translation files with an AI model, so translators review instead
of starting from nothing. The model can be:
- **Claude**, through Anthropic's API
- **GPT**, through OpenAI's API
- **a local model on your own machine**, behind an OpenAI-compatible server (Ollama, LM Studio, llama.cpp,
  vLLM, koboldcpp)

The result goes through the same `validate → import → repack → install` path as human translations.

## Approach: one translator with rich context

Phase 7 builds **one translator**: each request translates a scene's lines, and the model gets the context a
human translator would have.

| Context | Where it comes from | What it fixes |
|---|---|---|
| **Golden prompt** (`prompt.md`) | A template vnt creates; you edit it | Tone, honorifics, how each character talks, the house style |
| **Characters** (`context/characters.md`) | VNDB, or written by hand | Name readings, gender (he/she), roles and relationships |
| **Story** (`context/story.md`) | VNDB, or written by hand | What the game is about |
| **Speaker names** (`names.json`) | Already exists; VNDB fills in readings | The same name everywhere |
| **Glossary** (`glossary.json`) | Already exists | The same term everywhere |
| **The scene** | Whole scenes per request, plus the lines before | Who is talking to whom, continuity |

**Why this first:** the biggest quality factors for visual-novel translation are, in order:
1. context (whole scenes, who speaks)
2. consistent names, terms and voices
3. the model
4. a review pass

This approach covers the first three. Extra roles (a reader that summarizes scenes, a reviewer that checks each
translation against the Japanese) come later as separate steps; see [Later: more roles](#later-more-roles).

### Done when

1. **Each kind of provider works:** a test script is filled by a Claude model, a GPT model and a local model,
   each chosen with `vnt config model` from the provider's own model list, with the cloud keys saved encrypted.
2. **Lines survive the checks:** every filled line keeps its placeholders and passes `vnt validate`'s errors.
3. **Re-runs are safe:** a re-run skips finished lines, never overwrites reviewed ones, and an interrupted run
   resumes where it stopped.
4. **Refusals don't stop a run:** they're marked `refused` and listed.
5. **Estimates are useful:** for cloud models, `--estimate` lands within about 25% of the real cost of a trial
   run. For a local model, it estimates the time.
6. **The golden prompt works:** editing `prompt.md` changes the output, and `--show-prompt` prints exactly what
   is sent.
7. **VNDB context works:** for both test games, `vnt context` writes the character and story files and fills
   `names.json` with the right readings.
8. **The game shows it:** the first test game's first scenario (`1_01.ks.scn`, 983 lines) is translated,
   repacked, and shown in the game, wrapped correctly.

## What phases 1–6 already provide

| Piece | Where | Used for |
|---|---|---|
| `Status` (`untranslated`, `machine`, `reviewed`, `refused`, `failed`) and `Origin` on every line | Core models | Which lines to fill; recording which model wrote what |
| Scene labels and line order | `TextUnit.Context` | Batching whole scenes; context lines |
| Translation files as the working copy | `translation/*.json` | The AI writes where translators edit |
| `names.json`, `glossary.json` | Project folder | Consistent names and terms in prompts |
| `{placeholder}` checks, `CheckTranslation` | `Placeholders`, script formats | Rejecting broken AI output |
| Word wrap and shrinking at `repack` (`TextFitter`) | Core | The AI writes plain sentences; vnt knows when a line won't fit even shrunk |
| `import` turning edited `machine` lines into `reviewed` | Importer | Tracking human review |
| Async commands, atomic file writes | CLI, `JsonFiles` | Long runs, safe interruption |

**The test games' numbers:**
- **First game:** 50,286 dialogue lines and 87 choices (about 878,000 Japanese characters).
- **Second game:** 17,394 lines and 23 choices.

Both are adult titles, so refusals will happen.

## Decided

| Question | Decision (2026-11-23) |
|---|---|
| HTTP code or official SDKs | **Our own HTTP code** (see below) |
| Default model | **None.** You pick the provider, then a model from that provider's own list, which vnt fetches with your key. A local server is one of the providers (see [Choosing a model](#choosing-a-model)) |
| Model list | **Fetched from the providers**, never kept in vnt. Only a small, dated price table is built in, since the APIs don't report prices |
| Where API keys are kept | **`%LOCALAPPDATA%\vnt\keys.json`**, encrypted for your Windows account (see [API keys](#api-keys)) |
| Honorifics in the golden prompt template | **Kept** as in the Japanese (`Haru-san`, `Onee-chan`). Change it in `prompt.md` per project |
| Local test setup | **LM Studio** (`http://localhost:1234/v1`); the model is chosen at milestone 7.4 |
| How far to build first (2026-11-23) | **Milestone 7.1,** then a review of the design before any real provider is added |
| Something missing at `vnt translate` (2026-11-23) | **Guide in a terminal, hint when scripted:** it asks for a missing model or key on the spot and continues; with redirected input it stops with the command to run |
| Word wrap never checked in the game (2026-11-23) | **Warn and continue.** `vnt config wrap-width` records that the width was checked (`wrap.calibrated`) |
| Speaker names VNDB doesn't cover (2026-11-23) | **A separate step:** `vnt context fetch` fills only VNDB's names; `vnt translate --names` translates the rest for review before any lines |
| Glossary (2026-11-23) | **Hand-written** `glossary.json` for Phase 7; automatic term finding comes with the later terminology role |

## Own HTTP code

The project rule so far: the shipped program uses only the .NET standard library.

| | **Own HTTP code** (`HttpClient` + System.Text.Json) | **Official SDKs** (Anthropic and OpenAI .NET packages, in `Vnt.Translation` only) |
|---|---|---|
| Project rule | Kept | Broken for one project |
| Single-file, trimmed exe | No risk | Needs checking for trimming warnings and size |
| Local servers | One OpenAI-compatible client covers OpenAI and every local server, quirks included | The OpenAI SDK can point at a local server, but the quirks (no JSON schema, thinking text) still need our own handling |
| Work to write | Request/response shapes for two APIs, retries, batch polling, OpenAI's file upload for batches | Thin adapters |
| API changes | We follow them. Recent examples: newer Claude models reject `temperature`; refusal handling and fallbacks were added | The SDKs follow them; we update a package |

**Why our own HTTP code:**
- **It keeps the rule and the single exe.**
- **Local servers favour it:** their differences have to be handled in our code either way.
- **The surface is small:** one message call, token counting, and the batch create/poll/results endpoints.
- **Breakage is contained:** all provider code lives in two classes with recorded-response tests, so an API
  change breaks a test, not the pipeline.
- **Revisit if drift gets costly:** switching to the SDKs later only touches those two classes.

## Choosing a model

There's no default model, and vnt keeps no list of models to maintain. The project has none until you pick one,
and `vnt translate` asks for it first. You pick the provider, then a model from that provider's own list, which
vnt fetches with your key.

```
vnt config model

Choose the provider:
  1. Anthropic (Claude)
  2. OpenAI (GPT)
  3. Local model (an OpenAI-compatible server on this machine)
Number: 1
No Anthropic API key yet. Paste it: ********
Saved, encrypted for your Windows account.
Models on your account (newest first):
  1. Claude Fable 5.2    claude-fable-5-2    1M context   $8 / $40 per million tokens (input / output)
  2. Claude Opus 5.5     claude-opus-5-5     1M context   $4 / $20
  3. Claude Sonnet 5.5   claude-sonnet-5-5   1M context   $2 / $10
  …
Number: 2
Saved: Claude Opus 5.5 (claude-opus-5-5).
```

With a local model:

```
Number: 3
Server URL [http://localhost:1234/v1]:
Models on the server:
  1. …
Number: 1
Context size in tokens [8192]: 16384
Checking the model… it answered in the expected format.
Saved: … at http://localhost:1234/v1
```

**Where the lists come from:**

| Provider | Request | What vnt gets |
|---|---|---|
| Anthropic | `GET /v1/models` | The models your account can use, newest first, with display name, context window, max output and capabilities (JSON-schema output, thinking, which `effort` levels exist) |
| OpenAI | `GET /v1/models` | IDs and creation dates only. vnt hides models that can't translate (embeddings, speech, images, moderation) and offers "Show all" |
| Local server | `GET /v1/models` | The models loaded on the server |

- **What vnt saves with the choice** (in `project.json`):
  - **The model:** its ID and display name.
  - **Its limits:** context window and max output.
  - **Its capabilities** (Claude).
  - **Its price.**

  `vnt translate` uses these without fetching the list again. Running `vnt config model` again refreshes them.
- **Requests follow the model:**
  - **Claude:** vnt sets JSON-schema output, thinking and `effort` from what the model reports, so a new Claude
    model needs no vnt update.
  - **OpenAI and local models:** vnt sends safe defaults. When a model rejects a parameter, vnt says which one.
- **Prices:** the APIs don't report them.
  - **Built in:** vnt ships a small, dated price table for known models and copies the price into the project
    when you choose.
  - **Unknown models:** they show "price unknown". `--estimate` then shows tokens only, unless you add the price
    to `project.json`.
- **A missing key:** vnt asks for it right there, without echo, and saves it the same way `vnt config api-key`
  does.
- **Local model:**
  - **Server:** vnt suggests LM Studio's address for the URL (`http://localhost:1234/v1`), the server used for testing.
  - **Model:** you pick it from the server's list.
  - **Context size and check:** vnt asks for the context size, then sends one short test request (the same as
    `--check`).
- **A retired model:** when the saved model no longer exists, `vnt translate` says so and asks you to choose
  again.
- **Offline, or no list:** you can type a model ID by hand.
- **For scripts:**
  - **A cloud model:** `vnt config model anthropic <id>` or `vnt config model openai <id>` sets it directly.
  - **A local model:** `vnt config model local <url> <model>`.
  - **Without a terminal:** `vnt translate` with no model stops with that hint instead of showing the list.
- **For one run:** `vnt translate --model <id>` uses another model from the same provider, without changing the
  setting.
- **The Claude models today** (Anthropic's list, cached 2026-11-03):
  - **Opus 5.5:** strong at a moderate price. Thinking is always on, and `effort` controls its depth (default
    `medium`).
  - **Fable 5.2:** the most capable, at twice the price.
  - **Sonnet 5.5:** cheaper.
  - **Haiku 5.5:** the cheapest, suited to drafts.
- **Comparing before a long run:** translate the same 50 lines with a few models (`--limit 50 --model <id>`),
  read them side by side, then choose the model for the whole game.

## Architecture

A new project, `Vnt.Translation`, knows nothing about game engines; `Vnt.Cli` references it.

```
src/Vnt.Translation/
  TranslationSettings.cs      the "translation" section of project.json
  TranslationRunner.cs        selects lines → plans batches → calls the provider → checks → writes files
  BatchPlanner.cs             groups lines by script and scene, adds context lines, sizes batches to the model
  PromptBuilder.cs            golden prompt + game context + names + glossary + vnt's rules; byte-for-byte stable
  DefaultPrompt.md            the golden prompt template, built into vnt.exe
  ResponseChecker.cs          IDs, placeholders, format and length checks; decides what to retry
  TranslationCache.cs         cache/: request hash → response, so re-runs don't pay twice
  CostEstimator.cs            token counts × prices; time for local models
  ModelChooser.cs             vnt config model: provider, the provider's model list, key, saved model info
  Prices.json                 the small, dated price table for known models, built into vnt.exe
  ITranslationProvider.cs
  Providers/
    AnthropicProvider.cs        Messages API, token counting, Message Batches
    OpenAICompatibleProvider.cs OpenAI's API and local servers
    FakeProvider.cs             tests only (in the test project)
  Context/
    VndbClient.cs             search, game details, characters
    GameContextWriter.cs      context/story.md, context/characters.md, names.json readings
```

```
prompt.md ───────────────┐
context/story.md ────────┤
context/characters.md ───┼─▶ PromptBuilder ─┐
names.json ──────────────┤                  │
glossary.json ───────────┘                  ▼
translation/*.json ─▶ BatchPlanner ─▶ provider ─▶ ResponseChecker ─┬─▶ translation/*.json
                          ▲                                        │    (status machine, origin set)
                          └───── retry smaller or shorter ◀────────┘
                                                cache/ ◀── raw responses
```

```csharp
public interface ITranslationProvider
{
    string Id { get; }                                     // "anthropic", "openai", "local"
    ProviderCapabilities Capabilities { get; }             // structured output, token counting, batches, …
    Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct);           // the provider's own list
    Task<BatchResult> TranslateAsync(TranslationRequest request, CancellationToken ct);
    Task<int?> CountTokensAsync(TranslationRequest request, CancellationToken ct);   // null: estimate instead
    Task<string> SubmitBatchAsync(IReadOnlyList<TranslationRequest> requests, CancellationToken ct);
    Task<BatchJobStatus> GetBatchAsync(string batchId, CancellationToken ct);
}

// Per line: Translated(text) | Refused(reason) | Failed(reason); plus token usage for the cost report.
```

## Providers

| | Anthropic | OpenAI | Local (OpenAI-compatible) |
|---|---|---|---|
| Examples | Claude models | GPT models | Ollama `http://localhost:11434/v1`, LM Studio `http://localhost:1234/v1`, llama.cpp server `http://localhost:8080/v1`, vLLM, koboldcpp |
| API key | Saved with `vnt config api-key`, or `ANTHROPIC_API_KEY` | Saved, or `OPENAI_API_KEY` | None |
| Model list | `GET /v1/models`: limits and capabilities | `GET /v1/models`: IDs only, filtered | `GET /v1/models`: names only |
| Structured output | JSON schema | JSON schema | Depends on the server: JSON schema when it supports it, otherwise JSON asked for in the prompt, read leniently, retried when broken |
| Prompt caching | Explicit cache breakpoint | Automatic | Many servers reuse a repeated prompt start, so the fixed part stays identical |
| Token counting | Free endpoint | Estimated | Estimated from character counts |
| Batch API | Yes | Yes | No |
| Concurrency | 4 | 4 | 1 |
| Cost | Per token | Per token | Free; `--estimate` shows the expected time |

**Local servers need a few allowances:**
- **Context size:** `modelInfo.contextTokens`, entered when choosing the model (local models often have 8K–32K
  tokens; Claude's comes from its model list). vnt sizes batches
  and context lines to fit. When the full names, characters and glossary don't fit, it keeps only the entries
  that appear in the batch.
- **Thinking text:** models that think out loud (`<think>…</think>`) have it stripped before the answer is read.
- **Checking the setup:** `vnt translate --check` sends one short request and reports whether the server
  answers, which model replied, and whether it followed the output format.
- **Out of scope:** models fine-tuned for one fixed prompt format (some visual-novel translation models). Phase 7
  targets instruction-following models.

## Configuration

A new `translation` section in `project.json`, written by `vnt config model` and editable by hand. With Claude:

```json
"translation": {
  "provider": "anthropic",
  "model": "claude-opus-5-5",
  "modelInfo": {
    "displayName": "Claude Opus 5.5",
    "contextTokens": 1000000,
    "maxOutputTokens": 128000,
    "capabilities": { "structuredOutput": true, "effort": true },
    "checked": "2026-11-23"
  },
  "prices": { "input": 4.0, "output": 20.0, "source": "vnt price table, 2026-11-03" },
  "options": { "effort": "medium" },
  "batchLines": 60,
  "contextLines": 8,
  "concurrency": 4,
  "reuseIdenticalLines": true,
  "maxCost": 20.0
}
```

With a local model:

```json
"translation": {
  "provider": "local",
  "baseUrl": "http://localhost:1234/v1",
  "model": "my-local-model",
  "modelInfo": { "contextTokens": 16384, "checked": "2026-11-23" },
  "structuredOutput": "auto",
  "concurrency": 1
}
```

- **`model`:** the ID from the provider's list; for a local server, the name it lists (for example in
  `ollama list`).
- **`modelInfo`:** what the model list reported when you chose it (`vnt config model` refreshes it). For a local
  model, the context size you entered.
- **`prices`:** per million tokens, copied from vnt's price table. Edit it when prices change, or add it for a
  model vnt doesn't know.
- **Options** are passed to the provider as they are. Parameters differ between providers and change over time.
- **`structuredOutput`:**
  - `auto` (default) tries the JSON schema mode and falls back to JSON asked for in the prompt
  - `schema` or `json` forces one of them
- **`maxCost`** stops a cloud run before going over a budget, in dollars.
- **No keys here:** API keys are never stored in `project.json` (see [API keys](#api-keys)).

## API keys

Cloud models need an API key from the provider:
- **Where to get one:** the Anthropic Console or the OpenAI platform.
- **Billing:** pay-as-you-go, separate from chat subscriptions.

Local models need none.

```
vnt config api-key anthropic
Paste your Anthropic API key: ********
Saved, encrypted for your Windows account.
```

- **Entered without showing it:**
  - **No echo:** `vnt config api-key <provider>` (`anthropic` or `openai`) asks for the key and doesn't echo
    it. `vnt config model` asks the same way when the chosen provider has no key yet.
  - **Never as an argument:** that would leave it in PowerShell's saved history and visible to other programs
    while vnt runs.
  - **For scripts:** the key can be piped in instead (`Get-Content key.txt | vnt config api-key anthropic`).
- **Stored encrypted:**
  - **Where:** `%LOCALAPPDATA%\vnt\keys.json` (`C:\Users\<you>\AppData\Local\vnt\keys.json`). That's the local
    part of your profile; the roaming part can follow your account to other PCs on a work network.
  - **How:** each key is encrypted with Windows' per-user data protection (DPAPI, called directly from
    `crypt32.dll`, no package). A copy of the file is useless on another Windows account or PC.
  - **Contents:** one entry per provider, each an encrypted blob, for example
    `{ "anthropic": "AQAAANCMnd8BFdER…" }`.
- **Other commands:**
  - `vnt config api-key <provider> --remove` deletes a key.
  - `vnt config api-key` lists which providers have one, showing only the last 4 characters.
- **Where vnt looks:**
  1. **Environment variables first,** for a temporary override or automation: `ANTHROPIC_API_KEY` and
     `OPENAI_API_KEY`. Windows keeps those unencrypted, in your user settings in the registry.
  2. **Then the saved key.**
  3. **Local servers that want a key:** `apiKeyEnv` in the settings names a variable for them.
- **Never written anywhere else:** keys aren't in `project.json`, the tool folder, the cache or the output. A
  project folder can be shared safely.
- **Use:** a key is sent only to its provider's API, over HTTPS, in the request header.

## The golden prompt (`prompt.md`)

One editable Markdown file per project. It holds the translation brief: what a lead translator would hand a
team.

- **Created** by `vnt export` when it's missing, from a template built into vnt.exe. A personal template in the
  tool folder (`prompt-template.md`) replaces the built-in one for new projects.
- **The template covers:**
  - the task and audience
  - tone and register
  - honorifics: kept as in the Japanese (`Haru-san`, `Onee-chan`)
  - name order
  - how each character speaks
  - sound effects and interjections
  - punctuation (`……`, `――`, `「」` quotes)
  - mature content: translate faithfully
  - keeping lines short enough for the window
- **Edit it freely.** vnt only sends it. The parts vnt depends on are added by vnt and can't be deleted by
  accident:
  - **Game context:** `context/story.md` and `context/characters.md`, when they exist.
  - **Names and glossary:** translated names (most frequent first) and glossary terms.
  - **vnt's rules:**
    - keep every `{placeholder}`
    - no line breaks (vnt wraps)
    - no `[` (`.scn` reads it as a ruby reading)
    - each format's other `CheckTranslation` rules
  - **The length budget:** how many characters fit in the window, from the wrap settings and shrinking limit
    (about 150 characters for the second game's 3 rows of 700 px).
  - **The output format:** numbered lines in, `{ "translations": [{ "n": 1, "text": "…" }] }` out.
- **`vnt translate --show-prompt`** prints the full prompt and the first batch's message, and sends nothing.
- **Changes are tracked:**
  - **Origin:** each translated line records a short hash of the prompt in its `origin`.
  - **Cache:** cache keys include the full prompt.
  - **Applying a change:** an edit applies to lines translated afterwards; `--retranslate` redoes `machine`
    lines with the new prompt.

## Game context from VNDB

[VNDB](https://vndb.org) has nearly every commercial visual novel, with its characters. Its public API
(`https://api.vndb.org/kana`, no key needed for reading) gives the context translators would otherwise
research by hand.

```
vnt context search [<title>]   lists matching VNDB entries (ID, titles, year, developer)
vnt context fetch <id>         fetches the game and its characters, e.g. vnt context fetch v19233
```

- **Finding the game:**
  - **Search:** `search` uses the given title, or the title vnt finds: the game folder, the executable and the
    title the engine reports (KiriKiri's `AppConfig.tjs`).
  - **You choose:** you pick the entry, and vnt saves its ID in `project.json`. There's no silent auto-pick.
- **What `fetch` writes** (all editable; a second `fetch` asks before replacing your edits):

  | File | Contents |
  |---|---|
  | `context/story.md` | Original and romanized title, and the synopsis with VNDB's formatting removed and spoilers labelled |
  | `context/characters.md` | Per character: Japanese name, romanized name, aliases, gender, age, role (main, side), short description with spoilers labelled |
  | `names.json` | Empty translations of speakers who match a character's Japanese name, part of it or an alias get the romanized name. Filled names are listed, and existing ones are never changed |
  | `context/vndb.json` | The raw answer, for reference |

- **In the prompt:** `story.md` and `characters.md` go into the fixed part of every request.
- **Games not on VNDB:** write the two files by hand, with the same effect.
- **Requests:** two or three per fetch, far below VNDB's rate limits. vnt prints what it sends, which is the
  title or ID only.
- **Caveats:**
  - **Gaps:** minor speakers (メイド, 謎の男) aren't on VNDB; they stay for `names.json` or the model.
  - **Spoilers:** descriptions contain spoilers. They help the translator, and vnt labels them.
  - **Accuracy:** the data is user-contributed, so read the files once.

## Prompts

**Fixed part, sent as the system prompt and identical in every request so prompt caching applies:**
1. the golden prompt (`prompt.md`)
2. the game context (`story.md`, `characters.md`)
3. translated names and glossary terms
4. vnt's rules, the length budget and the output format, last so they stay prominent

**Per-batch part, sent as the user message:**
- **Where it is:** the script and scene label.
- **The previous `contextLines` lines,** with their translations if they already have one, for continuity.
- **The lines to translate** as JSON: `[{ "n": 1, "speaker": "ハル", "source": "…" }, …]`. Short numbers
  instead of full line IDs save tokens; vnt maps them back.

**Output:** `{ "translations": [{ "n": 1, "text": "…" }, …] }`, enforced by the provider's structured output
mode when there is one.

**Prompt caching** (Claude):
- **Placement:** one cache breakpoint after the fixed part.
- **Stability:** the fixed part is serialized deterministically (stable order, no timestamps).
- **Size:** it has to be longer than the model's minimum cacheable size, which the golden prompt plus context
  will be.
- **Verification:** the run report shows cache-read tokens, so a broken cache is noticed.

## Batching

- **Units:** batches follow scripts and scenes in order. A scene larger than `batchLines` is split, and each
  part carries the previous lines as context.
- **Local models:** `batchLines` and `contextLines` shrink to fit `contextTokens`.
- **Scale:** about 50,400 lines at 60 per batch is roughly 850 requests for the first test game.
- **Identical lines:** interjections such as `……` and `えっ？` can be translated once and reused when
  `reuseIdenticalLines` is on. Reuse is limited to short lines, since longer ones depend on context.
- **Choices** are translated with their scene so they read naturally. They aren't wrapped.

## Checking, retries and refusals

**Each answer is checked before anything is written:**
- every number appears once, and only known numbers
- text is non-empty
- placeholders match (`Placeholders.Match`)
- the format's `CheckTranslation` passes
- **length:** the line fits the window, shrinking included (`TextFitter`)

**Retries:**
- **Format problems:** lines with them go into a smaller batch with the reason stated, up to two times.
- **Too long:** lines too long for the window get one retry asking for a shorter version. If they're still too
  long, they're kept, and `validate` reports them.
- **Still failing:** lines that fail after the retries are marked `failed`.

**Refusals:**
- **Claude** returns stop reason `refusal`. The server-side fallback option (beta
  `server-side-fallback-2026-07-01`, `fallbacks: "default"`) lets Anthropic retry a refused request on another
  model; vnt turns it on by default for Claude models and reports when a fallback was used.
- **OpenAI** reports content-filter stops. Local models refuse in plain text, which shows up as a format failure.
- **Narrowing it down:** a refused batch is split in halves to find the lines that trigger it, so the rest of
  the scene still gets translated. The remaining lines are marked `refused` for a human or another model.

**Rate limits and errors:**
- 429 and overloaded responses are retried after the provider's `retry-after` delay, with exponential
  backoff.
- `concurrency` limits how many requests run at once.
- Other errors stop the run with a clear message. Everything translated so far is already saved.

**Model parameters:** none of `temperature`, `top_p` or `top_k` for Claude; current models reject them.
Translation depth is controlled with `effort`.

## Safety rules

- **Only empty lines are filled:** `untranslated`, `failed` and `refused`. `reviewed` and `machine` lines are
  left alone unless `--retranslate` is given, and `reviewed` lines need `--retranslate --include-reviewed`.
- **Every filled line** gets status `machine` and an `origin`: provider, model, date and prompt hash.
- **Saved as it goes:** results are written to the translation files after every batch (atomically), so Ctrl+C
  loses at most the batches in flight. Running `vnt translate` again resumes.
- **Cache:** `cache/` keeps raw responses keyed by provider, model, options, the fixed prompt and the batch, so
  repeating a run costs nothing. `--no-cache` turns this off.
- **Privacy:**
  - **Cloud:** before the first request, the run prints which provider receives the script text. Providers'
    data-retention rules apply; for example, Claude Fable 5.2 isn't available under zero data retention.
  - **Local models:** nothing leaves the machine.

## Batch mode (`--batch`)

Anthropic and OpenAI offer asynchronous batch APIs at about half the price, suited to whole-game runs. Local
servers don't.

1. **Submit:** `vnt translate --batch` builds all requests, submits them, and saves the batch IDs in
   `cache/batches.json`.
2. **Collect:** `vnt translate --batch` again (or `--batch-status`) checks progress and collects finished
   results. Results come back in any order and are matched by request ID.
3. **Second round:** retries and refusal splitting run as a normal round afterwards, or as a second batch.

- **Anthropic** uses Message Batches.
- **OpenAI** uses a JSONL file upload plus a batch job.
- **Expiry:** providers keep results for a limited time, so collect them within a few days.

## Cost estimate (`--estimate`)

- **Claude:** token counts come from Anthropic's token-counting endpoint, which costs nothing.
- **Offline or other providers:** a characters-per-token ratio.
- **Output:** estimated as a ratio of input, refined with the actual ratio once some batches have run.
- **Pricing:** the model's saved `prices`, with batch prices at half. They're copied from vnt's price table when
  you choose the model, or added by you. Without a price, the estimate shows tokens only.
- **Local models:** no cost; the expected time comes from the measured speed of the first batch.

**Rough order of magnitude for the whole first test game** (to be replaced by `--estimate`'s real numbers):

| Model | Interactive | Batch |
|---|---|---|
| Claude Haiku 5.5 | about $2 | about $1 |
| Claude Sonnet 5.5 | about $20 | about $10 |
| Claude Opus 5.5 | about $40 | about $20 |
| Claude Fable 5.2 | about $80 | about $40 |

**Assumptions behind these:**
- about 2 million input tokens (Japanese source, JSON, context lines; cached instructions and context)
- about 1.5 million output tokens (English, JSON, some thinking)

Thinking depth (`effort`) moves the output side the most.

## CLI

```
vnt config model [anthropic <id> | openai <id> | local <url> <model>]
vnt config api-key [<provider> [--remove]]
vnt context search [<title>]
vnt context fetch <vndb-id>
vnt translate [--estimate] [--batch] [--batch-status] [--retranslate] [--include-reviewed]
              [--scripts <pattern>] [--limit <lines>] [--model <id>] [--names] [--no-cache]
              [--show-prompt] [--check]
```

| Option | What it does |
|---|---|
| `--scripts 1_01.ks.scn` | Only these scripts, for trials |
| `--limit 50` | At most this many lines, for comparisons |
| `--model <id>` | A different model for this run |
| `--names` | Translate the names still empty in `names.json` (after VNDB), for review before any lines |
| `--estimate` | Show the expected tokens and cost (or time), send nothing |
| `--show-prompt` | Print the full prompt and the first batch, send nothing |
| `--check` | Send one short request to test the provider, model and output format |

**Progress while running:** batches done/total, lines translated / refused / failed, cache hits, cost so far
(from the providers' usage reports).

**Summary at the end:** per-script counts, refused lines (IDs) and the total cost. `vnt status` already
separates `machine` from `reviewed`.

## Review workflow

The whole journey, from `vnt init` to playing, is in [JOURNEY.md](JOURNEY.md). The translation part:

1. Calibrate the word wrap in the game first (`vnt repack --wrap-test`): the prompt's length budget comes from
   it.
2. `vnt config model` to choose the provider and model. It asks for the API key if the provider has none yet.
3. `vnt context search`, then `vnt context fetch <id>`. Read `context/characters.md`, `context/story.md` and
   the readings filled into `names.json`.
4. `vnt translate --names` for the remaining names; review `names.json`.
5. Edit `prompt.md` (tone, honorifics, character voices) and add glossary terms.
6. `vnt translate --show-prompt` to read what will be sent, and `vnt translate --estimate` for the cost.
7. `vnt translate --scripts 1_01.ks.scn`. Read the result, adjust `prompt.md`, and retranslate if needed.
8. `vnt translate --batch` (cloud) or `vnt translate` (local) for the rest.
9. `vnt validate` → fix errors; read through. Edited lines become `reviewed` on import.
10. `vnt import → repack → install`.

## Later: more roles

Built on the same machinery once the single translator works. Each role is one more step with its own
instructions and output format, run by vnt in a fixed order, so runs stay resumable, cached and testable.

| Role | When | Value | Extra cost |
|---|---|---|---|
| **Reader** | Per scene, before translating: who's present, who speaks to whom, what happens, tone; plus a running "story so far" | High: fixes speaker and pronoun mistakes | +30–50% |
| **Reviewer** | After translating: compares each line with the Japanese for mistranslations, omissions, wrong speakers and glossary misses, and returns fixes only | Medium–high | About +1× (less if only flagged lines go) |
| **Terminology** | Once per game: finds recurring names and terms and proposes glossary entries | High, one-time | Small |

- **Settings:** which steps run, and which model each uses, would be project settings. For example, only the
  translator for a local model, and all steps for a cloud run.
- **Precedent:** the earlier English patch for the second test game used this pattern (scene-by-scene
  translation with a character roster and glossary, then a quality-check and an editing pass).

## Tests

- **Unit tests with a fake provider** (no network):
  - batching by scene, context lines, batch sizing for small context windows
  - prompt assembly: the golden prompt, context, names, glossary and rules, byte-identical across batches
  - answer checking, retries (format and length), refusal splitting
  - status and origin, never touching reviewed lines
  - resuming after an interruption, the cache, the cost cap
  - choosing a model (scripted input) from recorded model lists of all three providers: the OpenAI filter,
    unknown prices, a missing key asked for on the spot, a retired model, typing an ID when there's no list
  - Claude requests set up from the saved capabilities (JSON-schema output, `effort`)
  - API keys: hidden entry, piped entry, encryption round trip, environment variables winning, never written to
    project files or output
- **Contract tests** against recorded JSON request/response fixtures:
  - **Anthropic and OpenAI:** recorded exchanges, so API changes show up as failing tests.
  - **Local servers:** answers without schema support, thinking text, and broken JSON.
  - **VNDB:** search and character answers, and how names are matched to speakers.
- **Opt-in live tests:**
  - **Cloud:** `VNT_LIVE_AI=1` plus a key; about 20 lines per provider, costing cents.
  - **Local:** `VNT_LOCAL_AI=<base URL>` for a local server.
- **Real games:**
  - **VNDB:** `vnt context` on both test games.
  - **Translation:** the first scenario translated with the chosen model, repacked and checked in the game.
  - **Comparison:** the 50-line model comparison, including a local model.

## Built in 7.1

Milestone 7.1 is done: the whole flow runs on a fake provider in the tests. Anthropic, OpenAI and Local are listed
by `vnt config model`, but say "isn't supported by this version of vnt yet" until 7.3 and 7.4.

**What works:**
- **`vnt config model`:** interactive (provider, a missing key asked for without echo, the model list newest first
  with "Show all", the context size for local models), or direct for scripts (`anthropic|openai <id>`,
  `local <url> <model>`). The choice, its limits and its price go into `project.json`.
- **`vnt config api-key`:** saves a key (asked for, or piped), lists keys masked to the last 4 characters, and
  `--remove` deletes one. Keys are DPAPI-encrypted in `%LOCALAPPDATA%\vnt\keys.json`; environment variables win.
- **The golden prompt:** `vnt export` (or `translate`) creates `prompt.md` from the built-in template, or from
  `prompt-template.md` in the tool folder. HTML comments in it are notes for the user and are never sent.
- **`vnt translate`:**
  - fills empty lines a scene at a time, with the earlier lines as context
  - checks every answer (each line once, not empty, placeholders, the format's rules, the length) and retries
  - splits refused requests to find the triggering lines
  - saves after every request, resumes, caches answers, and stops at `maxCost`
  - `--names`, `--scripts`, `--limit`, `--model`, `--retranslate`, `--include-reviewed`, `--no-cache`,
    `--show-prompt`
- **Guided setup:** in a terminal, a missing model or key is asked for on the spot; in a script, vnt stops with the
  command to run.
- **Warnings:** word wrap never checked in the game (`wrap.calibrated`, set by `vnt config wrap-width`), no game
  context files, and speaker names without a translation.

**Where it differs from the plan above:**
- **Provider IDs** are `anthropic`, `openai` and `local`, matching `vnt config model local <url> <model>`.
- **`TranslationSettings` lives in `Vnt.Core`,** in `ProjectConfig`, so commands that update `project.json` (such
  as `install`) never drop the `translation` section.
- **The interactive model choice is in `Vnt.Cli`** (`TranslationCommands`), so `Vnt.Translation` has no console
  code. `Vnt.Translation` provides the registry, key store, price table, prompt, planner, checks, cache and runner.
- **Retries skip the cache:** a retry carries notes about the last answer, and is always sent, since an identical
  retry would otherwise get the same broken answer back from the cache.
- **Format rules in the prompt** come from a new `IScriptFormat.TranslationRules` (the `.scn` format's "no `[`"
  rule; `.ks` escapes everything itself).
- **The ideographic space** that indents many scripts' lines is written as itself in the prompt's JSON, not as
  `\u3000`.

**Not in 7.1:** `--estimate`, `--check`, `--batch` and `--batch-status` (with the providers, 7.3–7.5),
`reuseIdenticalLines`, and `vnt context` (7.2). Answers from a reasoning model's thinking are stripped, but the
sizes requested for thinking will be tuned per provider.

## Built in 7.2–7.5

**7.2, VNDB context:** `vnt context search [<title>]` and `vnt context fetch <id> [--replace]`.
- Writes `context/story.md`, `context/characters.md` (VNDB's markup removed, spoilers marked) and
  `context/vndb.json`, and remembers the ID in `project.json` (`vndbId`).
- Fills empty speaker names from the characters: the whole Japanese name, the family or given name, or an alias
  (a Japanese alias gets the given name). A speaker matching characters with different romanizations is left
  empty. Existing names are never changed.
- In a terminal, `vnt translate` offers the search when there's no context (the guided setup's last step).
- **Not done:** the title from the engine (KiriKiri's `AppConfig.tjs`); the search uses the game folder's name.

**7.3, Anthropic:** `AnthropicProvider`, API version `2026-10-21`.
- **Model list:** `GET /v1/models` with paging. Keeps display name, context window, max output, and capabilities
  (structured output, effort levels, batch).
- **Requests:** the instructions as a cached system block, JSON-schema output (`output_config.format`) unless the
  model can't, and `effort` from the options (`output_config.effort`). Other options are passed as they are, with
  no sampling parameters.
- **Refusals:** `fallbacks: "default"` with the `server-side-fallback-2026-07-01` beta. A model that rejects it is
  asked without it from then on. `"fallbacks": false` in the options turns it off.
- **Errors:** 429 with `retry-after`, 5xx and 529 are retried. A 429 without `retry-after` is reported as a spend
  limit. 401 and 404 say what to do.
- **`--estimate`:** counts the instructions and 5 sample requests with the free token counter, and scales them to
  the rest. Output comes from measured runs (`cache/usage.json`), or a ratio of the Japanese, ×1.5 for models that
  think.

**7.4, OpenAI and local servers:** `OpenAICompatibleProvider` (Chat Completions).
- **OpenAI:** `max_completion_tokens`, and `response_format` with a strict JSON schema. The model list hides
  embedding, speech and image models.
- **Local servers:** `max_tokens`, and LM Studio's address as the suggestion. A server that rejects the schema is
  asked without it from then on. Thinking text is skipped when reading. A server that isn't running gets a clear
  message, and timeouts are 30 minutes.
- **`--check`:** two fixed lines; reports the time, the model and whether the format and placeholders held.

**7.5, batch mode:** `--batch` submits all requests (Anthropic Message Batches; OpenAI's JSONL upload plus a batch
job) and saves the job in `cache/batches.json`. Running it again collects once ended:
- answers are checked like any others
- lines with problems, refusals or no answer go through a normal round
- batch answers are counted at half price
- `--batch-status` only reports progress

**Found while testing:** the third game's `.ks` scripts label nearly every message, so one request per label meant
2,245 requests for 2,251 lines. A label now starts a new request only when the current one is half full: 79
requests.

**Found in the live test with LM Studio** (Qwen3.6 35B, thinking off): a line came back as `"True."}, {`. The
model had to escape the quotation marks of 「確かに」 inside its JSON answer (`\"True.\"`), lost track, and wrote
part of the format into the text, which is still valid JSON. The fix removes the cause rather than detecting it:
- **vnt adds the quotation marks:** a line that is one 「…」 or 『…』 quotation is sent without the brackets and
  marked `"quoted": true`, and vnt wraps the English in the project's quotes (`quotes`: `straight`, `curly`,
  `off`). Quotes the model adds anyway aren't doubled.
- **A worked example** in the answer format shows a quotation mark written correctly inside `text`, for quotes
  within a line. The brief template now says quotes inside speech are single quotes.

**Also found in that test:** in one 45-line request, the model split a two-sentence line into two entries, then
numbered its entries 1–45 to match the request, so every line after the split got the previous line's English and
the last two were lost. Every number was there and none was empty, so the answer passed the checks. Two changes:
- **A rule:** each numbered line gets exactly one entry, whatever it holds; never split or join lines.
- **An anchor:** each entry copies the first few characters of its line's Japanese as `"jp"`, before the English.
  Writing it makes the model look at the line it's about to translate. `LineAnchor` compares it loosely (letters
  and digits only, readings and placeholders left out, the first two letters must agree). An entry that doesn't
  fit is asked again, and so is the entry before the first one that slipped, since that's usually the split line
  holding only part of its text. A model that leaves `jp` out isn't failed for it. Cost: a few output tokens a
  line.

**Not yet tried live:** Anthropic, OpenAI and LM Studio were tested against recorded answers only. The live check
needs a key or a running server: `vnt translate --check`.

## Milestones

| # | Step | Done when |
|---|---|---|
| 7.1 | `Vnt.Translation` core: settings, `vnt config model` (with the fake provider's model list), `vnt config api-key`, the price table, planner, golden prompt and `PromptBuilder` (`--show-prompt`), checks, cache, runner, fake provider, `vnt translate` | The full flow runs on the fake provider, including choosing a model, retries, refusals and resuming |
| 7.2 | Game context: `vnt context search` / `fetch`, `story.md`, `characters.md`, readings in `names.json` | Both test games get correct character files and name readings |
| 7.3 | Anthropic provider: the model list with capabilities, messages, structured output, prompt caching, fallbacks, usage and cost, `--estimate` | Opus 5.5 chosen from the live list; 20 live lines translated; cache reads visible; estimate close to actual |
| 7.4 | OpenAI-compatible provider: OpenAI's API and local servers (model lists with the OpenAI filter, structured-output fallback, context sizing, thinking text, `--check`) | The same 20 lines through a GPT model and a local model, both chosen from their lists |
| 7.5 | Batch mode for Anthropic and OpenAI | A batch run submits, survives closing vnt, and collects |
| 7.6 | Real-game trial: model comparison (including a local model), `1_01.ks.scn` translated and shown in the game | The comparison shows how the models differ; the scenario reads well in the game |

## Risks

1. **Quality and consistency** (names, honorifics, each character's voice). Mitigations:
   - VNDB characters
   - names first
   - `prompt.md` and the glossary
   - scene-sized batches with context
   - the comparison run
   - human review
2. **Refusals on adult content.** Fallbacks, splitting, marking, and trying another model (a local model doesn't
   refuse by policy).
3. **Broken placeholders or formatting.** Every answer is checked before saving; failures are retried, then
   marked. Local models without schema support need the lenient reading and retries most.
4. **Local models: quality and speed.** Smaller models translate worse and run slowly on modest hardware. The
   comparison run shows where a local model stands; `--estimate` shows the time.
5. **A wrong VNDB match or wrong data.** You confirm the entry; the files are editable and shown before use.
6. **Prompt edits breaking output.** vnt's rules and output format are added by vnt, not taken from
   `prompt.md`, and `--show-prompt` shows the result.
7. **Cost overruns.** `--estimate`, `maxCost`, `--limit`, caching, batch mode.
8. **API changes.** Provider code in two classes, contract tests, options passed through as they are.
9. **Rate limits on long runs.** Concurrency limit, backoff, batch mode.
10. **Sending the script to third parties.** Printed before the first request; local models keep it on the
    machine.
11. **Leaked API keys.** Keys are entered without echo, stored encrypted for your Windows account in the local
    (non-roaming) part of your profile, and never written to project files, the cache or the output. A key
    saved on one PC has to be entered again on another.
12. **Model lists and prices change.**
    - **Lists:** they're fetched live; contract tests catch a changed format; typing an ID by hand still works.
    - **The OpenAI filter:** it may hide a new model, so "Show all" stays available.
    - **Prices:** the built-in prices are dated, shown with every estimate, and editable per project.

## Open questions

1. **Local test setup:** which server and model to test with. You'll name them later.
2. **Guided setup:** should `vnt translate` walk you through what's missing (model, key, VNDB context), or only
   stop with a hint?
3. **Uncalibrated word wrap:** should vnt warn when translating with wrap settings that were detected but never
   checked in the game? The prompt's length budget depends on them.
4. **Remaining names:** should `vnt context fetch` also translate the speaker names VNDB didn't cover, or keep
   that a separate step so VNDB's names are reviewed first?
5. **Glossary:** is a hand-written `glossary.json` acceptable for Phase 7, until the later terminology role?

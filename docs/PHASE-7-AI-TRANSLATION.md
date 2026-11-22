# Phase 7 — AI translation (plan)

**Status:** planned, no code yet. This expands the "AI translation (planned)" section of [PLAN.md](PLAN.md)
with what phases 1–6 built and what the test game showed.

## Goal

`vnt translate` fills the empty lines of the translation files with an AI model (Claude, GPT, or a local
model behind an OpenAI-compatible endpoint), so translators review instead of starting from nothing. The
result goes through the same `validate → import → repack → install` path as human translations.

### Done when

1. **Both providers work:** `vnt translate` fills a test script with a Claude model and with a GPT model.
2. **Lines survive the checks:** every filled line keeps its placeholders and passes `vnt validate`'s errors.
3. **Re-runs are safe:** a re-run skips finished lines, never overwrites reviewed ones, and an interrupted
   run resumes where it stopped.
4. **Refusals don't stop a run:** they're marked `refused` and listed.
5. **Cost is predictable:** `--estimate` lands within about 25% of the real cost of a trial run.
6. **The game shows it:** the test game's first scenario (`1_01.ks.scn`, 983 lines) is translated, repacked,
   and shown in the game, wrapped correctly.

## What phases 1–6 already provide

| Piece | Where | Used for |
|---|---|---|
| `Status` (`untranslated`, `machine`, `reviewed`, `refused`, `failed`) and `Origin` on every line | Core models | Which lines to fill; recording which model wrote what |
| Scene labels and line order | `TextUnit.Context` | Batching whole scenes; context lines |
| Translation files as the working copy | `translation/*.json` | The AI writes where translators edit |
| `names.json`, `glossary.json` | Project folder | Consistent names and terms in prompts |
| `{placeholder}` checks, `CheckTranslation` | `Placeholders`, script formats | Rejecting broken AI output |
| Word wrap at `repack` | Core | The AI writes plain sentences; no line-break instructions needed |
| `import` turning edited `machine` lines into `reviewed` | Importer | Tracking human review |
| Async commands, atomic file writes | CLI, `JsonFiles` | Long runs, safe interruption |

**The test game's numbers:** 50,286 dialogue lines and 87 choices (about 878,000 Japanese characters) in
108 scenarios, 2 speakers in the sample, and many more in the full `names.json`. It's an adult title, so
refusals will happen.

## Decision 1: HTTP code or official SDKs

The project rule so far: the shipped program uses only the .NET standard library.

| | **Own HTTP code** (`HttpClient` + System.Text.Json) | **Official SDKs** (Anthropic and OpenAI .NET packages, in `Vnt.Translation` only) |
|---|---|---|
| Project rule | Kept | Broken for one project |
| Single-file, trimmed exe | No risk | Needs checking for trimming warnings and size |
| Work to write | Request/response shapes for two providers, retries, batch polling, OpenAI's file upload for batches | Thin adapters |
| API changes | We follow them. Recent examples: newer Claude models reject `temperature`; refusal handling and fallbacks were added | The SDKs follow them; we update a package |

**Recommendation: own HTTP code.**
- **It keeps the rule and the single exe.**
- **The surface is small:** one message call, token counting, and the batch create/poll/results endpoints
  per provider.
- **Breakage is contained:** all provider code lives in two classes with recorded-response tests, so an API
  change breaks a test, not the pipeline.
- **Revisit if drift gets costly:** switching to the SDKs later only touches those two classes.

## Decision 2: default model

Model IDs and prices from Anthropic's current list (cached 2026-11-03; prices change, and vnt keeps them
in config rather than in code):

| Model | ID | Input / output per million tokens | Notes |
|---|---|---|---|
| Claude Opus 5.5 | `claude-opus-5-5` | $4 / $20 | **Suggested default.** Strong quality at a moderate price. Thinking can't be turned off; `effort` controls depth (default `medium`) |
| Claude Fable 5.2 | `claude-fable-5-2` | $8 / $40 | Most capable; twice the price. Thinking always on |
| Claude Sonnet 5.5 | `claude-sonnet-5-5` | $2 / $10 | Cheaper; worth comparing on a sample |
| Claude Haiku 5.5 | `claude-haiku-5-5` | $0.10 / $0.50 | Cheapest; for drafts or names |
| GPT models | config string | provider's prices | Through the OpenAI provider |
| Local models | config string | free | OpenAI-compatible endpoint (`baseUrl`) |

**Recommendation: start with a comparison run.** Translate the same 50 lines with Opus 5.5, Fable 5.2,
Sonnet 5.5 and a GPT model, review them side by side, then pick the default for the full game.

## Architecture

A new project, `Vnt.Translation`, knows nothing about game engines; `Vnt.Cli` references it.

```
src/Vnt.Translation/
  TranslationSettings.cs      the "translation" section of project.json
  TranslationRunner.cs        selects lines → plans batches → calls the provider → checks → writes files
  BatchPlanner.cs             groups lines by script and scene, adds context lines, splits by size
  PromptBuilder.cs            fixed part (cached) + per-batch part; byte-for-byte stable
  ResponseChecker.cs          IDs, placeholders, format checks; decides what to retry
  TranslationCache.cs         cache/: request hash → response, so re-runs don't pay twice
  CostEstimator.cs            token counts × prices
  ITranslationProvider.cs
  Providers/
    AnthropicProvider.cs      Messages API, token counting, Message Batches
    OpenAIProvider.cs         chat API, Batch API; also any OpenAI-compatible endpoint
    FakeProvider.cs           tests only (in the test project)
```

```
translation/*.json ─┐
names.json ─────────┼─▶ BatchPlanner ─▶ PromptBuilder ─▶ provider ─▶ ResponseChecker ─┬─▶ translation/*.json
glossary.json ──────┤        ▲                                │                       │    (status machine,
style.md ───────────┘        │                                ▼                       │     origin set)
                             └──── retry smaller batch ◀── failed lines ◀─────────────┘
                                                           cache/ ◀── raw responses
```

```csharp
public interface ITranslationProvider
{
    string Name { get; }                                   // "anthropic", "openai"
    Task<BatchResult> TranslateAsync(TranslationRequest request, CancellationToken ct);
    Task<int> CountTokensAsync(TranslationRequest request, CancellationToken ct);
    Task<string> SubmitBatchAsync(IReadOnlyList<TranslationRequest> requests, CancellationToken ct);
    Task<BatchJobStatus> GetBatchAsync(string batchId, CancellationToken ct);  // results when finished
}

// Per line: Translated(text) | Refused(reason) | Failed(reason); plus token usage for the cost report.
```

## Configuration

A new `translation` section in `project.json`:

```json
"translation": {
  "provider": "anthropic",
  "model": "claude-opus-5-5",
  "options": { "effort": "medium" },
  "baseUrl": null,
  "batchLines": 60,
  "contextLines": 8,
  "concurrency": 4,
  "reuseIdenticalLines": true,
  "maxCost": 20.0,
  "prices": { "claude-opus-5-5": { "input": 4.0, "output": 20.0 } }
}
```

- **Options** are passed to the provider as they are. Parameters differ between providers and change
  over time.
- **`maxCost`** stops the run before going over a budget, in dollars.
- **API keys:** from `ANTHROPIC_API_KEY` / `OPENAI_API_KEY`, or `%APPDATA%\vnt\keys.json`. They're never stored in
  the project or tool folder.
- **`vnt config translation-model <id>`** changes the model without editing JSON.

New files, created by `export` when missing (so they can be edited before translating):

| File | Contents |
|---|---|
| `style.md` | Translation instructions, starting from a template: tone, how to handle honorifics (`-san`, `-senpai`), speech styles per character, what to do with sound effects |
| `names.json` | Already exists. Translating names first keeps them consistent in every line |
| `glossary.json` | Already exists. Recurring terms such as places, items and school clubs |

## Prompts

**Fixed part, sent as the system prompt and identical in every request so prompt caching applies:**
- **The task:** translate Japanese visual-novel lines into natural English.
- **Rules:**
  - keep every `{placeholder}` exactly
  - don't add line breaks (vnt wraps)
  - don't use square brackets, since `.scn` text reads `[` as a ruby reading; each format's
    `CheckTranslation` rules become instructions
  - translate each line on its own while using the context
- **The style guide** (`style.md`).
- **Translated names** (`names.json`, most frequent first) and **glossary terms**.
- **The output format.**

**Per-batch part, sent as the user message:**
- **Where it is:** the script and scene label.
- **The previous `contextLines` lines,** with their translations if they already have one, for continuity.
- **The lines to translate** as JSON: `[{ "n": 1, "speaker": "ハル", "source": "…" }, …]`. Short numbers
  instead of full line IDs save tokens; vnt maps them back.

**Output:** a JSON schema enforced by the provider's structured output mode:
`{ "translations": [{ "n": 1, "text": "…" }, …] }`.

**Prompt caching** (Claude):
- **Placement:** one cache breakpoint after the fixed part.
- **Stability:** the fixed part is serialized deterministically (names in a stable order, no timestamps).
- **Size:** it has to be longer than the model's minimum cacheable size, which a style guide plus the names
  list will be.
- **Verification:** the run report shows cache-read tokens, so a broken cache is noticed.

## Batching

- **Units:** batches follow scripts and scenes in order. A scene larger than `batchLines` is split, and
  each part carries the previous lines as context.
- **Scale:** about 50,400 lines at 60 per batch is roughly 850 requests for the test game.
- **Identical lines:** interjections such as `……` and `えっ？` can be translated once and reused when
  `reuseIdenticalLines` is on. Reuse is limited to short lines, since longer ones depend on context.
- **Choices** are translated with their scene so they read naturally. They aren't wrapped.

## Checking, retries and refusals

**Each answer is checked before anything is written:**
- every number appears once, and only known numbers
- text is non-empty
- placeholders match (`Placeholders.Match`)
- the format's `CheckTranslation` passes
- lines too long for the window are only noted, the same as in `validate`

**Retries:** failed lines go into a smaller batch with the reason stated, up to two times. Lines that still
fail are marked `failed`.

**Refusals:**
- **Claude** returns stop reason `refusal`. The server-side fallback option (beta
  `server-side-fallback-2026-07-01`, `fallbacks: "default"`) lets Anthropic retry a refused request on another
  model; vnt turns it on by default for Claude models and reports when a fallback was used.
- **OpenAI** reports content-filter stops.
- **Narrowing it down:** a refused batch is split in halves to find the lines that trigger it, so the rest
  of the scene still gets translated. The remaining lines are marked `refused` for a human or another model.

**Rate limits and errors:**
- 429 and overloaded responses are retried after the provider's `retry-after` delay, with exponential
  backoff.
- `concurrency` limits how many requests run at once.
- Other errors stop the run with a clear message. Everything translated so far is already saved.

**Model parameters:** none of `temperature`, `top_p` or `top_k`; current Claude models reject them.
Translation depth is controlled with `effort`.

## Safety rules

- **Only empty lines are filled:** `untranslated`, `failed` and `refused`. `reviewed` and `machine` lines are
  left alone unless `--retranslate` is given, and `reviewed` lines need `--retranslate --include-reviewed`.
- **Every filled line** gets status `machine` and `origin` = provider, model, date.
- **Saved as it goes:** results are written to the translation files after every batch (atomically), so
  Ctrl+C loses at most the batches in flight. Running `vnt translate` again resumes.
- **Cache:** `cache/` keeps raw responses keyed by provider, model, options, the fixed prompt and the batch,
  so repeating a run (for example after fixing a crash) costs nothing. `--no-cache` turns this off.
- **Privacy:** the run prints which provider receives the script text before the first request.
  Providers' data-retention rules apply; for example, Claude Fable 5.2 isn't available under zero data
  retention.

## Batch mode (`--batch`)

Both providers offer asynchronous batch APIs at about half the price, suited to whole-game runs.

1. **Submit:** `vnt translate --batch` builds all requests, submits them, and saves the batch IDs in
   `cache/batches.json`.
2. **Collect:** `vnt translate --batch` again (or `vnt translate --batch-status`) checks progress and
   collects finished results. Results come back in any order and are matched by request ID.
3. **Second round:** retries and refusal splitting run as a normal (interactive) round afterwards, or as a
   second batch.

- **Anthropic** uses Message Batches.
- **OpenAI** uses a JSONL file upload plus a batch job.
- **Expiry:** providers keep results for a limited time, so collect them within a few days.

## Cost estimate (`--estimate`)

- **Claude:** token counts come from Anthropic's token-counting endpoint, which costs nothing.
- **Offline:** a characters-per-token ratio when there's no key or network.
- **Output:** estimated as a ratio of input, refined with the actual ratio once some batches have run.
- **Pricing:** uses the `prices` table, with batch prices at half.

**Rough order of magnitude for the whole test game** (to be replaced by `--estimate`'s real numbers):

| Model | Interactive | Batch |
|---|---|---|
| Claude Haiku 5.5 | about $2 | about $1 |
| Claude Sonnet 5.5 | about $20 | about $10 |
| Claude Opus 5.5 | about $40 | about $20 |
| Claude Fable 5.2 | about $80 | about $40 |

**Assumptions behind these:**
- about 2 million input tokens (Japanese source, JSON, context lines; cached instructions)
- about 1.5 million output tokens (English, JSON, some thinking)

Thinking depth (`effort`) moves the output side the most.

## CLI

```
vnt translate [--estimate] [--batch] [--batch-status] [--retranslate] [--include-reviewed]
              [--scripts <pattern>] [--limit <lines>] [--model <id>] [--names] [--no-cache]
```

| Option | What it does |
|---|---|
| `--scripts 1_01.ks.scn` | Only these scripts, for trials |
| `--limit 50` | At most this many lines, for comparisons |
| `--model <id>` | A different model for this run |
| `--names` | Translate `names.json` first, for review before any lines |
| `--estimate` | Show the expected tokens and cost, send nothing |

**Progress while running:** batches done/total, lines translated / refused / failed, cache hits, cost so
far (from the providers' usage reports).

**Summary at the end:** per-script counts, refused lines (IDs) and the total cost. `vnt status` already
separates `machine` from `reviewed`.

## Review workflow

1. `vnt translate --names` → review `names.json`.
2. Write `style.md`; add glossary terms.
3. `vnt translate --scripts 1_01.ks.scn` → read the result, adjust `style.md`, and retranslate if needed.
4. `vnt translate --batch` for the rest.
5. `vnt validate` → fix errors; read through. Edited lines become `reviewed` on import.
6. `vnt import → repack → install`.

## Tests

- **Unit tests with a fake provider** (no network):
  - batching by scene, context lines, the stable fixed prompt (byte-identical across batches)
  - answer checking, retries, refusal splitting
  - status and origin, never touching reviewed lines
  - resuming after an interruption, the cache, the cost cap
- **Contract tests** against recorded JSON request/response fixtures for each provider, so API changes show
  up as failing tests.
- **Opt-in live tests** (`VNT_LIVE_AI=1` plus a key): about 20 lines per provider, costing cents.
- **Real game:** the first scenario translated with the default model, repacked, and checked in the game,
  plus the 50-line model comparison.

## Milestones

| # | Step | Done when |
|---|---|---|
| 7.1 | `Vnt.Translation` core: settings, planner, prompts, checks, cache, runner, fake provider, `vnt translate` | The full flow runs on the fake provider, including retries, refusals and resuming |
| 7.2 | Anthropic provider: messages, structured output, prompt caching, fallbacks, usage and cost, `--estimate` | 20 live lines translated; cache reads visible; estimate close to actual |
| 7.3 | OpenAI provider (and compatible endpoints) | The same 20 lines through a GPT model |
| 7.4 | Batch mode for both providers | A batch run submits, survives closing vnt, and collects |
| 7.5 | Real-game trial: model comparison, `1_01.ks.scn` translated and shown in the game | You pick the default model; the scenario reads well in the game |

## Risks

1. **Quality and consistency** (names, honorifics, each character's voice). Mitigations: names first,
   `style.md`, glossary, scene-sized batches with context, the comparison run, human review.
2. **Refusals on adult content.** Fallbacks, splitting, marking, and trying another model.
3. **Broken placeholders or formatting.** Every answer is checked before saving; failures are retried, then
   marked.
4. **Cost overruns.** `--estimate`, `maxCost`, `--limit`, caching, batch mode.
5. **API changes.** Provider code in two classes, contract tests, options passed through as they are.
6. **Rate limits on long runs.** Concurrency limit, backoff, batch mode.
7. **Sending the script to third parties.** Printed before the first request; the user decides.

## Open questions

1. **Decision 1:** own HTTP code (recommended) or official SDKs.
2. **Default model:** after the comparison run, with Opus 5.5 as the starting assumption.
3. **Default honorific policy for the `style.md` template:** keep them (`Haru-san`), or adapt them into
   English.

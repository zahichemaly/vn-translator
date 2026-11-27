# Translating a game with vnt

How a user translates a game from start to finish with the CLI, using Claude Opus 5.5 for the AI step.

**Status:** steps marked *(phase 7)* are planned ([PHASE-7-AI-TRANSLATION.md](PHASE-7-AI-TRANSLATION.md)) and
not built yet. Everything else works today; until phase 7, translations are written by hand in step 4's files.

## Once per computer

1. **Get `vnt.exe`.** It's a single file; nothing needs to be installed.
2. **Get an Anthropic API key** from the Anthropic Console and add credit. API use is pay-as-you-go, separate
   from a Claude chat subscription.
3. **Save the key:** `vnt config api-key anthropic` *(phase 7)*, or let step 6 ask for it.
   - **Entry:** vnt asks for it without showing it.
   - **Storage:** it's stored encrypted for your Windows account in `%LOCALAPPDATA%\vnt\keys.json`.

## Once per game

### 1. Create the project

`vnt init "D:\Games\SomeVN"`

- **What vnt does:** detects the engine, creates `projects\SomeVN`, makes it the active project, and detects
  word-wrap settings.
- **From now on:** no command needs a path.

### 2. Check the game (optional)

`vnt inspect` reports encryption, script types and the name the patch will have.

### 3. Unpack the text

`vnt unpack`

- **Encrypted games:** run `vnt unpack --from-folder <files extracted by another tool>` instead. vnt also
  learns how to encrypt the patch so the game can read it.
- **Result:** vnt reports how many lines it found.

### 4. Create the files to work on

`vnt export`

- **Translation files:** one JSON file per script in `translation\`. Each line has the Japanese `source`, which
  you never edit, and an empty `translation`.
- **Supporting files:** `names.json` for speaker names, `glossary.json`, and `prompt.md`, the golden prompt
  *(phase 7)*.

### 5. Calibrate the word wrap (once)

1. `vnt repack --wrap-test`, then `vnt install`, and start a new game. The first lines show a ruler and an
   English sample.
2. Count the ruler's digits per row and apply the width with `vnt config wrap-width <n>`, as the wrap test's
   instructions say.
3. `vnt uninstall` removes the test patch.
4. `vnt repack --test` does the same with more: after the ruler, narration, a speaker with a test name, a line
   that fills the window, one too long for it, symbols, choices and interface text, from `test-run.json`
   ([TEST-PATCH.md](TEST-PATCH.md)).
5. **Which script does a new game open with?** `vnt repack --flag-scripts`, then `vnt install`: the first line of
   every script shows its name, so a new game's first line names it. Pass it to the tests with `--script`.

### 6. Pick the model *(phase 7)*

1. Run `vnt config model` and choose **Anthropic**.
2. If no key is saved yet, vnt asks for it.
3. Choose **Claude Opus 5.5** from your account's model list, which vnt fetches from Anthropic with its context
   size and price.

### 7. Give the AI context *(phase 7)*

- **Find the game on VNDB:** `vnt context search`, then `vnt context fetch v12345` for the matching entry.
- **What it writes:** `context\characters.md`, `context\story.md`, and the official name readings into
  `names.json`.
- **Your part:** read them once.
- **Remaining names:** `vnt translate --names` translates speaker names VNDB didn't cover. Check `names.json`.
- **Glossary:** add recurring terms (places, items, clubs) to `glossary.json`.

### 8. Set the house style *(phase 7)*

Edit `prompt.md`:
- tone
- honorifics (kept by default, as in `Haru-san`)
- how each character talks
- punctuation

`vnt translate --show-prompt` shows exactly what Opus will receive.

### 9. Run a trial on one script *(phase 7)*

1. **Estimate:** `vnt translate --scripts 1_01.ks.scn --estimate` shows the expected cost and sends nothing.
2. **Translate:** `vnt translate --scripts 1_01.ks.scn` fills that script's translations, marked `machine`.
3. **Your part:** read the result in `translation\`.
4. **Not right yet?** Adjust `prompt.md` and run `vnt translate --scripts 1_01.ks.scn --retranslate`.

### 10. Translate the rest *(phase 7)*

- **Estimate:** `vnt translate --estimate`. For a large game, Opus is roughly $40 interactive or $20 in batch
  mode.
- **Batch mode (half price):** `vnt translate --batch` submits everything. Run it again later to collect the
  results.
- **Interactive:** `vnt translate` runs now, with progress and cost so far.
- **Interruptions:** Ctrl+C is safe. Running it again resumes, and finished lines are never paid for twice.
- **What can come back:**
  - **Refused:** lines Opus declines are marked `refused` and listed.
  - **Too long:** lines too long for the window are retried shorter, and otherwise drawn smaller.

### 11. Review, build and play

- **Progress:** `vnt status` shows it per script, separating `machine` lines from `reviewed` ones.
- **Problems:** `vnt validate` lists broken codes and lines too long for the window, even drawn smaller.
- **Your edits:** fix any line directly in its `translation` field. Lines you change become `reviewed`.
- **Build:** `vnt import`, then `vnt repack`, which wraps every line to the window and builds the patch.
- **Install:** `vnt install` copies the patch into the game folder with a backup. Start the game.
- **Remove:** `vnt uninstall` puts the game back as it was.

## Later

**When the game gets an official update:** run `vnt unpack` again, then `vnt export`.
- **Kept:** translations of lines that didn't change.
- **Changed lines:** their old translations move to a `removed` list in their file.
- **Fill the gaps:** `vnt translate` *(phase 7)* translates only the new and changed lines.

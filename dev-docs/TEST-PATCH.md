# Test patch (`vnt repack --test`)

Before paying for an AI run, a translator wants to see how vnt's English looks in the game: narration, a speaker
and the name plate, a line long enough to wrap, one too long for the window, choices and the interface, and the
width of the message window. `vnt repack --test` builds a patch in which the first lines of the story script are
replaced by fixed English from `test-run.json`, each with the speaker the file gives it, the way `vnt repack
--wrap-test` builds its ruler. Nothing in the project's `translation/` or `store/` changes, so there is nothing to
clean up afterwards: the next `vnt repack` builds the real patch again.

## Status (2026-11-27): built; checked in Tsukikage

Designed with the user on 2026-11-27 and built the same day, in three rounds:

1. **First build:** each case took the first line that suited it (narration for T1, a new speaker for T2), sized its
   text (a ruler repeated to 100 digits, a sample repeated to fill the window, an overflow line grown one word past
   it, a choice shortened to its room) and kept the line's codes and speaker.
2. **After the user's look at the output:** the cases spread out, with Japanese between them, and the sized texts looked
   wrong in BLOODY RONDO (a sample cut mid-sentence, an overflow line repeating "T5: Too long for"). So the dialogue
   cases took the script's first lines, one after another, and each text went in exactly as written.
3. **After the user's check in BLOODY RONDO:** T2 and T3 had no name plate, since `OP001.TXT` opens with eight
   narration lines. Inserting new lines before the first one was weighed and dropped: `.scn` would need new texts,
   command references and state snapshots, while replacing keeps the game's own surroundings (save points, labels,
   page ends, snapshots). So each test line now shows its case's speaker, set by the script format, whatever the
   game's line was.

- **Code:**
  - `Vnt.Core/Storage/TestRunFile.cs`: the file, `EnsureAsync`, and a refusal of files from round 1 or 2.
  - `Vnt.Core/Pipeline/TestRun.json`: the built-in cases.
  - `Vnt.Core/Pipeline/TestPatch.cs`: placing the cases, the checks, the report.
  - `IScriptFormat.CanSetSpeakers` and `PatchContent.Speakers`, and each format's `Inject`.
  - The test branch of `Repacker`, and `repack --test` in `CommandCatalog` and `PipelineCommands`.
- **`--wrap-test`** runs on the same code with its own built-in cases (`TestPatch.WrapTestCases`), which keep the
  lines' speakers and are the only ones vnt sizes; its output and its three CLI tests are unchanged.
- **The test games** (`repack --test` right after `unpack`, built-in cases, read back from the patch): in all eight, the
  story script's first line is the ruler, then T1 to T8 follow in order with no Japanese line between them; the ruler
  and T1 show no name, T2 "Testa", T3 "Maximilian Testa"; no case is skipped.

  | Game | Story script (guessed by name) | T5 (329 characters) |
  |---|---|---|
  | BLOODY RONDO | `AR001.TXT` (a new game opens in `OP001.TXT`) | split into 3 messages |
  | Libra | `E-AO01_01.TXT` (a new game opens in `E-KYO01_01.TXT`) | split into 2 messages |
  | NUKITASHI | `01_C_00.TXT` | split into 2 messages |
  | Nikuniku | `scn/s101.txt.scn` | runs past the window, even at 80% |
  | Tsukikage | `scn/00_01.txt.scn` | runs past the window, even at 80% |
  | Beyond Clouds | `1_01.ks.scn` | runs past the window |
  | Meiki | `scenario/scenario01-1.ks` | runs past the window |
  | SINCLIENT | `scenario/test.ks` (a new game opens in `01_02.ks`) | runs past the window |

  - **Elsewhere and not in the game:** choices are in the story script for the three `.scn` games, in
    `SRC_MAIN.SCN` for Shiina Rio, and missing from Meiki and SINCLIENT; no game has scene titles; interface text
    is in another script everywhere.
  - **Drawing smaller:** T5 is too long even at 80% in Nikuniku and Tsukikage, the games that shrink lines; a shorter
    T5 in `test-run.json` shows the shrinking.
  - **The start script:** the name-order guess is wrong for three games, which `--script` corrects. Detecting it is
    possible for Shiina Rio (the event table in `START.SCN`) and KAGEX (`start.ks`), not classic KAG; not built.
  - **Other findings:** the first symbols text had `& … ;`, which KAGEX's `.scn` reads as an image code (`&[^;]*;`),
    so it was reworded; `wrap` is settable rather than init-only, because the generated JSON code gives init-only
    properties missing from the file their type's default (false).
- **In Tsukikage (the user, 2026-11-27):** the ruler and T1 to T5 showed, then T6 stopped the game with "Syntax error"
  (`start.ks` line 20, `[sceneplay]`). The game's `savedata/krkr.console.log` showed why: KAGEX evaluates a line's
  speech copy as a TJS string before playing it, and the `&` of `50% & more` started an expression. Bugs for real
  translations too, fixed in two steps: `.scn` messages get a `\` before `%`, `$`, `&`, `#` and `\`, as KAGEX's own
  converter writes them for its text renderer; speech copies hold `&` and `$` as `＆` and `＄`, and a text without
  copies gets them when needed (details in [tsukikage.md](games/tsukikage.md#in-game-tests)). With both, the user
  reported that the test went fine.
- **In-game checks still to do,** one game per row of [Speakers](#speakers): BLOODY RONDO (Shiina Rio), Meiki (KAG tag
  mode) and SINCLIENT (KAG line mode); `.scn` is done (Tsukikage).
- **Tests:** `Vnt.Core.Tests/TestPatchTests.cs`, `Vnt.Cli.Tests/TestPatchTests.cs`, the speaker tests of
  `RioTxtScriptFormatTests`, `KsScriptFormatTests` and `ScnScriptFormatTests`, and `TestPatch_PutsTheBuiltInCasesIntoTheGame`
  in `KiriKiriGameTests` and `ShiinaRioGameTests`.

## Decisions

| Topic | Decision |
|---|---|
| The command | `vnt repack --test [--script <path>]`, next to `--wrap-test`. It needs only `unpack`: no `export`, `import`, AI model or API key. |
| What the patch holds | Only the test lines, like `--wrap-test`. Imported translations aren't included, so the result is predictable and nothing half-finished gets mixed in. |
| Project files | Untouched: the test lines go straight from the cases into the patch. No new status, no new field, no cleanup command. |
| Which lines | The dialogue cases replace the story script's first dialogue lines, one each, in the order of the file, whatever those lines were. Choices, titles and interface text take the first line of their kind. |
| Speakers | `"speaker": "Testa"` shows a name plate "Testa" on that line only; leaving it out makes the line narration. No name is changed globally, so `names.json` and the name tables aren't used. |
| Exact text | Each text goes into the patch exactly as written, without the line's own codes, never repeated or shortened. It's wrapped when the patch is built, from the current word-wrap settings. |
| The ruler | A case like any other: 100 digits written out, with `"wrap": false`, so the game breaks it where its own window ends. When a case of digits isn't wrapped, the output prints the calibration steps. |
| `--wrap-test` | Kept, with the same output, as a shortcut for a built-in set of cases (ruler, sample, shrunk line, closing line) on the same code. |
| The patch file | The same name and folder as the real patch (`build/`): the test patch replaces it until the next `vnt repack`, and the output says so. |
| Every engine | Only `IScriptFormat` and the pipeline are used, no engine code. A kind of text a game doesn't have, such as choices in KAG `.ks` or titles outside `.scn`, is reported as not in this game. |
| Dropped alternatives | `translate --test` writing into `translation/`, with a `test` status and an `undo` command; a `test/` folder or mini project with `install --test`; `translate --wrap-test`; inserting the test lines before the first one instead of replacing lines. |

## The flow

```
vnt init <game folder>            once
vnt unpack                        once
vnt repack --test                 creates test-run.json the first time, builds the test patch
vnt install
                                  … check the game; edit test-run.json or 'vnt config wrap-width' and repeat …
vnt repack, then vnt install      the real patch (or vnt uninstall)
```

- **`--script <path>`:** puts the dialogue cases in that script instead, by path or file name.
- **Not combined with:** `--wrap-test` (usage error).
- **When no case finds a line:** it stops and lists why for each case.

## test-run.json

Created by the first `repack --test` from `test-run-template.json` next to `vnt.exe` when there is one, otherwise
from the default built into vnt, the same way `prompt.md` is made. Every text except the ruler starts with a `Tn:`
marker so what's on screen can be matched with vnt's list.

```json
{
  "formatVersion": 1,
  "cases": [
    { "id": "ruler", "wrap": false, "text": "1234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890" },
    { "id": "narrator", "text": "T1: Narration. No name plate should show for this line." },
    { "id": "speaker", "speaker": "Testa", "text": "T2: A spoken line. The name plate should read Testa." },
    { "id": "long-name", "speaker": "Maximilian Testa", "text": "T3: The name plate should show the whole name, Maximilian Testa." },
    { "id": "wrap", "text": "T4: Word wrap. Words should never be cut in two, and no row should run past the right edge of the message window." },
    { "id": "overflow", "text": "T5: Too long for the window. This line is longer than the message window can hold at the normal size, so vnt draws it smaller to keep it inside the window, or splits it into two messages, one click each, in games that can't change the size. If neither works, it runs past the bottom of the window, which is what this line checks." },
    { "id": "symbols", "text": "T6: Symbols: \"quotes\", it's 1,234.5; 50% & more! Really? (yes/no) a-b: end." },
    { "id": "typography", "text": "T7: Typography: “curly quotes,” ‘single ones,’ an ellipsis… and a dash — here." },
    { "id": "short", "text": "T8: Hm." },
    { "id": "choice", "kind": "choice", "text": "T9: First choice" },
    { "id": "long-choice", "kind": "choice", "text": "T10: A longer choice, to see the box's width" },
    { "id": "title", "kind": "title", "text": "T11: Chapter title" },
    { "id": "interface", "kind": "system", "note": "menu", "text": "T12 Menu" }
  ]
}
```

| Field | Meaning |
|---|---|
| `id` | The case's name in vnt's output. |
| `kind` | `dialogue` (the default), `choice`, `title` or `system`. |
| `speaker` | Dialogue only: the name the line's name plate shows. Left out: narration. |
| `text` | The English, put into the patch exactly as written. |
| `wrap` | `false`: not word-wrapped, so the game breaks it itself (the ruler). Left out: wrapped like any translation. |
| `note` | Interface text: prefer a line whose note contains this, such as `menu` for an item of the window's menu bar. |

A file from round 1 or 2 has `"speaker": "none"` or `"any"`; it's refused with a message to delete it.

## Default cases

| Case | What it checks | Notes |
|---|---|---|
| ruler | The window's width, for `wrap.width` | The output prints the calibration steps |
| T1 narrator | No name plate on narration | |
| T2 speaker | The name plate shows a name | No face: the game doesn't know the name |
| T3 long-name | The name plate's width | Shiina Rio's plate holds 18 bytes; `CheckName` enforces it |
| T4 wrap | Words wrap inside the window, nothing past the right edge | 113 characters: 2 or 3 rows in the test games |
| T5 overflow | A line too long for the window | 329 characters. KiriKiri: drawn smaller (`[font size]`, `%90;`) when `minScale` allows and it fits; Shiina Rio: split into messages; otherwise it runs past |
| T6 symbols | Characters the script format treats specially | KAG escapes `[`; `.scn` messages escape `%`, `$`, `&`, `#` and `\`, and their speech copies avoid `&` and `$`; Shiina Rio refuses some characters, and the case is then skipped with the reason |
| T7 typography | Curly quotes, ellipsis, dash | Shiina Rio turns them into ASCII, as for real translations; on KiriKiri, the game's font shows whether it has them. No accented letters, which Shift-JIS can't hold |
| T8 short | A nearly empty window | |
| T9, T10 choice | The choice box, short and long | Consecutive options of one menu; none in KAG `.ks`. T10 is 44 characters, the most Shiina Rio's box holds |
| T11 title | Scene titles in save slots and the backlog | `.scn` only |
| T12 interface | A menu bar item or message box | Short: Shiina Rio `.SCN` has a fixed room per text |

The output also reminds the user to check the backlog, a save slot, and skip and auto mode. Images aren't covered:
fixed text can't test pictures.

## Placing the cases

1. **Script:** the one named with `--script`, or the first story script: the first with speakers and at least three
   dialogue lines.
2. **Dialogue cases** take the script's dialogue lines from the first one, one each, in the order of the file. A case
   that takes no line (a text or a speaker name the format refuses) leaves its line to the next case, so the test
   lines stay one after another. Cases past the script's end are reported, with a hint to choose a longer script.
3. **Speakers:** see below. Where a script can't set them (`CanSetSpeakers` false), the line keeps its own speaker
   and the report says which name plate shows.
4. **Choices, titles and interface text:** the first free line of their kind in that script, then in the first script
   that has one; interface text prefers a line whose note has the case's `note`. The output says where, so the player
   can save before it.
5. **Checks:** each text is checked with `format.CheckTranslation(unit, text)`, and each speaker name with every
   format's `CheckName`. A case that fails is skipped with the reason and never stops the build.
6. **Building:** each test line goes through the same steps as a real translation (`PrepareTranslation`, `Fit` with
   word wrap, drawing smaller or splitting, `Inject`, encryption), except the ruler, which isn't wrapped. The output
   says how many rows each line takes, at what size, or into how many messages it was split.

## Speakers

`IScriptFormat.CanSetSpeakers(path, data)` says whether `Inject` can give single translated lines of a script another
shown speaker, or none; `PatchContent.Speakers` carries them (line ID → name, or empty for none), and `names.json`
doesn't apply to those lines.

| Format | Narration line → a name | Spoken line → another name | Spoken line → narration |
|---|---|---|---|
| Shiina Rio `.TXT` | a `【name】` line before the message | its `【…】` line becomes a plain `【name】` (an `,1` after it would hide the plate) | its `【…】` line is removed |
| KAG, tag mode (Meiki) | a copy of the script's first name tag, such as `[name fn="name"]`, before the message; a script without one can't | the tag's value | the tag is removed |
| KAG, line mode (SINCLIENT) | the line gets a page of its own: a blank line and `【lookup/name】` before it, the lookup being the first name the script looks characters up by | the same | a page of its own without a name line |
| `.scn` | the display name, and the name set to the first character name the script uses (the game looks characters up by name) | the display name | name and display name cleared (v1; in v2 the name is shared by the text's dialogues, so only the display name) |

- **Line mode:** a name line names the page up to the next blank line. A line first on its page takes over the page's
  name line instead of getting a blank line before it; when the original page goes on after the line, a blank line
  and the page's own name line follow it.
- **A test name** isn't in the tables the game looks speakers up in, so it shows without a face; a borrowed lookup
  name may bring that character's face or voice, and a voice the game's line had may still play. None of it matters
  for a test.

## Output (example)

```
Project: SomeVN
Built a test patch: C:\Tools\vnt\projects\SomeVN\build\patch2.xp3
It replaces the real patch until you run 'vnt repack'. The cases are in test-run.json.
Current word wrap: 69 columns, up to 4 lines.

In scenario/scenario01-1.ks (start a new game), from its first line, one after another:
  ruler            #label000002.0  narration, not wrapped: the game breaks it where its window ends
  T1 narrator      #label000003.0  narration, 1 row
  T2 speaker       #label000004.0  name plate "Testa", 1 row
  T3 long-name     #label000005.0  name plate "Maximilian Testa", 1 row
  …

Elsewhere (save before it):
  T12 interface    others/AfterInit.tjs#142.0  menu item

Not in this game:
  T9 choice        no choices
  T10 long-choice  no choices
  T11 title        no scene titles

The ruler: count the characters on its first row: complete groups x 10 plus the last digit (a final 0 counts as 10).
Set the width with 'vnt config wrap-width <n>', where n is that count x 1 columns.

Next: run 'vnt install' and start a new game. Also check the backlog, a save slot, and skip and auto mode.
When done, run 'vnt repack' and 'vnt install' for the real patch, or 'vnt uninstall'.
```

## Tests

- **`Vnt.Core.Tests`:** the first lines in order with their cases' speakers, or the lines' own where a script can't
  set them; exact text and how it fits; the ruler; `--wrap-test`'s own lines; skipped cases leaving their line to the
  next; choices and the rest from another script; a script too short; the built-in file and the template; a file from
  an earlier round refused.
- **Formats:** each of Shiina Rio `.TXT`, KAG tag mode, KAG line mode and `.scn` names a narration line, renames a
  spoken one and clears one, read back with the format.
- **`Vnt.Cli.Tests`:** right after `unpack`; the patch's lines and speakers; project files byte for byte the same;
  editing `test-run.json`; the template; `--script`; a script that can't set speakers; a game without choices.
- **Real games:** `repack --test` after `unpack` in `KiriKiriGameTests` and `ShiinaRioGameTests`: the ruler first, the
  cases in order with no Japanese between, the speakers, the choice, nothing changed in `store/`. The tests don't
  install.

## Docs

- **`docs/commands/repack.md`:** the `--test` section: the flow, the speakers, `test-run.json`, the output and the ruler.
- **`docs/word-wrap.md`**, **`docs/getting-started.md`**, `dev-docs/PLAN.md` Status, `dev-docs/JOURNEY.md`, and the
  in-game steps of the `new-game-bringup` and `encrypted-games` skills.

## Script flags

`vnt repack --flag-scripts` (asked for by the user on 2026-11-27, built the same day): the real patch, with the first
dialogue line of every script replaced by the script's path as in `translation/` without `.json` (`OP001.TXT`). A new
game's first line then names the script it opens with, on every engine, without reverse engineering; and each script
the game moves on to shows its name as play reaches its first line.

- **Decisions (the user's):** the name replaces the line rather than being added above it, so it shows in the game
  whatever the line was; every script's first dialogue line; the option is `--flag-scripts`.
- **Why replacing is simple:** the name goes in as the line's translation, so no format needed changes. Keeping the
  line's Japanese under the name would have needed each format's `Inject` to keep untranslated text as it is: Shiina
  Rio's writer turns `…` into `...` and trims `　`, and KAG and `.scn` escape ruby brackets in translations.
- **The rest of the patch:** translations, names, name tables and edited pictures as for `vnt repack`; scripts with
  nothing translated go in for their flag. Not with `--test` or `--wrap-test`. Nothing in `store/` or `translation/`
  changes.
- **Not flagged:** scripts without a dialogue line (only choices or interface text: `.tjs`, Shiina Rio `.SCN`), and
  names the game can't show in any form; the output lists both.
- **Characters:** a name the format refuses (`CheckTranslation`) gets full-width forms of the ASCII symbols it refuses
  on their own, then of every symbol, then of every character. Shiina Rio refuses `_`, so Libra's `E-KYO01_01.TXT`
  shows as `E-KYO01＿01.TXT`.
- **Code:** `Vnt.Core/Pipeline/ScriptFlags.cs`, the `FlagScripts` branch of `Repacker`, and `repack --flag-scripts`
  in `CommandCatalog` and `PipelineCommands`.
- **Tests:** `ScriptFlagsTests` (Core), `FlagScriptsTests` (CLI, fake engine), and
  `FlagScripts_ShowEachScriptsNameOnItsFirstLine` per engine: right after `unpack`, every script with dialogue, read
  back from the patch, has its name as its first dialogue line with that line's speaker, and every other line as
  before.
- **The test games** (right after `unpack`, read back from the patch): no name refused, and every other line as
  before.

  | Game | Flagged | Not flagged (no dialogue) | Names with full-width characters |
  |---|---|---|---|
  | Beyond Clouds | 110 (108 `.scn`, 2 `.ks`) | 44 `.tjs` | none |
  | Nikuniku | 75 (69 `.scn`, 6 `.ks`) | 35 `.tjs` | none |
  | Meiki | 97 `.ks` | 6 `.tjs` | none |
  | Tsukikage | 90 (87 `.scn`, 3 `.ks`) | 4 `.tjs` | none |
  | SINCLIENT | 241 `.ks` | 26 `.tjs` | none |
  | BLOODY RONDO | 80 `.TXT` | `SRC_MAIN.SCN`, `START.SCN` | none |
  | Libra | 131 `.TXT` | `PLAUNCH.SCN`, `SRC_MAIN.SCN`, `START.SCN` | all 131 (`E-KYO01＿01.TXT`) |
  | NUKITASHI | 133 `.TXT` | `PLAUNCH.SCN`, `SRC_MAIN.SCN`, `START.SCN` | 132 (`01＿C＿00.TXT`) |

  NUKITASHI's 133rd is the font's license in `NUKITASHI_D.WAR`, which reads as messages, so that archive is rebuilt
  too ([nukitashi.md](games/nukitashi.md)).
- **Not done:** checking it in a game.

## Later

- **Detecting the start script:** Shiina Rio's `START.SCN` event table and KAGEX's `start.ks` (researched 2026-11-27).
  `--flag-scripts` shows it in the game instead, on every engine.
- **Missing glyphs:** list the test characters the game's font has no glyph for. Both font classes have `HasGlyph`;
  it would move onto `IFontMetrics`.
- **Every line:** a mode that puts a short marker (its ID) into every line of every script, to check that the game
  runs with every script patched.
- **Keeping the real patch:** build the test patch into its own folder, so the real patch in `build/` survives a test.
- **Dropping `--wrap-test`:** once the docs and skills point to `--test`.

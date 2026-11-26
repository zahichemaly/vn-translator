# vnt: VN Translator

A command-line tool that unpacks a Japanese visual novel's text, exports it to JSON for translation, and repacks
the translation into a patch the game loads. KiriKiri is the first engine. User docs: [README.md](README.md) and
the site in [docs/](docs/index.md). Plan and decisions: [dev-docs/PLAN.md](dev-docs/PLAN.md).

## Layout

- **`src/Vnt.Core`:** engine-agnostic: models, the unpack/export/import/repack/install pipeline, storage, word wrap
  (`Text/`).
- **`src/Vnt.KiriKiri`:** XP3 archives (`Xp3/`), PSB and `.scn` scenarios (`Psb/`, `Scn/`), KAG text decoding, fonts.
- **`src/Vnt.ShiinaRio`:** Shiina Rio (phase 8): `RIO.INI`, the registry's install folder, WARC archives (`Warc/`),
  `.TXT` story scripts (`Txt/`), the choice menus of compiled `.SCN` scripts (`Scn/`), inspect. Plan:
  [dev-docs/PHASE-8-SHIINA-RIO.md](dev-docs/PHASE-8-SHIINA-RIO.md).
  - **`Warc/KnownSchemes.json`:** known games' 2.49+ extra steps and decode tables, built into `vnt.exe`. It is
    imported from GARbro's database by `.claude/skills/new-game-bringup/scripts/garbro_schemes.py`; regenerate it
    with that script, never edit it by hand. Credited in `THIRD-PARTY-NOTICES.md`.
- **`src/Vnt.Translation`:** AI translation (phase 7), with no engine or console code:
  - `Providers/`: Anthropic, OpenAI and local servers, over our own HTTP code (`Http/JsonHttp.cs`)
  - `Context/`: VNDB
  - API keys, the price table, the golden prompt, batching, answer checks, the cache, batch jobs and the runner
- **`src/Vnt.Cli`:** the `vnt` commands. The interactive model choice is in `Commands/TranslationCommands.cs`.
- **`tests/`:** MSTest projects. `tests/Shared/` is compiled into each of them. Fakes are in
  `tests/Vnt.Cli.Tests/Fakes`. The fake AI provider (`tests/Vnt.Translation.Tests/FakeTranslationProvider.cs`) is
  compiled into the CLI tests too, with `FakeHttpHandler` and `VndbFixtures`. Tests never reach a real AI
  service or VNDB: provider tests answer with recorded responses in the shapes the APIs document.
- **`docs/`:** the user documentation, published as a public GitHub Pages site (Just the Docs theme,
  `docs/_config.yml`). Everything in it is published, so nothing internal goes here.
  - **Pages:** `index.md`, `getting-started.md`, `commands.md` with one page per command in `commands/`, and the
    guides. Each page needs front matter (`title`, `nav_order`, and `parent: Commands` for command pages).
  - **Liquid:** a page containing `{{` or `{%` must wrap its body in `<!-- {% raw %} -->` …
    `<!-- {% endraw %} -->`, or the Pages build fails.
  - **When a command changes,** update its page in `docs/commands/`.
- **`dev-docs/`:** internal documents, not published: the plan (`PLAN.md`), the Phase 7 plan, the user journey
  (`JOURNEY.md`), and one `TEST-GAMEn.md` per test game. Code comments may point here, but nothing vnt prints
  may: users have only `vnt.exe`. Messages say what to do instead.
- **`games/`:** a place to keep test games locally, one folder per game. Git ignores everything in it except
  `.gitkeep`: game files are gigabytes and copyrighted, and are never committed.

## Rules

- **Standard library only:** the shipped program uses only the .NET standard library, with no NuGet packages in
  `src/`. Calling Windows DLLs directly (P/Invoke) is fine. Third-party data that ships (GARbro's, so far) is
  credited in `THIRD-PARTY-NOTICES.md`.
- **Tests:** MSTest (`MSTest.Sdk`) is allowed in tests only.
- **Build settings:**
  - warnings are errors
  - nullable is on
  - the trim analyzer runs on every `src/` project, because `vnt.exe` is published trimmed and single-file
- **Commits:** commit and push only when asked. Commits go straight to `main`, as so far.
- **Docs:**
  - **Style:** plain sentences, short bullets with bold lead-ins.
  - **Findings:** record what a game teaches in its `dev-docs/TEST-GAMEn.md`.
  - **Status:** keep the "Status" section of `dev-docs/PLAN.md` current.

## Commands

`dotnet` isn't on Git Bash's PATH on this machine; use the full path (PowerShell shown):

```powershell
& "C:\Program Files\dotnet\dotnet.exe" build
& "C:\Program Files\dotnet\dotnet.exe" test
& "C:\Program Files\dotnet\dotnet.exe" publish src/Vnt.Cli -c Release -r win-x64
```

- **Published exe:** `artifacts/publish/Vnt.Cli/release_win-x64/vnt.exe`.
- **Manual runs:** copy the exe into a scratch folder. Its projects go to `projects/` next to it, and
  `vnt.settings.json` remembers the active project.
- **Real-game tests:** set the game folders first, from the repo root. The tests are skipped otherwise:

  ```powershell
  $env:VNT_TEST_GAME = "$PWD\games\vn-game1"; $env:VNT_TEST_GAME2 = "$PWD\games\vn-game2"; $env:VNT_TEST_GAME3 = "$PWD\games\vn-game3"; $env:VNT_TEST_GAME5 = "$PWD\games\vn-game5"; $env:VNT_TEST_GAME6 = "D:\VNs\Libra"
  ```

  The second game's tests read the extracted files in `vn-game2\data`, checked against `data.xp3`'s index; the fifth
  game's read the 88 scripts extracted from `BR_T.WAR` in `vn-game5\data`. The sixth game (Shiina Rio 2.50) is an
  installed copy outside the repo.

## Pitfalls

- **Clean game folders:** real-game tests expect each game folder to hold only the game's own archives.
  - **After in-game checks:** run `vnt uninstall`. An installed test patch changes the patch name the tests
    expect, and they fail.
  - **Close the game first:** a running game locks `patch.xp3`.
  - **Shiina Rio games read the registered install:** the fifth game, started from `games/vn-game5`, still reads
    the folder its registry key names (`InstPath`). In-game checks go into that folder.
- **Line endings:** the working copy mixes CRLF and LF files.
  - **The Edit tool:** keeps each file's line endings.
  - **Scripts that rewrite files:** keep the file's line endings too (read the bytes, replace, write them back).
- **No code in shell heredocs:** inline heredocs altered backslash escapes (`\n`, `\\`, `\r`) and broke C# test
  strings. Write scripts and code with the file tool, then run them.
- **Python for probes:** Python is used only for the probe scripts in `.claude/skills/`. Run it with
  `python -I -X utf8 …`, because the console is cp932 and Japanese otherwise fails to print.
- **Test expectations:** counts in real-game tests come from independent probes. When a number disagrees,
  re-measure with a second method before changing either side.
- **Raw strings in tests take the file's line endings:** Git checks files out with CRLF here (`core.autocrlf`),
  so a multi-line raw string compared with "\n" text must be normalized (`ReplaceLineEndings("\n")`).
- **Output lines end in "\r\n":** `WriteLine` on Windows. Assert on one output line at a time.
- **API keys in manual runs:** `vnt config api-key` writes to the real `%LOCALAPPDATA%\vnt\keys.json`. Use an
  environment variable (`ANTHROPIC_API_KEY`) for a throwaway test instead.

## Skills

- **`new-game-bringup`:** testing vnt on a game it hasn't seen, or a game where vnt finds no text or the patch
  misbehaves.
- **`encrypted-games`:** archives that fail their checksums, `--from-folder`, the patch key, "invalid psb file".

# vnt: VN Translator

A command-line tool that unpacks a Japanese visual novel's text, exports it to JSON for translation, and repacks
the translation into a patch the game loads. KiriKiri is the first engine. User docs: the site in
[docs/](docs/index.md); [README.md](README.md) stays minimal and links to it. Plan and decisions:
[dev-docs/PLAN.md](dev-docs/PLAN.md).

## Layout

- **`src/Vnt.Core`:** engine-agnostic: models, the unpack/export/import/repack/install pipeline, storage, word wrap
  (`Text/`), and images (`Images/`: our own PNG writer and reader, and the hook for an engine's own image formats).
- **`src/Vnt.KiriKiri`:** XP3 archives (`Xp3/`), PSB and `.scn` scenarios (`Psb/`, `Scn/`), KAG text decoding, fonts,
  and `.pimg` menus (`Pimg/`), whose layers are TLG5 pictures (`Tlg/`).
  - **cxdec encryption:** `Xp3/Cxdec.cs` (ported from GARbro), and `Xp3/CxdecKeySearch.cs`, which works out a game's
    keys from its plugin and archives.
  - **`Xp3/KnownCxdecBlocks.json`:** the control blocks of the 63 cxdec games whose plugin hides it, built into
    `vnt.exe`. It is imported from GARbro's database by `.claude/skills/encrypted-games/scripts/garbro_cxdec.py
    --export`; regenerate it with that script, never edit it by hand. Credited in `THIRD-PARTY-NOTICES.md`.
- **`src/Vnt.ShiinaRio`:** Shiina Rio (phase 8): `RIO.INI`, the registry's install folder, WARC archives (`Warc/`),
  `.TXT` story scripts (`Txt/`), the choice menus and interface text of compiled `.SCN` scripts (`Scn/`), `.S25`
  pictures (`S25/`), inspect. Plan:
  [dev-docs/PHASE-8-SHIINA-RIO.md](dev-docs/PHASE-8-SHIINA-RIO.md).
  - **`Warc/KnownSchemes.json`:** known games' 2.49+ extra steps and decode tables, built into `vnt.exe`. It is
    imported from GARbro's database by `.claude/skills/new-game-bringup/scripts/garbro_schemes.py`; regenerate it
    with that script, never edit it by hand. Credited in `THIRD-PARTY-NOTICES.md`.
- **`src/Vnt.SystemNNN`:** SystemNNN, Black Cyc's engine (phase 10): `.spt` scripts (`Spt/`), `.fxf` settings
  (`NnnSettings`) and the text the engine draws from them (`NnnSettingsTextFormat`), inspect. Its files are loose,
  so the game folder is the one "archive" (`NnnFiles`) and each changed file replaces itself with a `.BAK`; every
  patch carries `game.fxf` in single-byte mode for English (`IEngine.PatchSettings`), where text is plain ASCII and
  codes are letters (`NnnCodes`). Plan: [dev-docs/PHASE-10-SYSTEMNNN.md](dev-docs/PHASE-10-SYSTEMNNN.md).
- **`src/Vnt.Translation`:** AI translation (phase 7), with no engine or console code:
  - `Providers/`: Anthropic, OpenAI and local servers, over our own HTTP code (`Http/JsonHttp.cs`)
  - `Context/`: VNDB
  - API keys, the price table, the golden prompt, batching, answer checks, the cache, batch jobs and the runner
- **`src/Vnt.Workflows`:** what each command does, shared by `vnt.exe` and the app (phase 9.1), with no console code:
  - `Projects/`: init, projects, use and the settings; `Pipeline/`: inspect to uninstall; `Context/`: VNDB;
    `Translation/`: the model, API keys, translate and batches; `Editing/`: the app's editors (lines, names,
    glossary, the brief and context files, images, test cases)
  - **No questions:** a decision comes back as a result (unpack's `NeedsKeys`, translate's preflight), and progress
    as `IProgress<T>` records. The CLI asks and prints; the app shows dialogs and progress bars.
  - **`VntServices`:** what the workflows depend on (folders, engines, providers, VNDB); `ToolFolder` finds the
    folder the app shares with `vnt.exe`.
- **`src/Vnt.Cli`:** the `vnt` commands: parsing, help, questions and printing, with the work in `Vnt.Workflows`.
  The interactive model choice is in `Commands/TranslationCommands.cs`.
- **`src/Vnt.App`:** `vnt-app.exe`, the desktop app (WinUI 3, phase 9), which calls `Vnt.Workflows` directly and
  never runs `vnt.exe`. It ships unpackaged and self-contained in an `app\` folder beside `vnt.exe`, and uses
  `vnt.exe`'s folder for settings and projects. Plan: [dev-docs/PHASE-9-DESKTOP-APP.md](dev-docs/PHASE-9-DESKTOP-APP.md).
  - **Pages:** `Views/`, each with its view-model in `ViewModels/`, which calls only `Vnt.Workflows`.
  - **Editors:** their view-models derive from `EditorViewModel`: changes wait for Save, and leaving the page or
    closing the window asks first (`Views/UnsavedChanges.cs`). Interface images is the exception: each action
    writes at once.
  - **`AppSession`:** the open project, and the gate that lets one change run at a time, off the UI thread.
  - **`Fixes.cs`:** the button and the page for each `VntFix` action.
  - **One version:** the app, `vnt.exe` and the libraries share `<Version>` in `Directory.Build.props`, which release
    tags follow. Settings says when the `vnt.exe` beside the app is another version.
- **`tests/`:** MSTest projects. `tests/Shared/` is compiled into each of them. The game map (`tests/games.json`),
  read by `tests/Shared/TestGames.cs`, tells the real-game tests where each test game is. Fakes are in
  `tests/Vnt.Cli.Tests/Fakes`. The fake AI provider (`tests/Vnt.Translation.Tests/FakeTranslationProvider.cs`) is
  compiled into the CLI tests too, with `FakeHttpHandler` and `VndbFixtures`. `Vnt.Workflows.Tests` compiles all of
  them, and the CLI tests' `FakeEngine` and `FakeGame`. Tests never reach a real AI service or VNDB: provider tests
  answer with recorded responses in the shapes the APIs document.
- **`docs/`:** the user documentation, published as a public GitHub Pages site (Just the Docs theme,
  `docs/_config.yml`). Everything in it is published, so nothing internal goes here.
  - **Pages:** `index.md`, `getting-started.md`, `guides.md` with the guide pages under it, `commands.md` with one
    page per command in `commands/`, and `troubleshooting.md`. Each page needs front matter (`title`, `nav_order`,
    and `parent: Guides` or `parent: Commands` for the pages under those).
  - **Look:** our colors replace the theme's color schemes (`_sass/color_schemes/`), and the other styles are in
    `_sass/custom/custom.scss`. A list followed by `{: .vnt-cards }` (or `.vnt-cards .vnt-links` for link cards)
    is drawn as cards, and `{: .vnt-steps }` after a numbered list as numbered stages.
  - **Local preview:** GitHub Pages builds with the `github-pages` gem (Jekyll 3.10). Locally, run `jekyll build`
    from the folder of a Gemfile that names that gem, or Jekyll skips GitHub's settings and pages lose their layout.
  - **Liquid:** a page containing `{{` or `{%` must wrap its body in `<!-- {% raw %} -->` …
    `<!-- {% endraw %} -->`, or the Pages build fails.
  - **When a command changes,** update its page in `docs/commands/`.
- **`dev-docs/`:** internal documents, not published: the plan (`PLAN.md`), the Phase 7 plan, the user journey
  (`JOURNEY.md`), the list of test games (`GAMES.md`), and one note per test game in `games/`, named after it
  (`games/beyond-clouds.md`). Code comments may point here, but nothing vnt prints may: users have only `vnt.exe`.
  Messages say what to do instead.
- **`games/`:** a place to keep test games locally, one folder per game. Git ignores everything in it except
  `.gitkeep`: game files are gigabytes and copyrighted, and are never committed. Some test games live outside it;
  `tests/games.json` says where.

## Rules

- **Standard library only:** `vnt.exe` and the libraries use only the .NET standard library, with no NuGet packages.
  `Vnt.App` may also use the Windows App SDK (`Microsoft.WindowsAppSDK.WinUI`), and nothing else. Calling Windows
  DLLs directly (P/Invoke) is fine. Third-party data and code that ship (GARbro's, .NET, the Windows App SDK and
  WebView2's loader) are credited in `THIRD-PARTY-NOTICES.md`.
- **Tests:** MSTest (`MSTest.Sdk`) is allowed in tests only.
- **Errors that name a command take a fix:** `new VntException(problem, new VntFix(action, "Run 'vnt export'
  first."))`. The CLI prints the same sentence as before, and the app shows the fix as a button. `FixCoverageTests`
  counts the errors still without one; lower its counts, never raise them.
- **Build settings:**
  - warnings are errors
  - nullable is on
  - the trim analyzer runs on every `src/` project, because `vnt.exe` and `vnt-app.exe` are published trimmed
- **Commits:** commit and push only when asked. Commits go straight to `main`; the desktop app's phase 9 work, first
  on the `desktop-app` branch, was merged into it for 0.7.0.
- **Docs:**
  - **Style:** plain sentences, short bullets with bold lead-ins.
  - **Findings:** record what a game teaches in its `dev-docs/games/<game>.md`.
  - **Status:** keep the "Status" section of `dev-docs/PLAN.md` current.

## Commands

`dotnet` isn't on Git Bash's PATH on this machine; use the full path (PowerShell shown):

```powershell
& "C:\Program Files\dotnet\dotnet.exe" build
& "C:\Program Files\dotnet\dotnet.exe" test
& "C:\Program Files\dotnet\dotnet.exe" publish src/Vnt.Cli -c Release -r win-x64
```

- **Published release:** the publish lays out the release in `artifacts/publish/Vnt.Cli/release_win-x64/`: `vnt.exe`,
  the app in `app\`, `LICENSE` and `THIRD-PARTY-NOTICES.md`. The app comes from `PublishAppBeside` in
  `Vnt.Cli.csproj`; `-p:PublishApp=false` publishes `vnt.exe` alone.
- **The app's publish** keeps only WinUI's English strings (`KeepOnlyEnglishWinUIStrings` in `Vnt.App.csproj`), and
  copies the Windows App SDK's license terms and notice from its package (`WindowsAppSDK-license.txt`,
  `WindowsAppSDK-NOTICE.txt`). `vnt-app.exe --smoke-test <file>` writes what it found and how long it took to start,
  then closes. It writes settings too, so run it in a copy of the folder.
- **Releases:** pushing a tag such as `v0.7.0` runs `.github/workflows/release.yml`, which runs the publish above,
  checks that `vnt.exe` prints the version and that the app passes its smoke test in the zip's layout, and creates the
  GitHub release: a zip of the publish folder, and its SHA-256.
  - **The tag must match `<Version>`** in `Directory.Build.props`, or the workflow stops: bump it and commit first.
  - **No tests run there:** run them before tagging.
  - **A rehearsal:** run the workflow by hand (`workflow_dispatch`) to publish, lay out and check without releasing.
  - **Don't tag or push tags unless asked:** a tag publishes a release.
- **Manual runs:** use the debug build where it is, `artifacts/bin/Vnt.Cli/debug/vnt.exe`, after `dotnet build`;
  don't copy it into a scratch folder. Its projects go to `projects/` next to it (one per game, named after its
  map ID), and `vnt.settings.json` remembers the active project. Pass `--project <name>` to be sure which one runs.
  - **The app:** VS Code's "vnt-app" launch setting builds both and starts `artifacts/bin/Vnt.App/debug_win-x64/vnt-app.exe`
    with `--tool-dir artifacts/bin/Vnt.Cli/debug`, so it shows the debug `vnt.exe`'s projects.
  - **Starting on a page:** `--page <projects|new-project|overview|check-game|unpack|game-context|translate|lines|names|glossary|brief|images|test-run|review|build|project-settings|settings>`,
    with `--project <name>` or `--game <folder>`, for screenshots and UI Automation. The project pages show the
    project without making it active.
- **Real-game tests:** the game map, `tests/games.json`, gives each game's folder (`path`) and its notes (`notes`,
  `dev-docs/games/<id>.md`). Nothing to set: a game whose folder isn't on the PC is skipped. `dev-docs/GAMES.md`
  lists the games for people, without paths.
  - **Per engine:** `tests/Vnt.Cli.Tests/Games/KiriKiriGameTests.cs`, `ShiinaRioGameTests.cs` and
    `SystemNNNGameTests.cs` run the whole pipeline on every game of their engine in the map, translating dialogue,
    a name, interface text or a choice, and an image.
  - **Per game:** `tests/Vnt.KiriKiri.Tests/Games/`, `tests/Vnt.ShiinaRio.Tests/Games/` and
    `tests/Vnt.SystemNNN.Tests/Games/`, one class per game.
  - **Paths:** set only in `tests/games.json`, relative to the repo root or absolute with `%VARIABLES%` instead of
    a user name. Notes, docs and skills never repeat them (`GameMapTests` checks the notes); a game that moves
    changes there alone.
  - **Encrypted games:** the pipeline tests unpack SINCLIENT and Nikuniku with `--decrypt` (keys worked out, or from
    GARbro's database). Tests of the `--from-folder` route decrypt the files they need into a temporary folder. A game
    the map gives a `fromFolder` would be unpacked from those extracted files instead; none has one now.

## Pitfalls

- **Clean game folders:** real-game tests expect each game folder to hold only the game's own archives.
  - **After in-game checks:** run `vnt uninstall`. An installed test patch changes the patch name the tests
    expect, and they fail.
  - **Close the game first:** a running game locks `patch.xp3`.
  - **Shiina Rio games read the registered install:** a Shiina Rio game reads its archives from the folder its
    registry key names (`InstPath`), wherever it's started from. The map's paths are those installs, so in-game
    checks go there.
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
- **Trimmed deps.json:** the runtime loads only the framework assemblies a trimmed program's deps.json names, and
  the SDK rewrote that list only when packages changed. `Directory.Build.props` deletes it before each publish; keep
  that target, or new code fails in the published app alone ("Could not load file or assembly").
- **WinUI and trimming (`Vnt.App`):**
  - **Keep `WindowsSdkPackageVersion` and `EnableMsixTooling`** in `Vnt.App.csproj`: without the first, publishing
    fails on trim warnings; without the second, the published app has no compiled pages and crashes at start.
  - **No collection expressions where WinUI expects `IEnumerable<T>`:** they fail the build (CsWinRT1032). Pass an
    array or a list.
  - **No `ObservableCollection` as an `ItemsSource`:** the published app crashed on one, though the analyzer is
    silent and the debug build runs. Bind a list, and give the property a new list when it changes.
  - **Check the published app:** run `app\vnt-app.exe --smoke-test <file>` in a copy of the publish folder after
    changing pages; trimming breaks only that build.
  - **Bindings:** `x:Bind` only, never `{Binding}`, which relies on reflection that trimming removes.

## Skills

- **`new-game-bringup`:** testing vnt on a game it hasn't seen, or a game where vnt finds no text or the patch
  misbehaves. It adds the game to the map and gives it a note and a test class.
- **`encrypted-games`:** archives that fail their checksums, `--from-folder`, the patch key, "invalid psb file".

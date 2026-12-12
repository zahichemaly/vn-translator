# Phase 9 — Desktop app (plan)

**Status:** done (2026-12-06). 0.7.0 is the first release with the app, and the `desktop-app` branch is merged into
`main`.
- **Milestones:** 9.0, the spike (2026-12-05); 9.1, `Vnt.Workflows`; 9.2, the shell, projects and settings; 9.3, the
  pipeline pages; 9.4, the AI pages; 9.6, the editors, which came before 9.5; and 9.5, shipping and docs (all
  2026-12-06). See [Spike results](#spike-results-90), [Workflows results](#workflows-results-91),
  [Shell results](#shell-results-92), [Pipeline results](#pipeline-results-93), [AI results](#ai-results-94),
  [Editor results](#editor-results-96) and [Shipping results](#shipping-results-95).
- **Enhancements after 9.4:** deleting a project, and a cleaner `bin\` folder; see
  [Enhancements after 9.4](#enhancements-after-94). The app's own version, also from then, gave way to one version
  in 9.5.
- **Settled:** every decision is made (see [Decisions](#decisions)). The app, `vnt-app.exe`, uses the Windows App
  SDK from NuGet and ships self-contained, as a folder of files beside `vnt.exe`.
- **Mockups:** all five approved (2026-12-06); see [Mockups](#mockups).
- **Not in 0.7.0:** double-clicking `vnt.exe` to open the app, and the app's offer of a Start menu entry. Both are
  still planned under [Starting the app](#starting-the-app).

## Shipping results (9.5)

The first release with the app, 0.7.0 (2026-12-06).

- **One version:** the app no longer has its own. It takes `<Version>` from `Directory.Build.props`, like `vnt.exe`,
  and both are 0.7.0.
  - **The title bar** shows "VN Translator App" and the version.
  - **Settings' footer** says "Version 0.7.0, the same as vnt.exe's.", or that the `vnt.exe` beside the app is
    another version ("they come from different releases. Unzip one release for both."), or that there's none.
- **`vnt app`:** a new command that starts `bin\vnt-app.exe` beside `vnt.exe`, on the active project's overview, or
  on the one `--project` names, or on the projects when there's no active project.
  - **It passes `--tool-dir`** with `vnt.exe`'s folder, so the app uses it even if `vnt.exe` is renamed.
  - **Started through the shell,** so the app doesn't inherit `vnt`'s output handles: a script or terminal reading
    that output would otherwise wait until the app closed. `CommandLine.Join` quotes the arguments, doubling the
    backslashes before a closing quote ("C:\\").
  - **Without the app:** "The desktop app isn't beside vnt.exe: there's no …\bin\vnt-app.exe. It comes in the release
    zip, in the bin folder: unzip all of it into …"
- **The release workflow** publishes both programs, lays out the zip (`vnt.exe`, `bin\`, `LICENSE`,
  `THIRD-PARTY-NOTICES.md`), checks that `vnt.exe --version` prints the version, and runs the app's smoke test in a
  copy of that layout. The report must say "started: yes", the version for both programs, and the copy as the tool
  folder.
  - **A rehearsal:** run by hand (`workflow_dispatch`), it does all that and releases nothing.
  - **The release notes** say to open `bin\vnt-app.exe` or run `vnt app` for the app, and `vnt.exe` for the CLI.
- **Notices:** `THIRD-PARTY-NOTICES.md` now covers .NET (both programs carry it), the Windows API projection
  (C#/WinRT), the Windows App SDK and WebView2's loader, which WinUI brings.
  - **The Windows App SDK** is under Microsoft's own license terms, not MIT: its files may be redistributed with an
    app, and the terms must reach its users. The app's build copies the package's `license.txt` and `NOTICE.txt`
    into `bin\` as `WindowsAppSDK-license.txt` and `WindowsAppSDK-NOTICE.txt`, so they match the version shipped.
- **Docs:** a "Desktop app" guide (first under Guides), a page for `vnt app`, and the app in the home page, Getting
  started, Troubleshooting (a new "Desktop app" section), the project folder guide and the README.
- **Checked:**
  - **A rehearsal of the workflow's steps on this PC,** on the published outputs: 141 files and 97 MB unzipped, a
    43 MB zip, and the smoke test in the copy reported "started: yes", 0.7.0 for both, and "Version 0.7.0, the same
    as vnt.exe's."
  - **`vnt app` from that copy** returned in 0.3 s with its output captured, and the app was running with
    `--tool-dir` and the copy's folder. An unknown `--project` and a missing `bin\` gave their errors.
  - **Tests:** the CLI tests have 188 (four for `vnt app`), and the workflow tests 57.
- **Dropped from 9.5 for now** (decided 2026-12-06): double-clicking `vnt.exe` to open the app, and the Start menu
  offer. The guide says how to pin `bin\vnt-app.exe` to Start or the taskbar instead.

## Mockups

Five clickable screens, all approved (2026-12-06), which 9.2 to 9.4 build in XAML:
[the design canvas on claude.ai](https://claude.ai/artifact/THJQDH4Pvd53VXrZkwNwkL) (private to its owner).

- **Screens:** Projects, New project, Project overview, Translate, and Build and install.
- **Data:** the debug `vnt.exe`'s real projects. The project pages show `beyond-clouds`: its counts, model, word
  wrap and game context.
- **Look:** WinUI 3's light theme, with WinUI's standard controls only: the Mica window, white cards, Segoe UI
  Variable, the Windows accent, and a navigation pane that lists the open project's pages.
- **Made up for the mockup:** the numbers of the running translation, and the installed patch after "Build and
  install".
- **Not drawn:** check the game, unpack, game context, review, the settings pages and the editors. They reuse the
  same parts.

## Editor results (9.6)

Done before 9.5 (2026-12-06), at the user's request, so the first release with the app has the editors too.

- **Six new pages,** under "Edit" in the pane, between Translate and Review:
  - **Lines:** every translation file in one virtualized list, with the selected line edited below it.
    - **Filters:** script, speaker, status (machine, reviewed, untranslated, refused or failed, with problems, not
      saved) and text, which searches the Japanese, the English, the line's ID and the speaker's names.
    - **The editor:** the Japanese with its placeholders as chips (a click inserts one), the English box, and
      validate's problems for the line, checked again as it's typed.
    - **Keys:** Ctrl+Enter approves the line and moves to the next, Ctrl+Up and Ctrl+Down move without approving,
      Enter in the list goes to the English box, and Ctrl+S saves.
    - **Status:** a line typed or changed by hand becomes `reviewed`, and so does an approved one; emptied, it's
      `untranslated`; typed back to what's saved, it isn't a change at all.
  - **Speaker names** (`names.json`): each name with its line count, the English, its problems, and a "Lines" button
    that opens Lines filtered to that speaker.
  - **Glossary** (`glossary.json`): terms with their English and note, added and removed, and "In N lines" for each,
    which opens Lines searching for the term. Terms the English misses are counted too.
  - **Brief and context:** `prompt.md`, `story.md` and `characters.md` in three tabs, "Start from the template" for
    the brief, and "Fill from VNDB" for the context files, which leads to Game context.
  - **Interface images:** a grid of the copies in `translation/images` beside the selected one and the game's
    picture, with filters (edited, not edited, with problems). Replace (with import's checks first), Restore the
    original, Open the copy in an image editor, and Check again after editing it outside.
  - **Test patch** (`test-run.json`): a card per case with its kind, speaker or note, text and word wrap; added,
    moved and removed. Until the file exists, the built-in cases show, and Save creates it.
- **Saving:** changes stay in the app until Save or Ctrl+S, and the header counts them ("2 lines not saved").
  - **Asking first:** leaving the page or closing the window with changes asks Save, Don't save or Cancel.
  - **While a change runs,** Save waits and says why. A translation that finishes reloads the page when nothing is
    unsaved, and otherwise says to save, then read again.
  - **Merged by line:** saving lines reads each file again and writes only the edited lines, so lines an AI run
    translated meanwhile stay. A line whose Japanese changed since it was read is skipped and reported.
  - **Images act at once:** Replace and Restore write the copy straight away; there's nothing to save.
- **Links into the editors:**
  - **Review:** each problem has a button for its editor: "Edit the line" opens Lines at the line with its script
    chosen, "Edit the name" opens Speaker names, and "Show the image" opens Interface images.
  - **Translate's summary:** "Show the empty lines" (refused and failed) or "Review the lines" (machine), and "Check
    the names" after translating names.
  - **Game context and Build** open Brief and context and Test patch instead of the files.
- **Library additions:** `Vnt.Workflows/Editing/`: `LinesWorkflow` and `LineFilter`, `NamesWorkflow`,
  `GlossaryWorkflow`, `TextFilesWorkflow`, `ImagesWorkflow` and `TestRunWorkflow`.
  - **`LineChecker`** in `Vnt.Core`: validate's checks of one line (placeholders, text the game would misread, length,
    glossary terms), which `Validator` now calls and the editor runs on each change. Validate's output is unchanged.
  - **Smaller ones:** `Placeholders.Split` for the chips, and `GoldenPrompt.ReadTemplateAsync` and
    `TestRunFile.ReadTemplateAsync` for the templates.
- **Checked in the app:** UI Automation on a copy of the SINCLIENT project (33,855 lines in 267 files), on the debug
  and the published app.
  - **Each editor:** two lines edited (one approved and moved past), Cancel and then Don't save when leaving, and
    Save; a name, a glossary term (counted in 274 lines), `story.md` (saved with the file's CRLF line endings), a
    test case (refused while empty, then saved), the images grid (406 images), and the question when closing.
  - **The done criterion:** `vnt import` on that project printed "Imported 267 files: 5 of 33,855 lines translated.",
    and the store had both edited lines as `reviewed`.
  - **Review to Lines:** a glossary warning's "Edit the line" opened the line with its script chosen: "Showing 51 of
    33,855 lines".
  - **Speed:** the published app's smoke test opened Lines on Bloody Rondo (32,741 lines in 81 scripts) in 163 ms,
    and every other editor in under 310 ms.
- **Tests:** `Vnt.Workflows.Tests` has 57, 11 of them for the editors: loading and filtering lines, settling a line's
  status, saved lines imported as `reviewed`, saving next to an AI run, names, the glossary, line endings kept,
  test cases and images.
- **WinUI lessons:**
  - **A TextBox answers at once:** setting a TwoWay-bound text makes the box write its own version back (with "\r"
    line breaks) before the setter returns. Set the view-model's state first, then raise PropertyChanged; otherwise
    a file read from disk shows as changed.
  - **A ComboBox keeps its index across new items:** given a new ItemsSource, it applies its old SelectedIndex and
    pushes it back through the binding, undoing a filter set just before. Ignore index changes while the options
    are replaced, then raise the index.
  - **UI Automation tests share the keyboard:** keys typed on the desktop while the app is in front reach the app.
    The checks read each box back after setting it.

## Enhancements after 9.4

Asked for after 9.4 (2026-12-06), before 9.5.

- **Two versions** (replaced by one version in 9.5): the app has its own, 0.0.1, in `Vnt.App.csproj`; `vnt.exe` and
  the libraries keep theirs (0.6.2) in `Directory.Build.props`.
  - **The title bar** shows "VN Translator App 0.0.1", and so do Task Manager and the taskbar.
  - **The Settings footer** shows the app's version, then the CLI's: "VN Translator App 0.0.1 · vnt CLI 0.6.2". The
    CLI's is read from the version resource of the `vnt.exe` in the tool folder, or says there's no `vnt.exe` there.
  - **The smoke test** reports both.
  - **Release tags** still follow the CLI's version; the release notes give the app's (settled in 9.5).
- **Deleting a project:** "Delete…" in a project card's menu (right-click), and a card at the end of Project settings.
  - **The question first:** the folder that goes to the Recycle Bin and the lines translated in it, whether the patch
    is uninstalled first, that the game isn't deleted, and whether it's the CLI's active project. Cancel is the
    default button.
  - **The patch first:** an installed patch is uninstalled before the folder goes, since the project's `backup\`
    holds the game files the patch replaced. Without the game folder, the dialog says the patch can't be uninstalled.
  - **The Recycle Bin:** the folder is moved there (`SHFileOperationW` with undo), so it can be restored. Where Windows
    can't recycle it, such as on a network drive, it asks whether to delete it for good; no keeps the project.
  - **Afterwards:** the CLI's active project is cleared when it was this one, the project's pages leave the pane,
    and back doesn't return to them.
  - **Refused:** when the game folder is inside the project's folder.
  - **No CLI command yet:** `ProjectWorkflow.PlanDeleteAsync` and `DeleteAsync` are ready for one.
- **Library additions:** `ToolFolder.CliVersion`, `ProjectWorkflow.PlanDeleteAsync` and `DeleteAsync`, and
  `RecycleBin.Move`, which `VntServices.MoveToRecycleBin` calls. Tests swap that out, so they never use the real
  Recycle Bin.
- **Checked in the app:** UI Automation in a temporary tool folder with three small projects, on the debug and the
  published app. One was deleted from Project settings; another was cancelled, then deleted, from its card's menu.
  Both folders went to the Recycle Bin, and the active project was cleared. The footer showed both versions beside
  the debug `vnt.exe`, and the published smoke test reported 0.0.1 and 0.6.2.
- **Tests:** `Vnt.Workflows.Tests` has 46: the CLI's version read from a file, and deleting a project (the folder
  recycled and the active project cleared, the patch uninstalled first, the user keeping it, a project holding its
  game refused, and an unknown name's fix). All 706 tests passed.
- **A cleaner folder:** the app's folder is now `bin\`, first `app\`, and holds 136 files (83 MB) instead of 306
  (86 MB).
  - **English only:** WinUI's own strings came in 87 language folders. `KeepOnlyEnglishWinUIStrings` in
    `Vnt.App.csproj` drops the `.mui` files the Windows App SDK's target adds, which `SatelliteResourceLanguages`
    doesn't reach. Only `en-us\` and WinUI's `Microsoft.UI.Xaml\Assets` are left.
  - **Nothing changes on screen:** WinUI follows the app's language, which is English, so the search box's menu read
    "Cut", "Copy" and "Paste" on this Japanese Windows before and after.
  - **The folder's name doesn't matter to vnt:** `ToolFolder` checks the folder above the app for `vnt.exe`.
  - **Checked:** the published app in a `vnt.exe` + `bin\` folder used `vnt.exe`'s folder, and its smoke test opened
    every page of the debug CLI's active project.
  - **Kept** (decided 2026-12-06): the 25 `.winmd` files (2.4 MB), `createdump.exe` and `RestartAgent.exe`, 27 files
    and 2.5 MB in all.
    - **The two exes aren't needed:** `createdump.exe` writes crash dumps only when `DOTNET_DbgEnableMiniDump` is set,
      and `RestartAgent.exe` serves `AppInstance.Restart()`, which the app never calls. Removing them saves too
      little to bother.
    - **The `.winmd` files probably aren't needed:** the app finds WinUI's classes through the 942 entries in its
      manifest. But Windows can still read them in rare cases, and Microsoft doesn't document removing them, so a
      crash in some rarely used path would cost more than 2.4 MB saves.
  - **Old build folders** keep the language folders until they're cleaned: an incremental build doesn't delete them.
  - **Shipping:** 9.5's release workflow puts the app in `bin\` of the zip.

## AI results (9.4)

Trial scripts were translated in the app with a local server and with Anthropic, cancelled midway and resumed.

- **Two new pages,** under Unpack in the pane:
  - **Game context** (`context search` and `fetch`): the context now, a VNDB search by title or ID with "Use this"
    on each result, and a question before VNDB's story and characters replace the project's (`--replace`).
    Nothing goes to VNDB until Search is clicked.
  - **Translate** (`translate`): the model, "Before you start" (model, key, game context, word wrap, and speaker
    names with a "Translate names" button), what to translate (everything left, speaker names only, chosen
    scripts from a searchable list, or at most a number of lines), the options (`--retranslate`,
    `--include-reviewed`, `--no-cache`, and `--model` for one run), and the actions: Translate, Estimate, Check,
    Show prompt, and one Batch button that follows the job (submit, check, collect results).
- **The run:** the lines, requests, cost so far, time left and the log, with "Translating… N%" in the title bar.
  - **It belongs to the session,** not the page, so it goes on when the page is left. Other changes wait for it.
  - **Cancel** drops the requests in flight and keeps the answered ones; Translate again carries on.
  - **Closing the window** during a run asks first, then cancels cleanly.
- **The model** is still chosen on Project settings (9.2). The overview's step leads to Game context once a model
  is chosen, and its translate step to the Translate page.
- **Provider errors:** a rejected key now offers "Add the API key", and an unknown or retired model "Choose the
  model", instead of "translate again". `ProviderException` has a `Fix` like `VntException`'s. The CLI prints the
  same sentences, with the fix after "Everything translated so far is saved."
- **Library additions:** `TranslateWorkflow.StartAsync`, `CountLinesAsync`, `CreateRunner`, `EstimateAsync` and
  `CheckAsync`, and `BatchWorkflow.Waiting`. `Vnt.Workflows.Tests` has 40 tests, one of them a run cancelled
  midway and resumed with the fake provider.
- **Checked in the app:** UI Automation in a copy of beyond-clouds in a temporary tool folder: scripts chosen,
  Translate, Cancel once the first answer was saved, then Translate again. Anthropic's model was chosen on Project
  settings in the same run.

  | Provider | Model | Lines | Cancelled after | Resumed | Took |
  |---|---|---|---|---|---|
  | Local (LM Studio) | qwen3.6-35b-a3b | 133 in 5 scripts | 7 lines | 126 of 126 | 4 min |
  | Anthropic | claude-haiku-5-5 | 220 in 3 scripts | 17 lines | 203 of 203, about $0.01 | 44 s |

  Game context: a search by title found the game, and a fetch by ID asked first; "Keep mine" left the files
  unchanged. The published app did the same run with Anthropic: 161 lines, cancelled after 21, 140 of 140 resumed.
- **Publishing bug found:** the published app's first HTTP request failed, because `System.Net.NetworkInformation`
  wasn't in `vnt-app.deps.json`. That list names the framework assemblies trimming keeps, and the SDK rewrites it
  only when packages or project files change, so it was still the list from before the app used HTTP.
  `Directory.Build.props` now deletes it before every publish of a trimmed program, `vnt.exe` included. A clean
  checkout, as in the release workflow, never had the problem.
- **Tests:** all 699 passed. After the provider-error change, the suites it touches pass again: the translation
  tests (70), the workflow tests (40) and the CLI's translation tests (50).
- **Not tried:** OpenAI (no key saved), and a real batch job, which takes up to a day. The batch workflow's
  submit, check and collect run in `Vnt.Workflows.Tests` with the fake provider.
- **The smoke test** visits both new pages.
- **WinUI lessons:**
  - **Function bindings:** `x:Bind` calls a page's static method as if it belonged to the instance, and fails to
    compile (CS0176). Put such helpers in `Ui`.
  - **Star columns on a page sized to its content** (`HorizontalAlignment="Left"`) take their content's widths, so
    two rows of cards don't line up. The Translate page fills its width, up to a maximum column width.

## Pipeline results (9.3)

Both test games go from a new project to an installed patch, with a translated line in it, in the app alone.

- **Four new pages,** under the overview in the pane:
  - **Check the game** (`inspect`): the engine, the findings, and the report's sections as rows.
  - **Unpack** (`unpack`): from the archives or from files another tool extracted (`--from-folder`), every file
    (`--all`), and a dialog before vnt works out encrypted archives' keys (`--decrypt`). Then the export.
  - **Review** (`validate` and `status`): the problems with an All / Errors / Warnings filter (shown only when
    there are problems) and an "Open file" button each, then the progress per script.
  - **Build and install:** "Build and install" runs import, check, build and install, each stage showing as it
    goes, and stops at the check when it finds errors. Then each step on its own, uninstall, and the test tools:
    the word-wrap calibration (the ruler patch, then the count typed in), the test patch from `test-run.json` with
    its script, and the patch that shows the scripts' names.
- **The overview's steps** all have a button now: check the game, unpack, export (it runs here), the model, open
  the translation folder, review, and build and install.
- **Fixes as buttons:** check the game, unpack (also from extracted files), export, and build and install.
- **Busy:** "Working…" shows in the title bar while a change runs.
- **Options for checks:** `--page` also takes `check-game`, `unpack`, `review` and `build`.
- **Result sentences:** `PipelineText` writes what the CLI prints after each command, without the command names.
- **Library addition:** `OverviewWorkflow.Patch`, the patch's name, the built file and what's installed, which the
  overview and the Build page share. `Vnt.Workflows.Tests` has 39 tests; all 698 tests pass.
- **Checked in the app:** a UI Automation run in a temporary tool folder, clicking through new project, Unpack,
  Export, then "Build and install", with one line translated in its file between the two. Then "Uninstall".

  | Game | Unpacked | Built and installed | After uninstall |
  |---|---|---|---|
  | beyond-clouds | 50,850 lines in 154 scripts | `patch2.xp3`: 1 script with 1 translated line | `patch2.xp3` removed |
  | bloody-rondo | 32,745 lines in 82 scripts | `BR_T.WAR`, the original kept as `BR_T.WAR.BAK` | `BR_T.WAR` the same file as before (SHA-256) |

  Each run took about 20 s, from new project to installed patch.
- **Not tried:** the patches in the games themselves, the calibration and test patch in a game, and the decryption
  dialog (neither test game is encrypted).
- **The smoke test** visits the four new pages too. On the published app: the overview in 1.2 s, the Review page
  in 0.5 s (status and validate side by side), the others in under 0.45 s.
- **WinUI lessons:**
  - **`RadioButtons`:** a changing `ItemsSource` resets `SelectedIndex`; static children keep it.
  - **`UniformGridLayout`:** cards of uneven text need `MinItemHeight`, or the longer descriptions are cut off.

## Shell results (9.2)

The app creates, opens and configures projects, and the CLI sees the same projects and settings.

- **The window:** Mica, light or dark as Windows is, and the Windows accent. A title bar with the back button, and
  a navigation pane: Projects, then the open project's Overview and Project settings under its name, and Settings
  at the bottom. It opens at 1200 × 800, centered, and goes down to 800 × 500.
- **Projects:** a card per project with its game, engine, folder and progress, a search box, and a dashed card
  for a new project. A game folder dropped anywhere on the window starts a new project for it (a dropped file, such
  as the game's exe, uses its folder).
- **New project:** the folder (browse, type or drop), checked as it's chosen: the engine and its archives, a game
  that already has a project, or the engine's warning. The name is filled in from the folder and cleaned as it's
  typed, as `vnt init` cleans it.
- **Overview:** the steps from checking the game to installing the patch, each done, next, waiting or a problem;
  the project's facts (game folder, word wrap, model and price, game context, created); the status per script, the
  first 8 and then "Show all". A progress bar shows while it's read: about 1.5 s for a 50,000-line game.
- **Project settings:** the game folder; word wrap (detect, turn off, width and smallest size); the AI model, from
  the provider's list or typed, with the local server's address and context size.
- **Settings:** the projects folder, the API keys (saved, from an environment variable, or none; save and
  remove), and about (version, documentation, license and notices).
- **Fixes as buttons:** an error with a fix the app can make shows a button that opens the page for it: the game
  folder, word wrap, the model, the API key, a new project, the projects.
- **The CLI's active project:** opening a project in the app makes it active: `vnt projects` then starred it.
  Starting the app on a project page (`--page overview`) shows the active project without changing it.
- **Never freezes:** reads run off the UI thread, and changes go through one gate, so a second change while one
  runs gets "Another change is still being made".
- **Library additions:** `OverviewWorkflow` (the steps and the progress), the archives and the warning in
  `InitWorkflow.PlanAsync`, `ContextWorkflow.LoadGameAsync`, and `ProjectNames.ReplaceInvalidChars`.
  `Vnt.Workflows.Tests` has 38 tests (7 for the overview).
- **Checked in the app:** a UI Automation run created a project in a temporary tool folder, made it active,
  detected word wrap, and saved a smallest size to `project.json`.
- **Not tried:** "Get the model list" against the real providers, which sends the saved key.
- **Options for checks:** `--page <projects|new-project|overview|project-settings|settings>`, `--project <name>`
  and `--game <folder>` start on a page, for screenshots and UI Automation.
- **The smoke test** visits every page and the active project's pages, without changing anything. On the published
  app: the first page in 2 s (the first start after publishing), the overview in 1.4 s, the others in under 0.25 s.
  A crash now leaves a report with the exception.
- **A trimming trap the analyzer misses:** an `ObservableCollection<object>` bound to an `ItemsRepeater` crashed
  the published app (a `NullReferenceException` in CsWinRT's `GetAbiToProjectionVftblPtr`), while the debug build
  and the untrimmed Release build ran. Binding a new list each time works.
- **WinUI lessons:**
  - **`SelectedItem`:** x:Bind can't bind it two-way to a typed property; the view-model's property is `object?`.
  - **Adaptive layouts:** visual states with an `AdaptiveTrigger` work only on the page's root element.
  - **The pane's Settings item:** exists only once the pane has loaded.
  - **Grid sizes:** a `ColumnDefinition` width can't come from an `x:Double` resource.

## Workflows results (9.1)

`src/Vnt.Workflows` does each command's work; `Vnt.Cli` and `Vnt.App` reference only it.

- **Folders:** `Projects/` (init, projects, use, settings), `Pipeline/` (inspect to uninstall), `Context/` (VNDB),
  `Translation/` (model, API keys, translate, batches), and `VntServices`, which holds what they depend on.
- **The CLI prints what it printed:** every CLI test passed unchanged. One sentence changed on purpose: a run that a
  provider stops now ends "Everything translated so far is saved. Run 'vnt translate' again to continue." (it was
  "saved; run").
- **Questions became results:**
  - **Unpack:** returns `NeedsKeys` for archives vnt can find the keys of; the caller asks, then calls again with
    `FindKeys`.
  - **Init:** plan, check the name, run. **Context:** fetch, then save with `replace`.
  - **Translate:** `PreflightAsync` reports a missing model or key and the advice (no context, names not
    translated, wrap not checked).
- **Progress records:** `UnpackProgress` (`FindingKeys`, `KeysFound`) and `TranslationProgress` (`RequestDone`,
  `ProviderBusy`), each with the CLI's line as `Message`.
  - **The CLI:** reports through `SynchronousProgress`, which takes one report at a time.
  - **Order:** the runner numbers finished requests under a lock. With requests running side by side, `[2/5]` could
    come before `[1/5]`, and two lines could be written at once.
- **Fixes:** `VntFix` is an action, the CLI's sentence, and a value (the provider, for a key). Errors that have one:
  - the game folder moved, no project or an unknown one
  - nothing unpacked, exported, imported or built yet
  - keys vnt can't find (extract with another tool)
  - no model, no API key, saved keys that can't be read
  - a run a provider stopped (translate again)
- **Still text:** `FixCoverageTests` counts the 10 errors left in 8 files: validate hints, `--scripts` that match
  nothing, an unknown VNDB ID, and damaged key files.
- **Provider errors:** a rejected key or a retired model is a `ProviderException`, which the run wraps with the
  "translate again" fix. Since 9.4 they carry their own fix: the key or the model.
- **Tests:** `Vnt.Workflows.Tests` has 31, on the fake engine and the fake provider: every step from init to
  uninstall, the fixes, the preflight, progress order and `ToolFolder`.

## Spike results (9.0)

`src/Vnt.App` is an empty WinUI 3 app whose window lists the projects, as `vnt projects` does.

- **Built with the `dotnet` CLI alone:** no Visual Studio and no Windows SDK installed. No warnings, with the
  `src/` rules: warnings as errors, nullable, the trim analyzer. The whole solution builds with the app in it.
- **One package:** `Microsoft.WindowsAppSDK.WinUI` 2.7.0, not the `Microsoft.WindowsAppSDK` package, which also
  brings the SDK's AI, ML, search and widget parts.
- **Two settings it can't do without:**
  - **`WindowsSdkPackageVersion` 10.0.19041.87:** the Windows API projection the .NET SDK picks by default
    (10.0.19041.57) fails trimming (IL2104 in `WinRT.Runtime` and `Microsoft.Windows.SDK.NET`).
  - **`EnableMsixTooling`:** without it, publishing leaves out `vnt-app.pri`, which holds the compiled pages, and the
    app crashes at start inside `Microsoft.UI.Xaml.dll` (0xC000027B). With it, the SDK's own target publishes the
    file; no custom target is needed.
- **A trimming trap the analyzer catches:** a collection expression passed as `IEnumerable<T>` (CsWinRT1032). Pass
  an array or a list.
- **The shipped layout:** `vnt.exe`, `app\`, `LICENSE` and `THIRD-PARTY-NOTICES.md`; 41.1 MB zipped, 95.5 MB
  unzipped.
  - **`app\`:** 289 files, 79.7 MB. Of those, 86 language folders hold WinUI's own translated strings (172 files,
    3.4 MB). Keeping only English is possible later, after checking what WinUI shows on a Japanese Windows without
    them.
  - **Shared projects:** a project created with the layout's `vnt.exe` showed up in the app, and both used the top
    folder's `vnt.settings.json`.
- **Start time:** the projects show about 0.6 s after starting (2 s the first time after publishing).
- **A clean PC:** in Windows Sandbox (Windows 11 26100 with no .NET, no Visual C++ runtime, no network and no GPU),
  the unzipped release ran `vnt --version`, and the app started and showed its empty project list in 0.6 s.
- **Its own copies:** the app loads WinUI and the Windows App Runtime from its folder, even on a PC with Windows App
  Runtime 2.7 installed, and needs no C++ runtime beyond Windows' own.
- **`--smoke-test <file>`:** the app writes what it found and how long it took, then closes. The release workflow
  (9.5) can use it to check that the app starts.
- **Windows Sandbox:** with its virtual GPU on, it lost the connection before logging in. With `<vGPU>Disable</vGPU>`
  in the `.wsb` file, it works.
- **Japanese Windows:** the sandbox shares this PC's Japanese settings, and its font draws `\` as `¥` in paths. That's
  normal on Japanese Windows.
- **VS Code:** `.vscode/launch.json` and `tasks.json` build the CLI and the app, then start the app under the debugger
  on the debug `vnt.exe`'s projects. Your VS Code already has the C# and C# Dev Kit extensions.

## Goal

A Windows app, built with WinUI 3, that does everything `vnt` does, for people who would rather not use a terminal.
It works on the same projects, settings and API keys as `vnt.exe`, so a user can switch between the two at any
step.

## Done when

- **Parity:** every command and option of `vnt` can be reached in the app (see
  [Every command and option](#every-command-and-option)).
- **No terminal, no text editor:** a game goes from "choose the game folder" to "patch installed" in the app alone,
  on a KiriKiri test game with cxdec and on a Shiina Rio test game. The first release (9.5) needs no terminal; the
  editors (9.6) take away the text editor.
- **Nothing to install:** unzipped from the release, the app runs on a PC with no .NET and no Windows App Runtime
  installed, such as a fresh Windows Sandbox.
- **The CLI is unchanged:** `vnt.exe`'s commands print exactly what they print today, and every existing test
  passes as is. Two things are added: the `vnt app` command, and double-clicking `vnt.exe` opens the app.

## How the app talks to vnt

**Decision: in process. The app references vnt's libraries and calls them. It never runs `vnt.exe`.**

|  | Running `vnt.exe` and reading its output | Calling the libraries |
|---|---|---|
| **Results** | Sentences written for people, such as "Found 50,373 lines in 108 scripts." The app would parse prose that changes whenever the wording improves. | Typed results that already exist: `UnpackResult`, `StatusResult` (a row per script), `ValidationResult` (an issue per line), `InspectionReport` (sections, rows, findings). |
| **Questions** | The CLI asks on the console: "Work out the keys now? [Y/n]", the numbered model list, the hidden API key. The app would answer through a pipe. | Questions become inputs the app collects first, in its own controls. |
| **Progress** | Lines of text. | A progress object: requests done of total, script, lines, cost so far. |
| **Cancel** | Ctrl+C can't be sent cleanly to a child process, and killing it skips the clean stop. | The `CancellationToken` every operation already takes. |
| **Errors** | Exit code 1 and one line of text. | `VntException`, with a fix the app can offer as a button. |
| **Shipping** | Two programs whose versions must match. | One build: the app can't drift from the libraries. |

- **Why it works:** the libraries already do the work, return structured results, and never touch the console.
- **What's in the way:** part of each command's logic lives in `Vnt.Cli/Commands`, mixed with printing and
  console questions:
  - **`init`:** detect the engine, ask for the name, create the project, detect word wrap.
  - **`unpack`:** check the archive keys, ask, work them out, unpack, then detect word wrap from what was read.
  - **`translate`:** choose a model if there's none, ask for the key, offer VNDB, build the prompt and the
    line-length check, then run, estimate, check or batch.
  - **`config`:** each setting's checks, and `SaveChoice`, which keeps the tuning when the model changes.
  - **`context`:** search, pick an entry, fetch, ask before replacing the context files.
- **So:** copying that into the app would make two versions that drift apart. Milestone 9.1 moves it into a new
  library that both front ends call.

### The shared layer: `Vnt.Workflows`

- **What moves in:** the orchestration listed above, `CommandServices.CreateDefault` (the engines and providers vnt
  ships with), and the checks on setting values.
- **What stays in `Vnt.Cli`:** parsing, help, console questions, and turning results into the text it prints today.
- **Questions become inputs or answers:** an operation that needs a decision returns it instead of asking.
  - **Unpack:** without consent to decrypt, it returns "encrypted; vnt can work out the keys". The CLI asks and
    calls again; the app shows a dialog.
  - **Translate:** a preflight reports what's missing or worth fixing first: no model, no key, no game context,
    speaker names not translated, word wrap not checked in the game. The CLI prints and asks as today; the app
    shows a checklist.
- **Progress:** `IProgress<T>` with records instead of `Action<string>`. The CLI prints each record as the same
  line as today.
- **Fixes next to errors:** messages in the libraries name CLI commands ("run 'vnt config game <path>'"), about a
  hundred places in some 30 files. They get a structured fix beside the message: the CLI prints it as today, and the
  app shows a button.
  - **First:** the ones users meet most: game folder moved, no project, run export first, encrypted archives, no
    model, no API key.
  - **The rest:** shown as text until converted. A test lists the remaining ones, so none is forgotten.

## Requirements

### Must

- **Parity** with every command and option.
- **The CLI's files:** `vnt.settings.json`, `project.json` and `%LOCALAPPDATA%\vnt\keys.json`, read and written the
  same way. Opening a project in the app makes it the CLI's active project too.
- **Never freezes:** long work runs off the UI thread, shows progress and can be cancelled.
- **One operation at a time** per project.
- **Fluent look:** Mica, light and dark following Windows, usable with the keyboard and Narrator.
- **Windows 10 1809 or later,** x64, like `vnt.exe`.
- **The `src/` build rules:** warnings are errors, nullable, the trim analyzer. Bindings are compiled (`x:Bind`)
  only, because reflection bindings break when trimmed.
- **Privacy as in the CLI:** before sending anything, it says what goes where: the script's text to the AI
  provider, only the title or ID to VNDB.
- **Nothing internal:** like vnt's messages, nothing the app shows points to `dev-docs/`.

### Should

- **The pipeline as steps:** a project page shows where each step stands, read from the project folder, and the
  next one to take.
- **Editors:** translation lines, `names.json`, `glossary.json`, `prompt.md`, the interface images and
  `test-run.json`, so nobody edits JSON by hand.
- **The command behind each action:** an action can show its `vnt` equivalent, for people who want to script it.

### Not in v1

- An MSIX package, the Store, automatic updates.
- Other operating systems.
- Running `vnt.exe` from the app.
- Languages other than English for the app's own text, as with the CLI.

## Layout

```
src/
  Vnt.Core, Vnt.KiriKiri,      unchanged, apart from fixes next to errors and progress records
  Vnt.ShiinaRio, Vnt.Translation
  Vnt.Workflows/               new, net10.0: the operations both front ends run
  Vnt.Cli/                     thinner: parse, call Vnt.Workflows, print
  Vnt.App/                     new: WinUI 3, net10.0-windows10.0.19041.0, unpackaged
    App.xaml, MainWindow.xaml  the shell: navigation, title bar, Mica
    Views/                     a page per area
    ViewModels/                each page's state and commands; they only call Vnt.Workflows
    Controls/, Assets/
tests/
  Vnt.Workflows.Tests/         new
```

- **The name `Vnt.App`:** it matches `Vnt.Cli` and says what it is. `Vnt.UI` reads like a library of controls.
- **No logic in view-models:** a test project can't easily load a WinUI app, so everything worth testing lives in
  `Vnt.Workflows`, which plain MSTest projects test.
- **Building the solution:** WinUI needs a platform, so the project defaults to x64 and `dotnet build` of the whole
  solution keeps working.
- **Inside the app:** a small observable base class and command class instead of an MVVM toolkit, and `ListView`
  or `ItemsView` with templates instead of a data grid library.

## What ships

One zip, as today, with the app added in a folder of its own:

```
vnt-<version>-win-x64.zip   unzipped into a folder of the user's choice, such as C:\Tools\vnt
  vnt.exe                   the CLI: one self-contained file, unchanged
  bin\                      the app: 138 files, 83 MB
    vnt-app.exe             the app
    vnt-app.pri             its compiled pages, styles and pictures
    Microsoft.UI.Xaml.dll   the Windows App SDK, carried along so nothing needs installing
    en-us\                  WinUI's own strings, in English only
    WindowsAppSDK-license.txt, WindowsAppSDK-NOTICE.txt   its license terms and notices
    …                       the rest of the Windows App SDK and the .NET runtime
  LICENSE
  THIRD-PARTY-NOTICES.md    GARbro's, .NET's, the Windows App SDK's and WebView2's notices
  vnt.settings.json         written on first use, by either program
  projects\                 shared by both
```

- **Why a folder of its own:** the getting-started guide puts the unzipped folder on `PATH`. The app's runtime is
  many files, mostly DLLs, and Windows also looks on `PATH` for DLLs, so they stay out of it. The top folder stays
  as tidy as today.
- **Shared projects:** the app treats the folder above it as vnt's tool folder when `vnt.exe` is there, so both
  read the same `vnt.settings.json`, `projects\` and templates. Without `vnt.exe` above it, it uses its own folder,
  as `vnt.exe` does.
- **Size:** the zip grows from about 9 MB to 43 MB, 97 MB unzipped (measured for 0.7.0; 41 MB and 95 MB in 9.0).
- **Removing it:** delete the folder, as today. Saved API keys stay in `%LOCALAPPDATA%\vnt`, as today.

### The executable's name: `vnt-app.exe`

- **Decided** (2026-12-05): `vnt-app.exe`. It sits with `vnt.exe` as its app, is easy to type, and has no space.
- **What people see:** the window title, the taskbar, Task Manager and the Start menu all show "VN Translator App",
  from the exe's description and the shortcut's name.
- **In the project:** the project stays `src/Vnt.App`; its `AssemblyName` is `vnt-app`, as `Vnt.Cli`'s is `vnt`.

### Starting the app

- **The first time:** open `bin\vnt-app.exe`. The release notes and the getting-started guide say so. *(In 0.7.0.)*
- **From a terminal:** `vnt app` opens the app on the active project. It's a small new command. *(In 0.7.0.)*
- **A Start menu entry** *(not in 0.7.0; the Desktop app guide says how to pin the app instead)*: on first start, the
  app offers to add "VN Translator App" to the Start menu, for this Windows user only and without admin rights.
  Settings can remove it again.
- **Double-clicking `vnt.exe`** *(not in 0.7.0)*: today that only flashes the help, which is gone before anyone can
  read it. Instead,
  `vnt.exe` started with no arguments outside a terminal opens the app and exits. Its console window still flashes
  briefly.
  - **In a terminal:** `vnt` with no arguments prints the help, as today.
  - **Without the app:** a copy of `vnt.exe` with no `bin\vnt-app.exe` beside it behaves as today.

## Screens

- **Projects (home):** a card per project with its engine, game folder and progress. "New project", or drop a game
  folder on the window.
- **New project:** pick the game folder. The engine is recognized at once, or the supported engines are listed. The
  name is filled in from the folder and cleaned as it's typed. The engine's warning about the folder shows here. A
  folder that already has a project offers to open it.
- **Project overview:** the steps (check the game, unpack, export, context and model, translate, review, build,
  install), each with its state and a main button. Below: the status table and buttons to open the project,
  translation and game folders.
- **Check the game:** `inspect`'s sections and findings.
- **Unpack:**
  - **Source:** the game's archives, or files extracted by another tool (folder picker).
  - **Every file:** a checkbox.
  - **Encrypted archives:** a dialog that says the keys can be worked out and that it takes a while.
  - **Then:** the counts and any warnings.
- **Game context:** a search box filled with the folder's name, the results (title, original title, year,
  developers), Fetch. Asks before replacing existing files. Shows the names it filled, and opens `story.md` and
  `characters.md`.
- **Translate:**
  - **Model:** a card with the chosen model and its price, and a button to change it.
  - **Scope:** everything, speaker names only, chosen scripts (a list with checkboxes and a search box), or at most
    a number of lines.
  - **Options:** redo earlier AI lines, also replace reviewed lines, don't reuse saved answers, another model of
    the same provider for this run.
  - **Actions:** Check, Estimate, Show prompt, Translate, and Batch, whose label follows the batch's state (submit,
    check, collect).
  - **While it runs:** a progress bar, the current script, lines done, cost so far, a log, and Cancel.
  - **After:** the summary, with refused and failed lines as links into the editor.
- **Review:** the status table, `validate`'s problems (filter by errors or warnings; a click opens the line), and
  the editors.
- **Build and install:**
  - **The steps:** Import, Build patch, Install, Uninstall, and whether the patch is installed now.
  - **One click:** "Build and install" runs import, validate, repack and install, and stops on validation errors.
  - **Test tools:**
    - **Word-wrap calibration as a wizard:** build and install the ruler patch, type the count of characters on its
      first row, and the app saves the width and builds the real patch again.
    - **Test patch:** with a script picker and a button to edit `test-run.json`.
    - **Flag scripts:** builds the real patch with each script's name on its first line.
- **Project settings:** the game folder; word wrap (detect again, off, width, smallest size); the model (provider,
  server address for local models, the provider's model list with context size and price, context size for local
  models).
- **Settings:** the projects folder; API keys per provider (none, saved, or from an environment variable), set in a
  password box or removed; about (version, licenses, a link to the docs).

## Every command and option

| Command | Options | In the app |
|---|---|---|
| `init <game_dir>` | `--name` | New project, its name box |
| `projects` | | Projects page |
| `use <name>` | | Opening a project |
| `open` | | Open project folder |
| `app` (new in 9.5) | `--project` | Starts the app itself |
| (all) | `--project` | Implied: the open project |
| `config game` | | Project settings: game folder |
| `config workspace` | | Settings: projects folder |
| `config wrap auto\|off` | | Project settings: word wrap |
| `config wrap-width` | | Project settings, and the calibration wizard |
| `config wrap-min-scale` | | Project settings: smallest size |
| `config model` | provider, model ID, local server and model | Project settings: model |
| `config api-key` | provider, `--remove` | Settings: API keys |
| `inspect` | | Check the game |
| `unpack` | `--from-folder`, `--all`, `--decrypt` | Unpack: source, checkbox, dialog |
| `export` | | Unpack's next step, and the overview's export step |
| `context search` / `fetch` | title, ID, `--replace` | Game context |
| `translate` | `--names`, `--scripts`, `--limit`, `--model` | Translate: scope and model for this run |
| `translate` | `--retranslate`, `--include-reviewed`, `--no-cache` | Translate: options |
| `translate` | `--show-prompt`, `--estimate`, `--check` | Translate: actions |
| `translate` | `--batch`, `--batch-status` | Translate: Batch |
| `import` | | Build and install: Import |
| `status` | | Overview and Review |
| `validate` | | Review: problems |
| `repack` | `--test`, `--wrap-test`, `--script`, `--flag-scripts` | Build and install: Build patch, and the test tools (calibration, test patch and its script, flagged patch) |
| `install` / `uninstall` | | Build and install |
| `help`, `--version` | | Tooltips, and About |

## Milestones

Sizes are relative: S, M, L. The first release with the app comes at 9.5, with every command in it. The editors,
9.6, were first planned after it, and were done before it (2026-12-06), so that release has them too.

| # | Milestone | Size | Done when |
|---|---|---|---|
| 9.0 | **Spike** *(done)*: an empty WinUI 3 project in the solution with the `src/` build rules, built with the `dotnet` CLI alone; publish it self-contained and trimmed into the [shipped layout](#what-ships); measure size and start time; a VS Code launch setting | S | A window lists the projects of the folder above it, and the zipped layout runs in a fresh Windows Sandbox |
| 9.1 | **`Vnt.Workflows`** *(done)*: move the orchestration out of `Vnt.Cli`; questions as inputs and preflights; progress records; fixes next to the most common errors | L | `Vnt.Cli.Tests` pass unchanged, and `Vnt.Workflows.Tests` cover what moved |
| 9.2 | **Shell, projects, settings** *(done)*: navigation, projects page, new project, project overview, project settings, app settings, API keys, about | M | A project can be created, opened and configured, and the CLI sees the same projects and settings |
| 9.3 | **Pipeline pages** *(done)*: check, unpack, export, import, status, validate, build (with the test tools and the calibration wizard), install, uninstall | M | Both test games go from unpack to an installed patch, translated lines included, in the app |
| 9.4 | **AI pages** *(done)*: model, game context, translate with every option, batch | M | A trial script is translated with each provider, cancelled midway and resumed |
| 9.5 | **Shipping and docs** *(done, as 0.7.0, without the Start menu offer and the double-click)*: the release workflow publishes the app into `bin\` of the same zip and checks that it starts; the Start menu offer; `vnt app`; double-clicking `vnt.exe` opens the app; `THIRD-PARTY-NOTICES.md`; a "Desktop app" guide in `docs/` and a page for `vnt app`; `CLAUDE.md` (layout, the amended rule, the app's paths) and `PLAN.md` | S | A tag builds one zip with both programs, and both see the same projects |
| 9.6 | **Editors** *(done, before 9.5)*: translation lines (filters by script, speaker, status and text; placeholders highlighted; problems shown inline), names, glossary, `prompt.md`, images, `test-run.json` | L | A game is reviewed in the app, and `import` accepts the edits as `reviewed` |

- **The long poles:** 9.1, because it changes code the CLI depends on, and 9.6, because the line editor must stay
  fast at 50,000 lines.

## Testing

- **`Vnt.Workflows.Tests`:** MSTest, with the existing fakes: `FakeEngine`, `FakeTranslationProvider`,
  `FakeHttpHandler` and `VndbFixtures`. The ones both test projects need move to `tests/Shared/`.
- **The CLI:** `Vnt.Cli.Tests` stays as it is and checks that nothing the CLI prints has changed.
- **Real games:** the pipeline tests can run through `Vnt.Workflows` too, with the game map as today.
- **The app:** a checklist per page, run on the two test games, ending with an uninstall so the game folders stay
  clean for the real-game tests. No automated UI tests in v1.
- **Clean PCs:** each release candidate is unzipped and started in Windows Sandbox, which has no .NET, no Windows
  App Runtime and no Visual C++ runtime.

## Development setup

**VS Code is enough** to build, run, debug, test and publish the app. Visual Studio is optional.

- **What's needed:** the .NET 10 SDK this repo already uses, and VS Code's C# extension. The WinUI build tools,
  the XAML compiler included, come as NuGet packages when the project restores. No Windows SDK to install. The
  9.0 spike confirmed this on this PC, which has neither Visual Studio nor a Windows SDK.
- **Building:** `dotnet build` and `dotnet publish`, like the rest of the repo. The GitHub release runner does the
  same.
- **Running and debugging:** the "vnt-app" launch setting (`.vscode/launch.json`) builds the CLI and the app, and
  starts the app under the debugger. It passes the debug CLI's folder (`artifacts/bin/Vnt.Cli/debug`) with
  `--tool-dir`, so the app and the debug `vnt.exe` share their projects in manual runs.
- **What only Visual Studio has:**
  - **XAML IntelliSense:** in VS Code, mistakes in XAML show up when building, not while typing.
  - **XAML Hot Reload:** in VS Code, a layout change means building and starting the app again.
  - **Live Visual Tree:** inspecting the running app's controls and their properties.
  - **Designer:** none for WinUI 3, in either editor.
- **What that means:** laying out pages is slower: edit, build, look. That's acceptable for an app built from
  standard controls and the theme's styles, with few custom layouts.
- **If layout work gets painful:** Visual Studio Community, free, can be installed beside VS Code with the WinUI
  workload, for Hot Reload and the Live Visual Tree. Nothing in the repo depends on it.

## Risks

1. **Trimming WinUI with warnings as errors.** Settled in 9.0: it works with a newer Windows API projection. Each new
   page can still bring a trimming warning, such as CsWinRT1032; compiled bindings avoid the usual cause.
2. **What a clean PC lacks.** Settled in 9.0: the app needs nothing Windows doesn't have. Starting the zip in Windows
   Sandbox checks it again for each release.
3. **Changing the CLI's code in 9.1.** The CLI tests check every printed line, so a change in behavior fails them.
4. **The CLI and the app on one project at the same time,** or translation files edited in another editor. The app
   watches the project folder and reloads. A lock file for running operations, honored by both, can come later.
5. **Large games.** 50,000 lines need a virtualized list and loading per script.
6. **Work that blocks inside async methods** (key search, archive reading, compression). The app runs every
   operation on a background thread.
7. **Where settings are found.** `Workspace` reads `vnt.settings.json` next to the running exe. The app lives in
   `bin\`, so it uses the folder above it when `vnt.exe` is there (`ToolFolder`, checked in 9.0, now in
   `Vnt.Workflows` with tests).
8. **No Visual Studio.** UI work is slower without Hot Reload (see [Development setup](#development-setup)).

## Decisions

- **The standard-library rule** (2026-12-05): WinUI 3 comes only as NuGet packages, and they are allowed in
  `Vnt.App`. Since 9.0 it uses `Microsoft.WindowsAppSDK.WinUI`, which brings the rest it needs.
  - **The rule in `CLAUDE.md` becomes:** "`vnt.exe` and the libraries use only the .NET standard library. `Vnt.App`
    may also use the Windows App SDK, and nothing else."
  - **Credit:** the Windows App SDK's license goes in `THIRD-PARTY-NOTICES.md`.
- **Many files** (2026-12-05): the app may ship as a folder of files rather than one exe. It goes in a folder of its
  own beside `vnt.exe`, in the same zip (see [What ships](#what-ships)).
  - **Named `bin\`** (2026-12-06), first `app\`, with WinUI's strings in English only (see
    [Enhancements after 9.4](#enhancements-after-94)). A small launcher beside `vnt.exe`, or an installer, may
    come later.
  - **Named `app\` again** (2026-12-12, from 0.8.0), so the folder says what it holds. `vnt.exe` stays one file
    beside it; sharing one folder of DLLs between the two was turned down (see the 0.8.0 entry in
    [PLAN.md](PLAN.md)).
- **Self-contained** (2026-12-05): the app carries the .NET runtime and the Windows App SDK, so users install
  nothing, as with `vnt.exe`. The download is larger than relying on the Windows App Runtime, which users would
  have had to install once.
- **The exe's name** (2026-12-05): `vnt-app.exe`, shown as "VN Translator App" (see
  [The executable's name](#the-executables-name-vnt-appexe)).
- **Double-clicking `vnt.exe`** (2026-12-05): it opens the app; in a terminal, `vnt` still prints the help (see
  [Starting the app](#starting-the-app)).
  - **Deferred** (2026-12-06): not in 0.7.0, nor the Start menu offer. `vnt app` is the only new way to start the
    app; pinning `bin\vnt-app.exe` covers the Start menu.
- **Editors after the first release** (2026-12-05): the first release with the app has every command (9.0 to 9.5),
  and the editors come next, in 9.6.
  - **Changed** (2026-12-06): 9.6 came first, so the first release has the editors too.
- **The line editor** (2026-12-06): a list with the selected line edited below it, rather than a grid edited in
  place. Ctrl+Enter approves the line and moves to the next.
- **Saving the editors** (2026-12-06): with a Save button (and Ctrl+S), rather than saving each change at once.
  - **Leaving or closing** with changes asks first.
  - **While a translation or another change runs,** Save waits; lines are saved into their files line by line, so
    an AI run's lines stay.
  - **Interface images** are the exception: Replace and Restore write the copy at once, since a picture has no
    halfway state to keep.
- **Two versions** (2026-12-06): the app has its own version, from 0.0.1, in `Vnt.App.csproj`. `vnt.exe` and the
  libraries keep theirs in `Directory.Build.props`, and release tags follow `vnt.exe`'s.
  - **Changed to one version** (2026-12-06): both ship in one zip, so the app takes `Directory.Build.props`'s, and
    both are 0.7.0. Settings says when the two differ.
- **The first release with the app** (2026-12-06): 0.7.0, tagged on `main` after merging `desktop-app`.
- **Deleting a project** (2026-12-06): in the app only, for now. Its patch is uninstalled first and its folder goes
  to the Recycle Bin; the game folder is never otherwise touched.

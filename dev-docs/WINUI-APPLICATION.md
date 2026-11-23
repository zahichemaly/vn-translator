# WinUI application implementation

## Status

Steps 1–4 have source implementation. JAK approved step 5 on 2026-11-24 and explicitly authorized continuing
beyond the Microsoft UI-testing skill's two-cycle retry limit. Local build, publication, automated tests,
UI automation, and a real-game sample have run. This is a development build, not a verified public release.

## Structure

- `Vnt.Application` is a .NET 10 WinUI 3 / CommunityToolkit.Mvvm desktop application named `vnt-app.exe`.
- `Vnt.Workflows` holds shared project initialization, translation preparation, context retrieval and typed desktop operations.
- `Vnt.Cli` remains the independent `vnt.exe`; shared operations use the same backend and disk formats.
- Microsoft skills are vendored in `.claude/skills`; provenance and license are recorded there.
- The official MVVM template was used to scaffold the app. The approved portable deployment overrides its MSIX default.
- NuGet versions are pinned. The Microsoft WinUI analyzer is private development tooling. The desktop app is JIT and untrimmed;
  the standalone CLI remains self-contained, trimmed and single-file.

## UI and behavior

Navigation: Overview, Translate, Editor, Context & glossary, Build & install, Settings, Help.
The title bar and controls are native WinUI. Lists are virtualized; the editor detail pane moves below its lists at narrower widths.
Theme preference is stored separately from CLI settings, in `%LOCALAPPDATA%/vnt/desktop-theme.txt`.

| Existing CLI behavior | Desktop surface |
|---|---|
| init, projects, use, open | Overview and persistent project selector / Open folder |
| config game, workspace | Overview relocation / Settings workspace |
| inspect, unpack --from-folder --all, export | Overview preparation |
| config model, api-key | Settings provider, model list/manual ID, URL and protected key input |
| context search/fetch --replace | Context & glossary |
| translate --names --scripts --limit --model | Translate controls |
| --retranslate --include-reviewed --no-cache | Translate advanced controls |
| --show-prompt --estimate --check | Preview prompt / Estimate / Check connection |
| --batch --batch-status | Submit/collect / Check batch status |
| status | Header totals and editor script/status lists |
| import, validate, repack | Build & install; validation issues navigate to editor lines |
| repack --wrap-test --script | Calibration controls |
| config wrap, wrap-width, wrap-min-scale | Build & install wrap settings |
| install, uninstall | Explicit confirmed actions, preserving backend backups |

Advanced translation settings remain editable as the existing `translation` JSON object. Provider, model and local URL
fields override those three JSON properties. API keys never belong in that object. Prices/capabilities and provider-specific
options remain available. Model discovery failures leave manual IDs available.

The editor writes translation JSON without changing source, IDs, context, provenance or removed entries. Human changes are
reviewed; an empty translation is untranslated. Saves are atomic and fingerprint-checked. Conflict handling saves separate
copies or reloads, never silently replaces external edits. Save line affects only that line; Save changes includes other open edits.
Invalid drafts may be saved; existing importer/validator rules govern import and building.

Each mutating CLI command and desktop operation holds an exclusive project file handle. The operating system releases it
on process exit; leftover lock files are harmless. Settings and key writes have separate short locks. These locks require
the updated CLI; an older CLI or external editor does not participate, so the editor also checks file fingerprints.
Translation cancellation waits for dispatched work to settle before releasing its project lease.

## Deployment

Initial target: Windows 10 build 19041+ / Windows 11, x64. Ship the full self-contained unpackaged directory.
`vnt-app.exe` and `vnt.exe` must be beside each other to share portable settings. Existing fallback settings/workspace rules
still apply when the executable directory is not writable. No automatic project migration.

After testing approval, `scripts/Publish-Desktop.ps1 -TestingApproved` publishes both applications into
`artifacts/desktop/win-x64`. The CLI is published separately before copying its single executable into the bundle.
Do not add both apps' dependency files into the same directory by publishing both directly there.

Open CLI starts visible PowerShell in the executable directory. No user-controlled strings are evaluated as shell code.
If WinUI startup fails after application initialization begins, a native error identifies the independent CLI fallback.
Failures before the application entry point cannot be intercepted; `vnt.exe` remains available directly.

## Step 5 verification checklist

1. Build the solution and fix compiler/XAML/source-generator errors. Run the WinUI analyzer and official code review.
2. Run existing suites and `DesktopWorkflowTests` (conflict handling, metadata, review semantics, workspace race,
   project locking, and editor-to-CLI parity). Add focused regressions for any failures uncovered.
3. Verify cancellation with in-flight fake requests, retry/resume, failed/refused rows, provider budgets, and pending batches.
4. Launch only in a scratch workspace. Exercise every command/control, settings persistence, unsaved prompts, external edits,
   names/glossary and VNDB using fakes where possible. Paid calls are not part of default verification.
5. Use `scripts/Test-DesktopUI.ps1 -AppPid <pid> -Target local -AppScope local -TestingApproved` for a first local navigation exercise, then complete the
   official UI-testing skill's assertions and keyboard/DPI/theme/high-contrast/screen-reader scenarios. The script alone
   does not establish acceptance. Choose Sandbox when available; do not enable Windows features without approval.
6. Publish the bundle and verify on a supported clean Windows installation with no .NET development tooling.
7. Confirm the standalone CLI publication and supported real-game fixtures. Do not install a patch into a real game
   without explicitly including that game in the approved test scope.

WinApp CLI 0.8.0 was installed per-user. The repository redirects intermediates to `artifacts/obj`; for API discovery,
the restored app's `project.assets.json` was mirrored into ignored `src/Vnt.Application/obj` and the API index refreshed.
Repeat that metadata copy after restore changes when using WinApp CLI discovery; it is not an alternative build output.

## Recorded local results (2026-11-24)

- Debug build succeeded with zero warnings/errors, including the Microsoft WinUI analyzer. Final Release publication
  produced `artifacts/desktop/win-x64/vnt-app.exe` and the separate standalone `vnt.exe`.
- Complete automated suite: **350 total, 326 passed, 24 skipped, zero failures**. The skips require older game1/2/3
  fixtures. Game4 was enabled with `VNT_TEST_GAME4` against the unpatched game. Logs: `artifacts/step5-tests-final.log`.
- Fixed three CLI regressions caught by tests: VNDB JSON escaping/formatting, initialization message order, and the
  usage exit code for an unknown config setting.
- Fixed XAML build errors and analyzer findings, duplicate icon resources, missing PRI publication, and Window.Title
  localization during initialization. The title is assigned after initialization through the resource loader.
- Fixed false unsaved-change prompts caused by WinUI's multiline newline normalization, overlapping content dialogs,
  stale save counters, and loss of unsaved model/settings drafts. Empty result/status panels now collapse.
- All seven desktop pages passed explicit readiness assertions on the published app. Screenshots and structured results:
  `artifacts/ui/navigation-results.json`. Test target was local Windows at 125% DPI; Sandbox was unavailable and not enabled.
- Loaded the opening scenario, saved an English edit, verified reviewed status on disk, and checked an external-file
  conflict. Reload preserved the external file. Backend tests also cover conflict copies and metadata preservation.
- The desktop Build patch action imported/validated/repacked the sample. The adjacent published CLI reads the same
  active project and reports 14 translated lines, one reviewed and 13 machine.
- Settings draft navigation prompted and Discard restored the original form. No API key or model service was configured.
- Light/system-dark and the stacked narrow editor were visually checked. Initial window dimensions are clamped to
  the current display work area, and native caption buttons follow the content theme. `artifacts/ui/final-editor.png`
  is an actual runtime capture, not the original concept mockup.
- Open CLI launched a separate PowerShell terminal with the fixed welcome command; the test terminal was closed.
- Final review also guarded saves before extraction, cleared editor state for an empty workspace, and reset script
  selection after build/import/conflict refresh so the same scenario can be reopened.
- A separate empty scratch workspace was selected through the UI, a fresh game project was created, and Save changes
  succeeded before extraction. The original sample workspace was restored afterward. Additional functional results
  are recorded in `artifacts/ui/workflow-results.json`.
- [Game4 report](TEST-GAME4.md): 14 assistant-authored dialogue lines plus one speaker name, displayed in the original
  game, then uninstalled. Original archive/executable/library hashes were unchanged. A pre-existing exit/save error
  was reproduced without the patch.

Confidence limits: no supported clean-machine/Windows 10 verification, no real provider requests or remote batches,
no performance benchmark, and no complete Narrator/high-contrast/multi-monitor DPI acceptance. Existing fake-provider
tests cover provider behavior, but do not substitute for those integrations. Runtime captures supersede the earlier
generated concept image as evidence of the implemented UI.

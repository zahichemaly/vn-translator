# Fourth test game

Tested on 2026-11-24 using `games/vn-game4`, in the ignored scratch workspace
`artifacts/step5-game4/projects/Step5-Game4`. No local model or cloud API was used.

## Findings

- Title: Tsukikage no Simulacre: Kaihou no Hane; original executable `tuki2.exe`, KiriKiri Z.
- Five root XP3 archives. All 83 sampled checksums passed; external extraction was unnecessary.
- 87 PSB v3 `.scn` scenarios: 13,780 dialogue units and 26 choices, independently surveyed with
  the bring-up skill's PSB reader. Six-value and nine-value text layouts both occur, including ruby
  and separate speech/search strings.
- Three readable KAG scripts add 137 units: `dummy_replay.ks` (6), `brows_conf.ks` (7),
  `brows_help.ks` (124). Total: **13,943 units across 90 scripts**.
- Automatic wrap detection: SourceHanSansJP-Bold, 26 px, 700 px width, four lines, minimum scale 80%.
- Patch name: `patch.xp3`; compiled scenarios are stored at the patch root for engine lookup.
- Existing `tuki2_EN.exe`, `tukiPatch.dll`, and `temp/patch.xp3` were not used or modified.

## Translation and game verification

The assistant authored the opening 14 dialogue translations in `scn/00_01.txt.scn`, plus
the speaker mapping 誠一 → Seiichi. They were initially marked `machine`, rather than claiming
human review. The desktop save test later revised the first line and marked that line `reviewed`.
The remaining text was not translated.

Import and validation succeeded. Repacking included 85 changed scenarios because the single speaker
mapping applies beyond the opening script; only 14 dialogue lines were translated. The published CLI
installed the patch and the original executable displayed English narration, wrapped text, and the
Seiichi speaker label. Evidence is in ignored `artifacts/step5-game4/`:

- `opening-ready.png`: first translated line.
- `forest-line.png`: English text wrapping across two lines.
- `speaker-line.png`: translated speaker and dialogue.

The game reported `Cannot convert the variable type ((void) to Object)` during exit, with `save.ks`
identified in the patched run. Launching and closing the **unpatched** game reproduced the variable-type
error. This is a pre-existing game/environment limitation; saving is not certified by this test.

`vnt uninstall` removed the test patch. SHA-256 comparisons confirmed all 11 original root archives,
executables, and libraries were unchanged. The game may update its own savedata during normal execution;
no existing saves were deleted or restored by the test.

## Repeatable regression

Set `VNT_TEST_GAME4` to an **unpatched** copy of this game and run the CLI test project.
`FourthGame_OpeningLine_RoundTripsWithoutChangingOtherScenarioData` builds into a temporary workspace,
reads the generated XP3 entry, checks the translated opening line, and structurally compares the complete
PSB tree after restoring that one text field. It does not install anything into the game.

One intermediate full-suite run used the still-installed test patch and failed because patch-root paths
replace the original archive paths. After uninstalling, the complete suite passed. Keep this fixture clean.

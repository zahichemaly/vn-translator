# VN Translator — Project Plan

A command-line tool (`vnt.exe`) for translating Japanese visual novels into English.
The first supported engine is **KiriKiri** (KiriKiri 2 and KiriKiri Z). The code is structured so
other engines can be added later without changing the core.

## Status

- **Phase 0 (scaffolding): done** (2026-11-22). A single self-contained `vnt.exe` runs on a PC without
  .NET installed.
- **Phase 1 (core): done** (2026-11-22, version 0.2.0).
  - Working commands: `init`, `projects`, `use`, `open`, `config`, `unpack`, `export`, `import`, `repack`,
    `install` and `uninstall`.
  - The whole pipeline runs end to end on a test-only fake engine.
  - The KiriKiri engine can already detect a game, list its archives in load order and choose the patch name
    (`patch2.xp3` for the test game). It can't read XP3 archives or scripts yet, so `unpack` on a KiriKiri
    game explains that.
  - Still not implemented: `inspect`, `translate`, `status`, `validate`.
- **Phase 2 (XP3 and checking the game): done** (2026-11-22, version 0.3.0).
  - The test game loads a `patch2.xp3` built by our writer without `version.dll`.
  - Files at the root of `data.xp3` can't be replaced by a patch; `unpack` and `inspect` account for this.
  - Our own XP3 reader handles both header versions, compressed indexes, split files and checksums.
  - The XP3 writer uses Xp3Pack's layout.
  - The descrambler and encoding detection handle Shift-JIS, UTF-8, UTF-16 and scrambled modes 0–2.
  - `vnt inspect` reports the game's archives, encryption signs, script formats and how it loads patches.
  - Patched files go into the patch by file name only, because KiriKiri reads patch archives flat.
  - `vnt unpack` on the test game now reads its archives. It finds no text yet because the `.scn` and `.ks`
    formats come in phases 5 and 3.
  - Findings are recorded in [beyond-clouds.md](games/beyond-clouds.md).
- **Phase 5 (`.scn` scenarios): done** (2026-11-22, version 0.4.0).
  - Our own PSB reader and writer round-trip all 111 of the test game's `.scn` files.
  - `vnt unpack` finds 50,373 lines (50,286 dialogue lines and 87 choices) in 108 scenarios.
  - Four translated opening lines showed up in English in the running game. They went through the normal
    `unpack → export → import → repack → install` pipeline, and `vnt uninstall` removed them again.
  - This also completes phase 4's goal: the first real-game run, without `version.dll`.
- **Phase 6 (polish): done** (2026-11-23, version 0.5.0).
  - **Speaker names** (`names.json`, applied through `display_name`) and **`glossary.json`**.
  - **`vnt validate`**, **`vnt status`**, and `import` refusing lines whose placeholders don't match.
  - **Word wrap**, with settings detected from the game and calibrated in it: the test game draws messages
    with the pre-rendered font `font8_24.tft`, and its window fits 612 px. Wrapped English lines showed up
    in the game exactly as vnt laid them out.
- **Second test game: checked** (2026-11-23). Another KiriKiri game, with encrypted archives; findings in
  [nikuniku.md](games/nikuniku.md).
  - **Encryption:** per-game XOR (cxdec style) in the `.tpm` plugin. `inspect` reports it, and the files
    come from another tool through `unpack --from-folder`. The archive index stays readable, so extracted
    files can be checked against it.
  - **Results:** 17,394 lines and 23 choices are found and round-trip. A translated line ends up in the
    patch, wrapped and in the file's own form.
  - **Fixes it needed** (the first game is unchanged):
    - `*.txt.scn` scenario names
    - `\n` escapes as line breaks
    - negative `%p` codes
    - the speech and search copies of each line
    - never wrapping inside a placeholder
    - one file per name in `--from-folder`
    - wrap detection from extracted files, with the font registered for the message face
  - **Our unencrypted patch crashes it** ("invalid psb file"): the game decrypts every archive, ours
    included.
  - **The way around it:** the decryption depends only on each file's hash and position, so one extracted
    original gives the exact key stream for its hash, and our files can be encrypted with it.
  - **Confirmed in the game:** the game accepts a patch encrypted this way, without `version.dll`.
    `unpack --from-folder` now learns the key and `repack` encrypts the patch with it.
  - **Word wrap:**
    - **Calibrated:** the window shows 48 ruler digits per row and 3 rows. 700 px stays: the sample wrapped
      there showed correctly.
    - **What the calibration showed:** the game doesn't start a new page when a message runs past 3 rows; it
      draws over the buttons.
    - **The fix:** `repack` now draws such lines smaller with the game's size code (`minScale`, 80% for this
      game). Confirmed in the game: a line drawn at 90% fit in the window's 3 rows.
- **Phase 3 (`.ks` scripts): story text done** (2026-11-23), found through a third test game whose story is in
  `.ks` scripts ([meiki.md](games/meiki.md)). Before, `vnt unpack` found nothing in it, without saying why.
  - **Reading and writing `.ks`:** messages, speakers, inline tags and ruby, written back by position. All 135 of
    the game's scripts round-trip unchanged.
  - **Size:** 24,538 lines in 97 scripts.
  - **Also fixed:**
    - `unpack` now warns when it finds no text
    - a stray quote in a tag no longer hides the tag's end
    - the wrap test picks the first story script (`--script` chooses one)
    - `unpack`'s folder swap can no longer lose the old folder
  - **Confirmed in the game:** it reads `.ks` scripts from our patch, written as UTF-16.
  - **Calibrated:** 55 ruler digits per row confirm the 1,151 px text area, measured with Meiryo; the window
    holds 3 rows, and a 4th overlaps the save/load bar.
  - **Shrinking in `.ks`:** lines over 3 rows are drawn smaller with `[font size=N]` … `[font size=default]`.
    Confirmed in the game: a line drawn at 90% fit in 3 rows.
  - **Still open:** UI text in `.tjs` files.
- **Phase 7 (AI translation): milestones 7.1–7.5 done** (2026-11-23), planned in
  [PHASE-7-AI-TRANSLATION.md](PHASE-7-AI-TRANSLATION.md).
  - **Built:**
    - `vnt config model` and `vnt config api-key` (keys DPAPI-encrypted in `%LOCALAPPDATA%\vnt`)
    - the golden prompt (`prompt.md`), checks, retries, refusal splitting, the cache, resuming and `maxCost`
    - `vnt translate` with `--names`, `--scripts`, `--limit` and `--show-prompt`
  - **Also built:** VNDB context (`vnt context`), the Anthropic and OpenAI-compatible providers (OpenAI, LM Studio
    and other local servers), `--estimate`, `--check` and `--batch`.
  - **Tested** offline against the APIs' documented answers; not yet run against the live services.
  - **Next:** a live `--check` with each provider, then the real-game trial (7.6): the first scenario translated
    and read in the game.
- **Phase 8 (Shiina Rio engine): done** (2026-11-26), planned in [PHASE-8-SHIINA-RIO.md](PHASE-8-SHIINA-RIO.md), from
  probes of a fifth test game ([bloody-rondo.md](games/bloody-rondo.md)).
  - **Archives:** WARC. Every index reads with the engine's built-in key; entry contents need per-game keys,
    which vnt finds in the game's executable (8.6). GARbro through `--from-folder` is the fallback.
  - **Part 1, the story:** Shift-JIS `.TXT` scripts, 32,709 messages in 88 files.
  - **Part 2, the choices:** strings in the compiled `SRC_MAIN.SCN`.
  - **The patch:** a rebuilt copy of the script archive with the translated scripts stored unencrypted, which
    `install` moves into the game folder after renaming the original to `BR_T.WAR.BAK`.
  - **Checks in the game (8.0, 2026-11-24):**
    - **The patch works:** a rebuilt `BR_T.WAR` with an unencrypted script loads, raw or zlib.
    - **Layout:** rows of 48 columns broken with `_r`, at most 3 rows per message.
    - **Limits:** speaker names up to 18 bytes, what the name plate shows (round 7, 2026-11-26); no
      `{ } $ | _ \ * + @ ~` in translations.
    - **Where the game looks:** it reads the install named in the registry, not its own folder.
  - **8.1, reading (done 2026-11-24):** the new `Vnt.ShiinaRio` project. `vnt init` recognizes the game, and
    `vnt inspect` reads all ten WARC indexes and reports the scripts, the encrypted files and the folder the
    registry names.
  - **8.2, scripts (done 2026-11-24):** the `.TXT` format. `vnt unpack --from-folder` checks the extracted
    scripts against the archive index and finds 32,709 messages in 80 scripts, with 145 speaker names; every
    script round-trips byte for byte.
  - **8.3, patches (done 2026-11-24):**
    - **`repack`** builds `BR_T.WAR` from the original with the translated scripts swapped in, stored
      unencrypted.
    - **`install`** renames the original to `BR_T.WAR.BAK` (keeping one already there), moves the patch in, and
      refuses a folder the game doesn't read.
    - **`uninstall`** puts the original back.
  - **8.4, in the game (done 2026-11-24): part 1 is complete.** A patch built and installed by `vnt.exe` showed 24
    translated opening lines and 3 speaker names in the game, wrapped between words. A long line came as two
    messages.
    - **Word wrap:** 48 columns and 3 rows for Shiina Rio.
    - **Long lines:** split into more messages, with the speaker repeated.
    - **`validate`:** checks speaker names.
    - **Docs:** the user docs cover the engine.
  - **8.6, native decryption (done 2026-11-24, ahead of 8.5 by choice):**
    - **The keys:** taken from `BR.EXE` on disk. Its loader's XOR is undone by a majority vote over `.data`;
      the image, the region PNG and the helper numbers follow the key string there, and test decryptions pick
      their exact bounds.
    - **`unpack`** reads all 88 scripts without GARbro, identical to its copies; `inspect` says where the keys
      were found.
    - **A second game (v2.50, [libra.md](games/libra.md)):** unpacks and patches end to end, checked in the
      game.
      - **Its keys:** from its exe.
      - **Its 2.50 steps and decode table:** from a list of known games built into vnt, imported from GARbro's
        database (`THIRD-PARTY-NOTICES.md`).
      - **Its patch:** replaces two archives, the first that does; vnt builds one patch per archive.
      - **Its layout:** 52 columns × 4 rows.
  - **8.5, the choices (done 2026-11-26):** the 32 options of `SRC_MAIN.SCN` are `choice` lines. A translated
    menu is appended to the script and its one reference repointed, so no address in the bytecode moves. A patch
    built by vnt showed them in the game, and the game carried on after the choice. The sixth game's 2.50 menus
    are read too.
  - **The last in-game checks (round 7, 2026-11-26):** a message starting with spaces and `;` is skipped,
    `【名前】,1` hides the name plate, a split line keeps it, and the plate shows at most 18 bytes (the name limit
    was 31).
  - **Left for later:** the rest of the 2.49+ variants and older WARC versions (PHASE-8-SHIINA-RIO.md, "Later").
- **UI text and images (Shiina Rio): built** (2026-11-27), as for KiriKiri.
  - **Text:** the `.SCN` format also finds the interface text: the window's menu bar (`AC 08`), message boxes for
    players (`80 07`), text added to menu items (`D1 02`, `D3 02`) and the `《選択肢》` label of the text history.
    Strings are inline among absolute addresses, so a translation replaces the Japanese in place, at most as many
    bytes, padded with spaces; `validate` and `translate` check each line's room (`IScriptFormat.CheckTranslation`
    with the line). Error messages only developers see are left out.
  - **Pictures:** the core takes an engine's own image formats (`IEngine.ImageContainers`): `unpack` offers each
    picture inside as a PNG (originals in `store/originals`), import and status compare pixels, and `repack`
    writes the edited ones back into a copy of the file. vnt has its own PNG writer and reader (`Vnt.Core/Images`).
  - **Shiina Rio's `.S25`:** read and written with our own code. Edited frames are appended and their slots
    repointed. Incremental frames (2.50) are undone once per reference to a row, so frames sharing rows with a
    replaced one are rewritten as they looked ([libra.md](games/libra.md), "Interface pictures").
  - **Which pictures:** the data archive's `.S25` files and any the system scripts load, such as a patch's
    `TITLE2.S25`; not thumbnails, glyphs or fills.
  - **Test games:** 4, 2 and 11 interface lines, and 2,705, 1,496 and 1,180 pictures, in BLOODY RONDO, Libra and
    NUKITASHI; independent probes (`scn_ui_survey.py`, `s25_survey.py`) give the same.
  - **Confirmed in the game** (2026-11-27): edited title buttons showed in BLOODY RONDO and Libra, where unedited
    incremental frames that vnt rewrote looked as before. NUKITASHI's folder needs admin rights to install into.
  - **Not checked in the game:** translated interface text (the choice label, NUKITASHI's menu bar).
- **Speaker names in lookup tables (Shiina Rio): built** (2026-11-27).
  - **The tables:** with `$FACE_AUTO,1`, NUKITASHI shows a speaker's face by itself on lines no `$FACE` gave one,
    found by name in `FAUTOTBL.BIN`. BLOODY RONDO lists the speakers of each standing picture in `WINTBL.BIN`. Libra
    has neither. A translated name the table doesn't have loses those faces ([nukitashi.md](games/nukitashi.md),
    "Faces looked up by speaker name").
  - **In vnt:** a script format can be a name table (`IScriptFormat.IsNameTable`). `unpack` extracts it, `repack`
    writes the translated names into it and puts it into the archive it came from, and `validate` reports a name
    the table has no room for (`CheckNames`). A table laid out otherwise is reported by `unpack` and left alone.
  - **Confirmed in the game** (2026-11-27, nukitashi.md, "In-game tests"): the Japanese game shows Junnosuke's face
    at a line with no `$FACE`. A patch with his translated name in the scripts but not in the table doesn't, and
    vnt's patch, with the name in the table too, does. Faces that `$FACE` sets don't use the table.
  - **Not checked in the game:** what `WINTBL.BIN` changes in BLOODY RONDO.
- **UI text and images (KiriKiri): built** (2026-11-24), planned in [UI-TEXT-AND-IMAGES.md](UI-TEXT-AND-IMAGES.md).
  This finishes phase 3's remaining UI text.
  - **Text:** the new `.tjs` format finds the strings players see (menu items, captions, tooltips, message boxes)
    as `system` lines with a `note`. `unpack` leaves out text the game also uses as a lookup key.
  - **Images:** `unpack` extracts the interface pictures, `export` copies them to `translation/images`, `import`
    checks and keeps the edited ones, `repack` adds them to the patch, and `status` and `validate` report them.
  - **Also:** scripts the patch can't replace give no lines; `translate` sends the note and two rules for
    interface text.
  - **Test games:** 346 interface lines and 337 pictures in the first, 291 lines in the second, 93 lines and 219
    pictures in the third. An independent probe confirms most lines; the rest are calls over several lines and
    `@"…"` strings it can't read.
  - **Confirmed in the game** (2026-11-24): a patch installed by the debug build showed the first game's menu bar
    in English and the English "quit the game?" picture.
  - **Still open:** `.csv` tables (music and scene titles), strings built at run time, `.tlg` pictures (the
    ones in `.pimg` menus are read since 2026-12-04, below).
- **Test games per engine (done 2026-11-26):** the real-game tests read a game map instead of environment variables,
  and run once per game of each engine.
  - **The map:** `tests/games.json`, the only place a game's folder is set, with a `notes` field pointing at its
    notes; [GAMES.md](GAMES.md) lists the games for people, without paths. Each game has its notes in `games/`,
    named after it (`games/beyond-clouds.md`, …), in place of the numbered `TEST-GAMEn.md`.
  - **Per engine:** `KiriKiriGameTests` and `ShiinaRioGameTests` run the whole pipeline on every game of the map:
    a dialogue line and its speaker, an interface line or a choice, and an interface image end up in the patch,
    read back as the game reads it.
  - **Seven games pass:** four KiriKiri (Beyond Clouds, Nikuniku, Meiki, Tsukikage) and three Shiina Rio (BLOODY
    RONDO, Libra, NUKITASHI). BLOODY RONDO's tests read its registered install, checked against the probe's digest.
  - **Tsukikage ([tsukikage.md](games/tsukikage.md)):** KiriKiri Z, read without changes; most of its `.tjs` are
    compiled, so only 11 interface lines were offered at first (345 since 2026-12-04, below).
  - **NUKITASHI ([nukitashi.md](games/nukitashi.md)):** needed `UshimitsuCrypt` (from GARbro) and a fix to the key
    search, which took a wrong picture length when the small entries allowed two. Not checked in the game yet.
- **cxdec keys and KAGEX line mode: built** (2026-11-27), from an eighth test game, SINCLIENT
  ([sinclient.md](games/sinclient.md)): KiriKiri 2, cxdec archives GARbro doesn't know, `.ks` story in line mode.
  - **cxdec:** ported from GARbro (`Xp3/Cxdec.cs`, `THIRD-PARTY-NOTICES.md`). The reader decrypts after
    decompression; the patch is encrypted with the same keys, each file with its own Adler-32.
  - **Keys worked out** (`Xp3/CxdecKeySearch.cs`): from the plugin's control block and the archives' checksums.
    Small files give the low byte of their programs' results; a search over the generator's orders, choosing each
    slot when first needed, leaves one answer; switch points give the mask and offset; 300 files check it.
    SINCLIENT: 9 s on 28 cores, and all 15,807 files decrypt. Given GARbro's block for Nikuniku, it finds GARbro's
    settings too.
  - **Hidden blocks, from GARbro's database** (`Xp3/KnownCxdecBlocks.json`, `CxdecKnownBlocks`): Nikuniku's plugin
    builds its real block while the game runs (its `.decc` section is encrypted), so for the 63 games GARbro stores a
    block for, vnt carries it with the settings. `unpack` tries them first (a dozen small files each, then 300), then
    the search. Nikuniku: 0.6 s, and all 10,452 files decrypt; its pipeline tests now unpack the archives (17,874
    lines in 110 scripts, 366 interface images), and `--from-folder` keeps its own test.
  - **Asked first:** `vnt unpack` says the archives are encrypted and asks; `--decrypt` answers in advance, and
    without a terminal it's required. The keys are kept in `keys/xp3-cxdec.key`; `inspect` and word wrap use them.
  - **Line mode** (`KagParser`): a script with name lines (`【name/shown】`) or `[nor]` gets one message per text
    line, `[nor]` joining the next; speakers from the page's name line; KAGEX ruby (`[字'よみ]`) as text. SINCLIENT:
    33,855 lines in 267 scripts (14,680 before, run together and split at ruby). The other games' counts don't change.
  - **Confirmed in the game** (2026-11-27, SINCLIENT and Nikuniku): a patch encrypted with the cxdec keys (each
    file with its own Adler-32) loads without `version.dll`, and the first three lines of a new game show in English,
    inside the window. SINCLIENT's hidden name stays hidden.
  - **Not done:** SINCLIENT's exact wrap width and its novel-mode window; how Nikuniku's plugin builds its block,
    which would make GARbro's copy unneeded.
- **Test patch: built** (2026-11-27), planned in [TEST-PATCH.md](TEST-PATCH.md). `vnt repack --test` builds
  a patch in which a few lines are replaced by fixed English from `test-run.json` (the ruler, narration, a speaker,
  wrap, overflow, symbols, choices, interface text), the way `--wrap-test` builds its ruler. The project's
  `translation/` and `store/` don't change; `--wrap-test` stays as a shortcut on the same code.
  - **Speakers from test-run.json:** each test line shows its case's speaker (a dummy name such as "Testa", or none
    for narration), whatever the game's line was. Every story format can set one line's speaker
    (`IScriptFormat.CanSetSpeakers`): Shiina Rio `.TXT`, KAG tag mode, KAG line mode (a page of its own) and `.scn`.
  - **Test games:** all eight build it right after `unpack`: the ruler and T1 to T8 are the story script's first
    lines, in order, T2 and T3 with their names, and no case is skipped. Choices, titles and interface text are
    elsewhere or not in the game (titles, choices in `.ks` games).
  - **First in-game check, Tsukikage:** the ruler to T5 showed; T6's `&` stopped the game, because KAGEX evaluates a
    line's speech copy as a TJS string. Bugs for real translations too: `.scn` messages now escape `%`, `$`, `&`, `#`
    and `\` for the text renderer, and speech copies hold `&` and `$` as `＆` and `＄`. With both, the test went fine.
  - **Not done:** checking it in a game for Shiina Rio and the two KAG modes; detecting the script a new game starts
    with (the name-order guess is wrong for SINCLIENT, BLOODY RONDO and Libra; `--script` corrects it).
- **Script flags: built** (2026-11-27), in [TEST-PATCH.md](TEST-PATCH.md#script-flags).
  `vnt repack --flag-scripts` builds the real patch with the first dialogue line of every script replaced by the
  script's name, as in `translation/` without `.json`, so a new game shows which script it opens with: the
  engine-agnostic answer to detecting the start script.
  - **Not done:** checking it in a game.
- **Releases: built** (2026-11-30), in [Build and distribution](#build-and-distribution). Pushing a version tag
  publishes `vnt.exe` and creates a GitHub release with a zip of it and its notices. The docs' Getting started now
  begins with downloading it.
  - **Checked locally:** each step's script, run in a clone with test tags: the version check, publishing, the zip
    and its SHA-256, the notes for a first release, a stable release after a beta, and a pre-release, and the
    arguments given to `gh`.
  - **Not done:** the first real run, `v0.6.0`.
- **KiriKiri menu pictures (`.pimg`): built** (2026-12-04), from Tsukikage, whose menus are all in `uipsd/*.pimg`
  ([tsukikage.md](games/tsukikage.md), "Menu pictures").
  - **The format:** a `.pimg` is a PSB holding a menu's design layers, each picture a TLG5 resource. It's one of the
    engine's own image formats (`IEngine.ImageContainers`, as for Shiina Rio's `.S25`): `unpack` offers each layer
    with a picture as a PNG named after its groups (`title.pimg/title/buttons/main/off.png`), and `repack` writes the
    edited ones into a copy of the file.
  - **Our own code:** a TLG5 decoder and encoder (`Tlg/TlgCodec.cs`) and the `.pimg` reader and writer (`Pimg/`),
    written from the format. The PSB writer now starts resources 4 bytes apart, as the original files do.
  - **Tsukikage:** 299 pictures in 12 menus, 421 interface images in all. An independent probe (`pimg_survey.py`)
    decodes the same pixels; every file writes back unchanged, or with only the edited picture changed.
  - **Confirmed in the game** (2026-12-04): the title menu's buttons, redrawn in English in all three states (as
    drawn, under the mouse, clicked), showed in Tsukikage from a patch built by vnt.
  - **Not done:** TLG6, which Tsukikage doesn't use; loose `.tlg` pictures.
- **More KiriKiri interface text: built** (2026-12-04), from Tsukikage ([tsukikage.md](games/tsukikage.md),
  "Interface text").
  - **Dialog messages and the flowchart:** the yes/no questions and help lines of `main/custom.tjs`, the note in
    `main/default.tjs`, and the flowchart's headings, summaries and box labels in `main/scnchartdata.tjs`. Tsukikage
    now offers 345 interface lines in 6 scripts.
  - **Names the game shows and looks things up by:** the sprite viewer's outfit and expression names, in KAGEX's
    `info/*_info.txt` (`Stand/StandInfoFormat.cs`). The scenarios pick sprites by them, so the files are never patched
    (`IScriptFormat.HasShownKeys`). `repack` gives their English to the script that draws them instead
    (`CanShowKeys`, `PatchContent.ShownKeys`): in `main/custom.tjs`, a table and a hook in the viewer's
    `drawDressText` and `drawFaceText`. `unpack` offers them only when a script draws them, and `validate` warns when
    one name gets two translations.
  - **Tsukikage:** 173 names in 13 files, 40 different ones; `info_survey.py` gives the same. Beyond Clouds draws its
    names another way, so its counts don't change.
  - **Not checked in the game:** the sprite viewer's buttons.
- **Phase 9 (desktop app): done** (2026-12-06, version 0.7.0, the first release with the app). It was built on the
  `desktop-app` branch, now merged into `main`; plan in [PHASE-9-DESKTOP-APP.md](PHASE-9-DESKTOP-APP.md).
  - **The app:** `vnt-app.exe`, built with WinUI 3, calls `Vnt.Workflows` directly and covers every command. It
    ships self-contained in an `app\` folder beside `vnt.exe` (`bin\` in 0.7), and both use the same projects.
  - **9.0, the spike: done.** An empty app lists the projects. It builds with the `dotnet` CLI alone and publishes
    trimmed, and the release zip (41 MB) started in a clean Windows Sandbox.
  - **Mockups:** five clickable screens, all approved (2026-12-06).
  - **9.1, `Vnt.Workflows`: done** (2026-12-06). Each command's work moved out of `Vnt.Cli` into a library both
    programs call. It returns decisions instead of asking, reports progress as records, and the common errors carry
    a fix the app can show as a button. The CLI prints what it printed.
  - **9.2, the shell, projects and settings: done** (2026-12-06). The app lists, creates, opens and configures
    projects: the projects page, new project, the overview, project settings and app settings with the API keys.
    Opening a project makes it the CLI's active project, and the published app passes its smoke test.
  - **9.3, the pipeline pages: done** (2026-12-06). Check the game, unpack and export, review (problems and
    status), and build and install, with "Build and install" in one click, uninstall and the test tools. Both test
    games went from a new project to an installed patch with a translated line in the app, then were uninstalled.
  - **9.4, the AI pages: done** (2026-12-06). Game context (VNDB search and fetch) and Translate: every option, the
    estimate, check and prompt, batches, and a run that goes on when the page is left. A trial run was cancelled
    midway and resumed in the app, with a local server and with Anthropic. A rejected key or retired model now
    offers its own fix.
  - **After 9.4** (2026-12-06): a project can be deleted in the app: its patch is uninstalled first and its folder
    goes to the Recycle Bin. The app's folder is now `bin\`, with WinUI's strings in English only: 136 files instead
    of 306. The app also had its own version (0.0.1) until 9.5.
  - **9.6, the editors: done** (2026-12-06), before 9.5. Lines (a filtered list of every line, edited below it,
    with placeholders as chips and validate's problems as it's typed), speaker names, the glossary, the brief and
    context files, interface images and the test patch's cases. Changes are saved with a Save button, and the app
    asks before leaving them. Review's problems open their editor. Lines edited in the app were imported as
    `reviewed`, and Lines opens 32,741 lines in under 0.2 s.
  - **9.5, shipping and docs: done** (2026-12-06). The app and `vnt.exe` share one version, 0.7.0. The release
    zip has the app in `bin\`, and the release workflow checks that it starts. `vnt app` opens it on the active
    project. The docs have a "Desktop app" guide and a page for `vnt app`, and the notices cover .NET, the Windows App
    SDK and WebView2's loader. Double-clicking `vnt.exe` to open the app, and a Start menu offer, are left for later.
  - **After 9.5** (2026-12-08): `vnt delete` deletes a project from the command line, with the app's workflow. It
    deletes the active project (or the one named with `--project`), says what will happen and asks first; `--yes`
    skips the question, and without a terminal it deletes nothing unless `--yes` is given.
  - **Reviewed text** (2026-12-08): each line of the translation files has a `reviewed` field, empty by default,
    for a person's corrected English beside the translation. When it's filled, `repack`, `validate` and `import`'s
    placeholder check use it in place of `translation`, and the line counts as reviewed (`TextUnit.EffectiveStatus`),
    while `status` keeps describing `translation`. `vnt translate` never changes it and doesn't send lines with it
    unless asked. Older files without the field read it as empty. The app's Lines editor has a Reviewed box beside
    the translation, and its list shows the English the game will show.
  - **0.7.1** (2026-12-08): the version for `vnt delete` and reviewed text, never tagged; they ship in 0.8.0.
- **Phase 10 (SystemNNN engine): the scripts, the music room's titles and the interface pictures built and checked
  in the game, in single-byte mode** (2026-12-12), in
  [PHASE-10-SYSTEMNNN.md](PHASE-10-SYSTEMNNN.md), from an evaluation of MinDeaD BlooD
  ([mindead-blood.md](games/mindead-blood.md)).
  - **The engine:** SystemNNN, Black Cyc's own. Scripts, settings and lists are loose files, and pictures are in `.gtb`/`.gpk`
    packs.
  - **Built (10.1–10.4):** `src/Vnt.SystemNNN` reads and rebuilds `.spt` scripts. `init`, `inspect`, `unpack` and
    `export` give 38,285 messages with 218 speaker names, 93 choice options with 3 questions, and 8 texts the engine
    draws from its settings files, as lines. `repack` writes each changed file, and `game.fxf` in single-byte mode
    (`codeByte 1`); `install` replaces each file with a `.BAK`. Word wrap is 48 columns and 4 rows. Tested by
    `Vnt.SystemNNN.Tests` and `SystemNNNGameTests`.
  - **Built (10.5):** the `.gtb`/`.gpk` picture packs, rebuilt byte for byte when unchanged. `unpack` offers all
    368 interface pictures (each pack a folder, `dwq/sys0.gpk/ta_md7_title01.png`): the 173 stored as PNG or JPEG as
    they are, and as PNG the 179 stored with a mask (BMP, packed BMP or JPEG), the mask as alpha, and the 16 plain
    BMPs, upright, all decoded by our own code, a baseline JPEG decoder included (`Core/Images/Jpeg`). `repack`
    writes an edited one into a copy of its pack with a new `.gtb`, a masked one as a PNG entry and an opaque plain
    BMP as a BMP entry in the engine's order. The music room's 27 titles (`nya/listenbgmlist.xtx`) are `system`
    lines.
  - **Core changes:** a replaced file may be in a folder of the game (`spt/a01.spt`), an engine can add files to
    every patch (`IEngine.PatchSettings`), test patches go into the first script the game plays when it lists
    them (`IEngine.PlayOrder`), and an archive's build can name files that change with it, such as a pack's index
    (`ArchiveBuildResult.Companions`), which the patch replaces too. An image format can offer its one picture
    beside its file rather than in a folder named after it (`IImageContainerFormat.PicturePath`).
  - **Checked in the game (10.0):** single-byte mode draws English narrow and whole, every period included, 48
    columns to a row, and the backlog fits. Choices show their English options and yellow questions, in 48 columns
    too. Translated names keep their voices. Save slots show a picture and the
    date; menus and the settings screen are pictures. In the game's own mode, squeezed with `space -10`, periods
    after letters vanish and the backlog's rows run off the screen, so patches no longer use it.
  - **Checked in the game (10.5):** an edited settings screen and quit question from their rebuilt packs, and the
    music room's English titles, drawn as text; titles over about 23 characters run past the list. Then the title
    logo (a BMP with a mask) and copyright line (a JPEG with a mask), edited and written back as PNG entries: drawn
    in the originals' places with their transparency. The unpatched logo showed that the engine reads a 24-bit
    pixel red first, unlike an ordinary BMP.
  - **What single-byte mode needs:** plain ASCII (`validate` reports the rest, and `#`), codes as letters (`#心` →
    `#h`), and every Japanese text translated, the settings files' too, without spaces in those.
  - **Not done:** a plain BMP seen in the game (nothing found names the 16 for a screen), and whether the settings
    screen draws `charaname.xtx`'s names.
- **0.8.0** (2026-12-12, released 2026-12-13): the version for SystemNNN. The release zip's app folder is renamed from
  `bin\` to `app\`, so it says what it holds; the release notes and the Desktop app guide tell 0.7 users to delete
  the old `bin\`. A flat folder sharing one set of DLLs was weighed and turned down: about 12 MB saved, for a custom
  publish step and about 140 files beside `vnt.exe`. `dotnet publish src/Vnt.Cli -c Release -r win-x64` now lays out
  the whole release folder (`PublishAppBeside` publishes the app into `app\`), and the release workflow zips it.
  The first release run failed: on a clean machine the app's packages were never restored, because `vnt.exe`
  doesn't reference it, so `PublishAppBeside` now restores the app before publishing it.
- **More KAGEX interface text** (2026-12-16, after SINCLIENT's interface was translated in chat): `TjsScriptFormat`
  offers the settings menus built by `getSysArgRadioMenu`/`getSysArgCheckMenuItem` and each option of their lists
  (a translation of an option can't hold `:`), a caption made of literals joined with `+`, the error messages of
  `_errorInformMessageMap`, text a variable holds for a message box, and the yes/no dialog's buttons. 62 more lines
  in SINCLIENT, 61 in Beyond Clouds, 62 in Nikuniku, 1 in Meiki and Tsukikage, confirmed by
  `tjs_ui_probe.py`; no existing line or ID changed ([sinclient.md](games/sinclient.md)).
- **KAGEX's dialogs and notices** (2026-12-18, after a sweep of SINCLIENT's scripts for Japanese a player sees):
  `TjsScriptFormat` offers the shown arguments of `System.inputString`, the font dialog (`doUserSelect`,
  `selectFontDoUserSelect`) and the dialog items of `exmenuintf.tjs` (`PushButton`, `addTrackBar`, …), the options of
  the gamepad dialog's `bindList`, KAGEX's `versionstring`, `changed:` (not when it starts with a key), `comment:`,
  `status:`, `menu:` and `preRendTag`, names ending in `SpeedSample`, a format string (`"…".sprintf()`) as a value,
  and a piece of a shown message joined to code with `+`, whose note shows the message. 66 more lines in SINCLIENT and
  Beyond Clouds, 61 in Nikuniku, 3 in Meiki and Tsukikage, confirmed line by line by `tjs_ui_probe.py`; no existing
  line or ID changed ([sinclient.md](games/sinclient.md)).
- **Translation errors kept apart from the English** (2026-12-17, after a SINCLIENT batch run stored
  "[Not translated]" as English in 118 lines and gave 116 failed lines' reasons only in the console): each line
  has an optional `error` field, and `vnt translate` never puts anything but English into `translation`. Failed,
  refused and errored lines say why there, and a later translation, or a person's English after `import` or a save
  in the app, clears it. A note in place of a line's English (`StandInNote`: "[Not translated]", "[Omitted]", …) is
  a refusal, and an answer mostly made of them is split like one; such notes already stored as `machine` are
  translated again by the next run and never sent as context. `validate` warns about each line with an error and
  each note, and the app's Lines editor shows the error.
- **0.9.0** (2026-12-27): the version for the three entries above, and for spaces in SystemNNN's settings texts and
  music room titles, written as byte 0x80 where they had to be joined with `_`.

| Topic | Decision |
|---|---|
| Language | C# on .NET 10 (LTS) |
| Distribution | One self-contained `vnt.exe` (single-file, trimmed). Users install nothing. From phase 9, the desktop app `vnt-app.exe` ships beside it in an `app\` folder (`bin\` in 0.7), self-contained too. |
| Projects | Choose the game folder once with `vnt init`. It creates `projects/<name>/` next to `vnt.exe` and makes it the active project, so later commands need no paths. The game folder isn't touched until `vnt install`. |
| Dependencies | No third-party packages in `vnt.exe` and the libraries, only the .NET standard library. The desktop app also uses the Windows App SDK, and nothing else. MSTest is used for tests only and never ships. |
| Format code | Everything KiriKiri-specific is written from scratch. Existing projects are documentation only (see [References](#references)). |
| Translation files | JSON: one file per script, plus `names.json` for speaker names. |
| Config files | JSON (`project.json`, game profiles). TOML isn't in the standard library. |
| Encrypted games | **cxdec:** `unpack` works out the keys from the game's own files after asking, or takes them from GARbro's database for the 63 games whose plugin hides its control block, and `repack` encrypts the patch with them (see [XP3 archives](#xp3-archives)). **Other schemes, or cxdec it can't solve:** files from another tool through `unpack --from-folder`; `repack` encrypts the patch with the key stream of one extracted original, confirmed in the second test game. KirikiriTools' `version.dll` stays the fallback for schemes neither covers. Encryption we can't handle yet follows the steps in [Unsupported encryption](#unsupported-encryption-later). |
| UI text and images | Interface text is `system` lines from the places a format knows are shown (KiriKiri: `.tjs` calls and properties), never text the game also looks things up by. Interface pictures are edited by hand in `translation/images` and go into the patch when they differ from the original. See [UI-TEXT-AND-IMAGES.md](UI-TEXT-AND-IMAGES.md). |
| AI translation | Planned for phase 7: `vnt translate` fills the translation JSON files before repacking, with one AI translator given rich context: an editable golden prompt, characters and story from VNDB, names and glossary. Claude, GPT, or a local model behind an OpenAI-compatible server. Milestone 7.1 is built: the core and `vnt translate`, with the providers next. See [AI translation](#ai-translation-planned). |

## Workflow

```
game folder ──unpack──▶ raw/ ──parse──▶ store/ ──export──▶ translation/*.json
                                          ▲                       │
                                          │            translate (AI fills empty lines)
                                          │                       │
                                          │            review (translators edit)
                                          │                       │
                                          └────────import─────────┘
store/ + raw/ ──repack──▶ build/patchN.xp3 ──install──▶ game folder
```

The **store** is the tool's own copy of every text line plus the last imported translations; `repack`
builds only from it. The **translation** files are the working copy that translators (and later the AI
step) edit. This split means translations survive unpacking again (for example after a game update), and
lets new export formats or the AI step plug in without touching engine code.

`translate` works on the same translation files that translators edit, so AI output and human edits
live in one place and go through the same `import` and `validate` checks.

### How translations move between the folders (built in phase 1)

- **Lines are matched by ID and Japanese text.** Script formats re-read the original script in `raw/`
  when putting text back, so no positions need to be stored.
- **`unpack`** prepares `raw/` and `store/` next to the old folders and swaps them in only when everything
  worked. Imported translations carry over to lines whose ID and Japanese are unchanged. Our own installed
  patch is never read back in.
- **`export`** never overwrites work. A line keeps the translation from its file when the ID and Japanese
  still match, otherwise the last imported one. Translations whose line changed or disappeared move to the
  file's `removed` list.
- **`import`** skips lines whose Japanese changed since export (with a warning), and settles statuses:
  - no text means `untranslated`
  - text typed by a human means `reviewed`
  - AI text a human changed becomes `reviewed`
  - unchanged AI text stays `machine`
- **`install`** records what it put into the game folder in `project.json`, backs up any game file with the
  same name, and `uninstall` removes only recorded files and restores the backups.
- **File names from archives or JSON are checked** before use, so a bad name can't write outside the project
  or touch other files in the game folder.

## CLI commands

You choose the game folder once. `vnt init` creates a project for it in the tool's `projects/` folder and
makes it the **active project**. Every other command works on the active project, so no paths are needed.
Everything is extracted, translated and repacked inside the project folder. The game folder isn't touched
until `vnt install`.

```powershell
vnt init "D:\Games\SomeVN"     # creates projects\SomeVN and makes it active
vnt inspect
vnt unpack
vnt export
vnt context fetch v12345       # phase 7: characters and story from VNDB
vnt translate                  # phase 7, or edit translation\*.json by hand
vnt import
vnt repack
vnt install
```

### Project commands

| Command | What it does |
|---|---|
| `vnt init <game_dir> [--name NAME]` | Detects the engine, creates `projects/<name>/` and makes it active. The name defaults to the game folder's name. Running it again for the same game folder reactivates the existing project instead of creating a second one. |
| `vnt projects` | Lists all projects and marks the active one |
| `vnt use <name>` | Switches the active project |
| `vnt open` | Opens the active project's folder in Explorer |
| `vnt app` | Opens the desktop app (`app\vnt-app.exe`) on the active project (phase 9) |
| `vnt config game <path>` | Updates the game folder if the game moved |
| `vnt config workspace <path>` | Changes where projects are stored |
| `vnt config wrap auto\|off` | Detects word-wrap settings from the game again, or turns word wrap off |
| `vnt config wrap-width <n>` | Sets the message window's text width measured with `vnt repack --wrap-test` |
| `vnt config wrap-min-scale <n>` | The smallest size, in percent, that lines too long for the window may be drawn at (100 never shrinks) |
| `vnt config model` *(phase 7.1)* | Chooses the provider (Anthropic, OpenAI or a local OpenAI-compatible server), then a model from that provider's own list |
| `vnt config api-key <provider>` *(phase 7.1)* | Saves a provider's API key, entered without echo and stored encrypted for your Windows account |

Any command also accepts `--project <name>` to run once on another project without switching.
Every command starts by printing which project it is working on, so it's always clear what will change.

### Pipeline commands

| Command | What it does |
|---|---|
| `vnt inspect` | Checks the game: archives, signs of encryption, script types, text encodings |
| `vnt unpack [--from-folder DIR] [--all]` | Extracts script files from the game's archives into `raw/` and parses them into `store/`. `--all` extracts every file, not just scripts. `--from-folder` takes files extracted by another tool instead. |
| `vnt export` | Writes translator files to `translation/`, keeping existing translations |
| `vnt context search\|fetch` *(phase 7.2)* | Finds the game on VNDB and writes its characters and story into the project, filling name readings into `names.json` |
| `vnt translate` *(phase 7.1–7.5)* | Fills empty translations using an AI model (Claude, GPT or a local OpenAI-compatible server) and the project's golden prompt. `--estimate` shows the expected cost or time first; `--batch` uses the provider's cheaper asynchronous batch API; `--show-prompt` prints what would be sent |
| `vnt import` | Reads translations back into `store/` and checks them |
| `vnt status` | Translation progress per file (translated, reviewed, machine), totals and names |
| `vnt validate` | Errors: placeholders that don't match, text the game would misread. Warnings: rows that don't fit the window, unused glossary terms. Exits with 1 on errors |
| `vnt repack [--flag-scripts]` | Puts translations into the scripts and builds `build/patchN.xp3`. `--flag-scripts` replaces each script's first dialogue line with its name, to see in the game where it starts |
| `vnt install` / `vnt uninstall` | Copies the patch (and `version.dll` if needed) into the game folder with a backup, or removes it. Shiina Rio: renames the game's archive to `NAME.BAK` and moves the patch in; `uninstall` renames it back |

## Architecture

### Solution layout

```
vn-translator/
  VnTranslator.slnx
  global.json                    pins the .NET 10 SDK and the MSTest version
  Directory.Build.props          shared settings (net10.0, nullable, warnings as errors, output to artifacts/)
  docs/                          the user documentation, published with GitHub Pages
  dev-docs/                      PLAN.md, JOURNEY.md, PHASE-7-AI-TRANSLATION.md, PHASE-8-SHIINA-RIO.md,
                                 UI-TEXT-AND-IMAGES.md, GAMES.md (the test games), games/<game>.md
  src/
    Vnt.Core/                    knows nothing about KiriKiri
      Models/                    TextUnit, TextKind, TranslationStatus
      Engines/                   IEngine, IArchiveFormat, IScriptFormat, GameProfile, EngineRegistry
      Projects/                  Workspace (settings, active project), Project, ProjectConfig, ProjectNames
      Storage/                   store and translation files, JSON reading/writing, safe paths
      Pipeline/                  Unpacker, Exporter, Importer, Repacker, Installer
      Text/                      placeholders, word wrap, wrap settings, TrueType reader, font metrics
      Images/                    ImageInfo: format and size of PNG, JPEG and BMP interface pictures
    Vnt.KiriKiri/
      KiriKiriEngine.cs          detection + wiring
      Xp3/                       Xp3Reader, Xp3Writer, Adler32
        Crypt/                   later: per-game decryption classes
      Text/                      encoding detection (BOM / Shift-JIS), descrambler, pre-rendered fonts (.tft)
      KiriKiriWrapDefaults.cs    word-wrap settings and message font detected from the game
      Kag/                       KagLexer, KagExtractor, KagInjector, KagProfile
      Psb/                       PsbReader, PsbWriter, PsbValue, PsbNameTree, PsbDocument (MDF)
      Tjs/                       TjsLexer, TjsScriptFormat (the interface text in .tjs scripts)
      Stand/                     StandInfoFormat (the sprite viewer's outfit and expression names)
      Scn/                       ScnScriptFormat, ScnText (placeholders)
      Profiles/                  default.json (embedded in the exe)
    Vnt.ShiinaRio/               phase 8: RIO.INI, WARC archives, inspect; .TXT scripts next (PHASE-8-SHIINA-RIO.md)
    Vnt.Translation/             phase 7; knows nothing about game engines or the console
      Providers.cs               ITranslationProvider, the provider registry
      ApiKeyStore.cs             API keys, DPAPI-encrypted in %LOCALAPPDATA%\vnt\keys.json
      PriceTable.cs, Prices.json the small, dated price table built into the exe
      GoldenPrompt.cs            prompt.md and its built-in template (DefaultPrompt.md)
      PromptBuilder.cs           fixed instructions first, lines last; the length budget
      BatchPlanner.cs            groups lines by scene, sizes batches to the model's window
      AnswerReader.cs            reads answers leniently (thinking text, code fences)
      TranslationCache.cs        cache/: saved answers
      TranslationRunner.cs       selects, sends, checks, retries, saves; --names
    Vnt.Cli/
      Program.cs                 entry point, Ctrl+C handling
      CliApp.cs                  parses, shows help or runs a command
      HelpWriter.cs
      ExitCodes.cs
      Parsing/                   our own argument parser (ArgParser, command/option specs, results)
      Commands/                  CommandCatalog, ProjectCommands, PipelineCommands, CommandServices (engine list)
  tests/
    Shared/                      helpers linked into every test project (temporary folders)
    Vnt.Cli.Tests/               parser, help, project commands, end-to-end pipeline
      Fakes/                     fake engine (zip archives, simple text scripts) and test CLI runner
    Vnt.Core.Tests/              paths, names, workspace, export/import rules, JSON format
    Vnt.KiriKiri.Tests/          engine tests; later small handmade .ks, .xp3 and .scn fixtures
```

### Engine interfaces

```csharp
public interface IEngine
{
    string Id { get; }                              // "kirikiri"
    string DisplayName { get; }                     // "KiriKiri"
    IArchiveFormat? Archive { get; }                // null while not supported yet
    IReadOnlyList<IScriptFormat> ScriptFormats { get; }
    double Detect(string gameDirectory);            // confidence 0..1
    IReadOnlyList<string> FindArchives(string gameDirectory, string? ownPatchFileName);  // load order
    string ChoosePatchFileName(string gameDirectory);   // e.g. patch2.xp3, or BR_T.WAR for a replacing patch
    PatchKind Patch { get; }                        // NewArchive (KiriKiri) or ReplacesArchive (Shiina Rio)
    IReadOnlyDictionary<string, string> AssignPatchArchives(string gameDirectory, IReadOnlyCollection<string> entryPaths);
                                                    // replacing patches: the archive each file goes into
    string? CheckGameFolder(string gameDirectory);  // why a patch here wouldn't reach the game, or null
    string GetOverrideKey(string entryPath);        // entries with the same key replace each other
    bool IsReplaceable(string archivePath, string entryPath);  // KiriKiri: data.xp3 root files can't be
    string GetPatchEntryPath(string scriptPath);    // KiriKiri: file name only (patches are read flat)
    bool IsUiImage(string? archivePath, string entryPath);  // interface pictures to extract for editing
    Task<InspectionReport> InspectAsync(string gameDirectory, string? ownPatchFileName, CancellationToken ct);
}

public interface IArchiveFormat
{
    IArchiveReader Open(string archivePath);        // Entries + ExtractAsync(entry, stream)
    Task BuildAsync(string outputPath, IReadOnlyList<PackFile> files,
                    string? originalArchive, string projectDirectory, CancellationToken ct);  // original: replacing patches
}

public interface IScriptFormat
{
    string Id { get; }                              // "kag", "scn"
    bool CanHandle(string path);
    IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile);
    byte[] Inject(string path, byte[] data,
                  IReadOnlyDictionary<string, string> translations, GameProfile profile);
    IReadOnlyCollection<string> FindLookupKeys(string path, byte[] data);  // text the game looks things up by
}
```

The pipeline itself (unpack, export, import, repack, install) lives in `Vnt.Core` and works for any engine,
so later phases only add engine pieces. Engines are listed in `CommandServices.CreateDefault()` in `Vnt.Cli`.
Adding an engine means adding a project and one line there. There is no reflection-based plugin loading,
which keeps trimmed single-file builds safe.

### Text units

Each translatable line is a `TextUnit`:

| Field | Meaning |
|---|---|
| `Id` | Stable ID, e.g. `ch01.ks#0042` |
| `Kind` | Dialogue, Name, Choice, Title, System (interface text) |
| `Speaker` | Speaker name, if any |
| `Source` | Original Japanese, with inline tags turned into `{placeholders}` |
| `Translation` | English text, empty until translated |
| `Status` | `untranslated`, `machine` (AI wrote it), `reviewed` (a human checked it), `refused` / `failed` (AI couldn't translate it) |
| `Origin` | For AI lines: provider, model, date |
| `Context` | Position in the script, label, line number (lets the AI step send whole scenes) |

What a translator sees:

```json
{ "id": "ch01.ks#0042", "speaker": "春香",
  "source": "おはよう！今日も{emb:f.name}と一緒だね。",
  "translation": "", "status": "untranslated",
  "context": { "label": "*morning", "line": 118 } }
```

Speaker names are translated once, in `names.json`. Each translation file starts with a `formatVersion`,
so the format can grow without breaking older files. `Status` and `Origin` exist from phase 1, so adding
the AI step later needs no file migration.

### Tool folder and projects

```
VN Translator/               wherever you unzip vnt.exe
  vnt.exe
  vnt.settings.json          workspace location, active project
  projects/                  the workspace (location can be changed)
    SomeVN/                  one folder per game
      project.json           engine, game folder path, game profile (speaker patterns, wrap width…)
      raw/                   extracted files, never modified
      store/                 the tool's own data, one file per script; images.json and the imported images/
      translation/           what translators edit: one JSON per script + names.json + images/ to edit
      glossary.json          fixed translations for terms (places, items, honorific rules); used by the AI step and validate
      prompt.md              the golden prompt: translation brief for the AI (tone, honorifics, character voices)
      context/               story.md and characters.md, from VNDB or written by hand (phase 7)
      cache/                 saved AI responses, so re-runs don't pay twice
      build/                 patched scripts + patch archive
      backup/                game files replaced by install, put back by uninstall
      fonts/                 the game's message font, copied for word wrap
```

- The tool folder is found with `AppContext.BaseDirectory`, which points at `vnt.exe`'s folder in single-file builds.
- If that folder isn't writable (for example under Program Files), settings go to `%APPDATA%\vnt\` and
  projects to `Documents\VN Translator\projects`. `vnt config workspace` can move new projects anywhere.
- Everything for one game stays in one folder, so a project can be zipped, backed up or moved.
- API keys never go in the tool folder or a project folder (see [AI translation](#ai-translation-planned)),
  so both can be shared safely.

## KiriKiri support

### XP3 archives

- **Reader:** both header versions (with and without the extra header used by newer KiriKiri 2 builds),
  raw or zlib-compressed index, `File` / `info` / `segm` / `adlr` chunks, files split into segments,
  each segment optionally zlib-compressed. Adler-32 is checked when it isn't zero. Unknown chunk types are skipped.
- **Writer:** Xp3Pack's format. Each file is zlib-compressed, the index is uncompressed, and every Adler-32
  is 0. The zero checksum tells `version.dll` to skip the game's decryption for those files.
  The patch is named `patchN.xp3` using the next unused number.
- **Encrypted archives:** `inspect` reports the signs (checksum mismatches, zlib failures, unreadable text,
  hashed file names). Extraction then goes through `--from-folder`, using files from GARbro or KrkrExtract,
  or the `version.dll` dump mode (`extract-unencrypted.txt`).
- **Seen in the second test game:** the index is readable (names, sizes, and the Adler-32 of the decrypted
  files), and only the contents are encrypted, after decompression. Extracted files can therefore be checked
  against the index ([nikuniku.md](games/nikuniku.md)).
- **Encrypting the patch** (games that decrypt every archive, ours included):
  - **What it relies on:** KiriKiri 2 gives a game's decryption code only a file's hash (its Adler-32 field)
    and the position in the file. So the key stream for one hash is the encrypted bytes XOR the plain bytes of
    any original file with that hash.
  - **Learning:** `unpack --from-folder` finds the largest extracted original (same name, size and Adler-32 as
    in the archive). If its archive copy differs, the archives are encrypted, and its key stream and hash are
    saved in the project (`keys/xp3-patch.key`).
  - **Writing:** `repack` XORs every file with that key stream and stores the donor's hash. The game's own
    decryption then gives back the plain files.
  - **Limits:** no reverse engineering is needed, but the donor must be at least as large as the largest
    patched file. Schemes that depend on anything else, such as the file name, need `version.dll` or a
    per-game class.
- **cxdec, decrypted by vnt** ([sinclient.md](games/sinclient.md)):
  - **The cipher:** GARbro's CxEncryption, ported (`Xp3/Cxdec.cs`). A game's settings are its plugin's 4 KB
    control block, a mask and offset (where a file's second key starts) and three orders that map the program
    generator's random choices to instructions.
  - **The settings:** worked out by `CxdecKeySearch` from the game's own files: the index's Adler-32 judges every
    guess, and 300 files spread over all sizes check the answer.
  - **Hidden blocks** ([nikuniku.md](games/nikuniku.md)): some plugins build the real block while the game runs.
    For the 63 games GARbro stores a block for, vnt carries it and the settings (`KnownCxdecBlocks.json`, imported
    by `garbro_cxdec.py --export`), tried before the search: a dozen small files each, then the same 300.
  - **Reading:** `Xp3ArchiveFormat.Open(archive, project)` decrypts with the project's keys (`keys/xp3-cxdec.key`),
    when the plugin they were found with is the game folder's (its own block, even when the keys use another).
  - **Writing:** `repack` encrypts each patched file with the keys for its own Adler-32, which the index stores,
    so the game and vnt's reader read the patch like the game's archives. Takes precedence over a learned key.
  - **Not covered:** changed cxdecs (GARbro's Senren, Nana, Cabbage variants and others), and hidden blocks GARbro
    doesn't have: the search gives no answer, and `--from-folder` stays the way.

### Unsupported encryption (later)

`version.dll` doesn't unpack games; it only makes them load our patch (apart from its dump mode).
When a new game's archives can't be read, try these in order:

0. **cxdec:** `vnt unpack` works out the keys itself when the plugin has a standard cxdec control block (done
   2026-11-27, [XP3 archives](#xp3-archives)).
1. **GARbro.** It already supports many games' encryption.
2. **Dump the files while the game runs.** The game has to decrypt its own files to play them, so a tool
   that hooks the running game gets them already decrypted, whatever the encryption: KrkrExtract, KrkrDump,
   or `version.dll`'s `extract-unencrypted.txt` mode (which only saves files as the game reads them).
   The output goes into `vnt unpack --from-folder`.
3. **Reverse-engineer it.** The decryption code is in the game's .exe or a `.tpm` plugin. Find it with a
   debugger or disassembler (x64dbg, Ghidra) and rewrite it as a decryption class in `Xp3/Crypt/`.
   The XP3 reader gets a slot for per-game decryption, chosen by the game profile, so each new scheme
   is a single new class. KiriKiri schemes are usually XOR-style, so the same code can encrypt too.

If `version.dll` also can't make the game load our patch:

- encrypt the patch with the scheme from step 3 (then no DLL is needed), or
- write our own hook (see "Later" in [Phases](#phases)).

Steps 1 and 2 already work with the plan as it stands (`--from-folder`, phase 2). Step 3, the decryption
slot and patch encryption are later work.

### Text files

- **Encodings:** UTF-16LE with BOM, UTF-8 with BOM, otherwise Shift-JIS (code page 932).
- **Scrambled files:** signatures `FE FE 00 FF FE`, `FE FE 01 FF FE` (bit transforms) and `FE FE 02 FF FE`
  (zlib-compressed). The game reads plain text back, so nothing needs re-scrambling.
- **Output** is always UTF-16LE with BOM, so any English character works.

### `.ks` scripts (KAG)

- **Lexer:** labels (`*label|title`, where the title is a save-slot name), `;` comments, `@commands`,
  `[tags]`, plain text. `iscript`/`endscript` and `macro`/`endmacro` blocks are skipped.
Built in phase 3 for story text (`KagParser`, `KsScriptFormat`) and checked against the third test game.

- **Messages:** a message runs from its first text to the first tag that isn't an inline one, so a game's own
  page macros (such as `[ps]`) end it without configuration.
  - **Inline tags:** `r`, `l`, `ruby`, `font`, `resetfont`, `ch`, `emb`, `graph`, `wc`, `wait`, `nowait`,
    `endnowait`, `delay`, `style`, `resetstyle`.
  - **Before the text:** inline tags on the same line just before a message's text belong to it (ruby on the
    first character).
- **Tags:** a quote only quotes at the start of an attribute value, as in KAG. A stray quote elsewhere doesn't
  hide the closing bracket.
- **Speakers:** the name tags `name`, `nm`, `speaker`, `talk`, `cn` and `名前`, with their name in `text`, `t`,
  `fn`, `name` or `n`. Translated names replace the attribute's value.
- **What translators see:**
  - `[r]` is a line break, regenerated by word wrap
  - other inline tags are `{[tag]}` placeholders
  - ruby is `[よみ]字`, as in `.scn`, and left out of English
  - literal braces are doubled
- **IDs:** they follow labels, `script#label.n`. A label used twice gets `~2`; messages before the first label
  are `script#n`.
- **Reinsertion:** splices text back by position, so everything else stays exactly as it was.
  - **Untranslated scripts** stay byte for byte.
  - **Patched scripts** are written as UTF-16 with a BOM.
  - **Escaping:** literal `[` becomes `[[`, and a `*`, `;` or `@` that would start a line is written with
    `[ch]`.
- **Later:** `#name` lines, `【name】` names and choice commands (`sel01`–`sel04`, `AddSelect`, `link`). None of
  the test games needs them yet.

### `.scn` scenarios (PSB)

Built in phase 5, confirmed in the test game, and checked against the second test game.

- **Which files:** every `.scn` file, such as `1_01.ks.scn` or `s101.txt.scn`. Data tables without scenes give
  no text and get no translation file.
- **Compressed wrapper:** `mdf\0` + uncompressed size + zlib data; saving keeps the wrapping.
- **PSB reader:** header (versions 2–4), name table (a byte trie), string table, typed value tree, resources.
- **PSB writer:**
  - **No byte-for-byte copies.** The original tool deduplicates storage in a way that isn't practical to
    copy exactly, so translated files are rewritten. Untranslated scripts are never rewritten.
  - **Name table:** the original is copied byte for byte.
  - **Value tree and string table:** re-encoded with the smallest widths. Identical items in the same
    list share storage, and strings are stored once each.
  - **Resources:** copied.
  - **Safety net:** read, write and read again gives an identical value tree for every real file, and
    writing is repeatable.
- **Scenario layout** (per scn-tool): `scenes[{label, title, texts[], selects[{text}]}]`, with two text
  layouts:
  - **v1:** `[name, display_name, text, voice, flag, state, nowait, speech_text, search_text]`, the last three
    optional. Both test games use it.
  - **v2:** `[name, [[display_name, text, speech_text, search_text], …]]`.
- **Speech and search copies:** the message without codes, for text-to-speech and the scene search (KAGEX's
  `StorageData.tjs`). A translated line gives them its plain translation; untranslated lines keep theirs.
- **Line IDs** follow the structure: `1_01.ks.scn#s2.t0` (scene 2, text 0), `#s2.t0.d1` for v2 dialogues,
  `#s3.c0` for choices, `#s3.title`.
- **Speakers:** `display_name` (e.g. `？？？`) wins over `name` for the speaker shown to translators.
  Translating names (phase 6) will set `display_name` and leave `name` alone, because the game also uses
  `name` as an internal ID.
- **Formatting codes** (`%f…;`, `%b`, `%p-1;`, `%D1149`, `#color;`, `$eval;`, `&image;`, …, from VNTextPatch's
  list and KAGEX's `TextTagConverter.tjs`) become `{code}` placeholders, and literal braces are doubled.
- **Line breaks and ruby readings** (`[ruby]text`) stay as plain text. Games store line breaks as newline
  characters (the first test game) or as the escape `\n` (the second); both show as line breaks, and `repack`
  writes them back in the form the file uses.

### Word wrap

Built in phase 6 and calibrated in the test game.

- **When it runs:** at `repack`. Translators (and the AI step) write plain sentences, and vnt breaks them at
  spaces so every row fits the message window. Line breaks a translator writes are kept, placeholders take
  no space and are never split, and a word wider than a whole line is split.
- **Modes** (the `wrap` section of `project.json`):
  - `fixed`: width in columns, with full-width characters counting 2.
  - `proportional`: width in pixels, measured with a font file at a size plus the game's letter spacing.
  - `off`.
- **Fonts:** our own readers for TrueType/OpenType (`cmap`, `hmtx`). Engines can add their own formats;
  KiriKiri reads pre-rendered `.tft` fonts, which games map with `Font.mapPrerenderedFont`.
- **Detected at `vnt init`** (KiriKiri):
  - **From `Config.tjs`:** the message layer's width minus margins and the characters kept free at the
    right, plus font size, letter spacing and how many lines fit.
  - **The font,** copied into the project's `fonts/` folder. In order of preference:
    1. the pre-rendered font mapped for the game's message face
    2. the font file registered for that face (KAGEX's `embfontlist.tjs`)
    3. the first font file in the game
  - **Encrypted games:** when the archives can't be read, `unpack --from-folder` runs detection on the
    extracted files instead.
- **Calibration:** many games lay out their window in other files, so the detected width is a starting point.
  1. `vnt repack --wrap-test` replaces the first lines of the first script. Line 1 is a 100-character ruler
     the game breaks wherever its window ends; line 2 is a sample wrapped with the current settings.
  2. The command prints how to turn the ruler's count into a width.
  3. Apply it with `vnt config wrap-width <n>`; `vnt config wrap auto` detects again.
  4. The sample is cut to `maxLines` rows. When lines can shrink, a third line shows one drawn smaller.
- **Lines too long for the window** (`minScale`):
  - **Why:** games may not start a new page when a message needs more rows than the window shows. The second
    test game draws the extra rows over its buttons.
  - **Shrinking:** `repack` draws such lines smaller, at the largest size from 95% down to `minScale` (5% steps)
    at which they fit. The script format writes the size code:
    - **`.scn`:** `%90;…%;`
    - **`.ks`:** `[font size=31]…[font size=default]`, in pixels, rounded down (here 90% of 35 px)
  - **Defaults:** detection sets `minScale` to 80 for fonts drawn at any size, and to 100 (never shrink) for
    pre-rendered `.tft` fonts, whose sizes are fixed. `vnt config wrap-min-scale <n>` changes it.
- **Overflow warnings:** `vnt validate` reports translations that need more rows than `maxLines` even at
  `minScale`, and counts the lines it will draw smaller.
- **Not wrapped by default:** choices and names (`kinds: ["dialogue"]`).

## AI translation (planned)

Built in phase 7. Only the parts listed under "Prepared now" are built earlier. The detailed plan
(decisions, prompts, batching, refusals, cost, milestones) is in
[PHASE-7-AI-TRANSLATION.md](PHASE-7-AI-TRANSLATION.md).

### Prepared now (phases 1–6)

- `Status` and `Origin` on every text unit, and `formatVersion` in translation files.
- Units keep their label and order, so lines can be grouped by scene.
- `glossary.json` has a place in the project folder. The golden prompt (`prompt.md`) replaces the `style.md`
  planned earlier.
- CLI commands are `async` from the start, so network calls fit in later.
- `validate` already checks placeholders, so AI output gets the same checks as human output.

### In short

- **One translator with rich context:**
  - **The model gets:** whole scenes plus the lines before them, the project's golden prompt (`prompt.md`,
    editable), characters and story (from VNDB or written by hand), translated names and glossary terms.
  - **Later roles:** a reader and a reviewer are planned after phase 7.
- **Providers:**
  - **Anthropic** (Claude) and **OpenAI** (GPT), called with our own HTTP code (decided).
  - **Local models:** any OpenAI-compatible server on your machine (Ollama, LM Studio, llama.cpp, …), with
    allowances for small context windows, missing JSON-schema support and thinking text.
- **Choosing a model:** there's no default, and vnt keeps no model list.
  - **The lists:** `vnt config model` asks for the provider, then shows that provider's own model list, fetched
    with your key.
  - **A local model:** the list comes from the server at the URL you give.
  - **Prices:** only these are built in, as a small dated table, because the APIs don't report them.
- **The golden prompt:**
  - **Yours to edit:** tone, honorifics (the template keeps them, as in `Haru-san`) and character voices.
  - **Added by vnt, not editable:** its rules (placeholders, length budget, output format), so edits can't
    break parsing.
- **VNDB:** `vnt context` fetches the game's characters (Japanese and romanized names, gender, roles) and
  synopsis, and fills name readings into `names.json`.
- **Safety:**
  - **Which lines:** only empty lines are filled, and they're marked `machine`.
  - **Cost:** results are saved per batch and cached, `--estimate` and `maxCost` limit spending, and refusals
    are marked and listed.
  - **Keys:**
    - **Entering one:** `vnt config api-key <provider>`, or `vnt config model` when needed, asks for the key
      without echoing it.
    - **Storage:** it's saved in `%LOCALAPPDATA%\vnt\keys.json`, encrypted for your Windows account.
    - **Overrides:** environment variables (`ANTHROPIC_API_KEY`, `OPENAI_API_KEY`) win.
    - **Never in project files.**
- **Still open:** the local server and model to test with.

## Phases

| # | Phase | Done when |
|---|---|---|
| 0 | **Scaffolding:** .NET 10 solution, our own argument parser, MSTest, single-file publish, git, this plan | `vnt.exe --help` runs on a PC without .NET |
| 1 | **Core** *(done)*: data models (including `Status` / `Origin`), engine interfaces and registry, workspace and active project (`init`, `projects`, `use`, `open`, `config`), `project.json`, JSON export/import, the generic unpack/repack/install pipeline, async commands, a fake test engine | The full pipeline runs end to end on the fake engine, with no paths typed after `init` |
| 2 | **XP3 + checking your game** *(done)*: reader, writer, descrambler, encoding detection, `inspect`, `unpack --from-folder` | We know whether your game is encrypted and whether it uses `.ks` or `.scn`, **and** it loads our patch (with `version.dll` if needed) |
| 3 | **`.ks` scripts** *(done)*: lexer, message grouping, extraction and reinsertion; UI text in `.tjs` came with [UI-TEXT-AND-IMAGES.md](UI-TEXT-AND-IMAGES.md) | Every script parses, and putting back untranslated text gives identical files |
| 4 | **Repack + install on the real game** *(done in phase 5)*: the generic `repack` / `install` / `uninstall` logic exists since phase 1 and the XP3 writer comes in phase 2, so this phase is the first real-game run (and `version.dll` handling if needed) | A test line shows up in the running game |
| 5 | **`.scn` scenarios** *(done)*: PSB reader/writer, compressed wrapper, extraction and reinsertion | Reading then writing every `.scn` gives an identical value tree (byte-for-byte copies aren't practical, see above), and a test line shows up in the game |
| 6 | **Polish** *(done)*: `status`, `validate`, `names.json`, `glossary.json`, word wrap, merging when unpacking again, docs | Usable for a real translation |
| 7 | **AI translation:** `Vnt.Translation` with one translator given rich context: golden prompt, VNDB characters and story (`vnt context`), names, glossary. Anthropic, OpenAI and local OpenAI-compatible providers, scene batching, checks, cache, `--estimate`, `--batch` | `vnt translate` fills a test script with a Claude, a GPT and a local model, placeholders survive, a re-run skips finished lines, refusals are reported, and `vnt context` gets both test games' characters right |
| 8 | **Shiina Rio engine** *(done)*: `Vnt.ShiinaRio` with WARC archives and archive-replacing patches. Part 1: `.TXT` story scripts; part 2: choices in `SRC_MAIN.SCN`. See [PHASE-8-SHIINA-RIO.md](PHASE-8-SHIINA-RIO.md) | The fifth test game shows translated lines, names and choices in English, and `vnt uninstall` restores its archives |
| 10 | **SystemNNN engine** *(scripts, music titles and interface pictures built and checked in the game)*: `Vnt.SystemNNN` with `.spt` scripts, `.fxf` settings and `.gtb`/`.gpk` pictures, and patches that replace loose files. See [PHASE-10-SYSTEMNNN.md](PHASE-10-SYSTEMNNN.md) | MinDeaD BlooD shows translated lines, names, choices and interface in English, and `vnt uninstall` restores its files |
| Later | Per-game decryption and patch encryption ([Unsupported encryption](#unsupported-encryption-later)), our own `version.dll` replacement, CSV/PO export, UI text in `.csv` tables, `.tlg` pictures, more engines | |

Phase 5 swaps with phase 3 if `inspect` shows the game only uses `.scn` files.

## Risks

1. **Extracting from encrypted archives.** Many commercial games use per-game encryption. Fallback: files
   extracted by GARbro / KrkrExtract, or the `version.dll` dump mode; reverse-engineering the scheme
   later (see [Unsupported encryption](#unsupported-encryption-later)).
2. **Hashed file names** in newer XP3 archives. Same fallback.
3. **`version.dll` may not work for some games** (the "psb" storage type, unusual launchers). Neither test game
   needs it:
   - **First game:** loads our unencrypted patch directly (phase 2).
   - **Second game:** encrypted, it loads the patch vnt encrypts with an extracted original's key stream
     ([nikuniku.md](games/nikuniku.md)).
4. **Files a patch can't replace.** In KiriKiri, files at the root of data.xp3 are found before any patch.
   `unpack` and `inspect` handle this. `repack` doesn't yet refuse translations of such files; that check comes
   with the `.ks` format (phase 3), since the test game's two root files hold no dialogue.
5. **Game-specific macros** for speakers and choices. Handled by game profiles instead of code changes.
6. **PSB writer fidelity.** Resolved in phase 5: every real file round-trips to an identical value tree, and
   the game loads our rewritten scenarios. The original risk note: the identical-file round trip test
   is the safety net.
7. **`.scn` text is matched by position,** so translations stay one-to-one with the original lines.
8. **English layout:** word wrap is solved for the default font (phase 6). Still open:
   - Games that let players choose fonts: the test game offers eight bitmap fonts with different widths,
     and wrapping follows the default one. A future option could wrap for the widest of them.
   - Choice and name boxes that are too small for English.
9. **AI consistency** (names, tone, recurring terms). Handled by `names.json`, `glossary.json`, the golden
   prompt (`prompt.md`), VNDB characters, scene-sized batches and the `reviewed` status.
10. **AI cost on large games.** Handled by `--estimate`, prompt caching, the response cache, batch APIs and
   reusing identical lines.
11. **AI refusals on mature content.** Lines are marked and listed instead of stopping the run.
12. **AI API changes.** Models and parameters live in config, and provider code is kept in one project.

## Build and distribution

- Publish: `dotnet publish src/Vnt.Cli -c Release -r win-x64` with `SelfContained`, `PublishSingleFile`,
  `PublishTrimmed` and `EnableCompressionInSingleFile` set in the project file. They only apply when a
  runtime is given, so normal builds stay fast.
- Output: `artifacts/publish/Vnt.Cli/release_win-x64/vnt.exe` and nothing else (debug symbols are embedded),
  about 12 MB as of phase 1 and 13.5 MB as of version 0.6.0.
- Checked for version 0.6.0 (2026-11-27): the published exe, copied alone into an empty folder and run with .NET
  hidden (no `dotnet` on `PATH`, `DOTNET_ROOT` pointing nowhere), loaded no file from a .NET install. Trimming
  broke nothing: it went from `init` to `repack` on four test games (`.scn`, `.ks`, cxdec with `--decrypt`, and
  Shiina Rio), and each patch was built.
- JSON code is generated at compile time (`JsonSerializerContext`), because reflection-based JSON is
  disabled in trimmed builds.
- Releases: pushing a tag such as `v0.6.0` runs `.github/workflows/release.yml` on a Windows runner.
  - **Steps:** it checks the tag against `<Version>` in `Directory.Build.props` (and stops if they differ), publishes
    `vnt.exe` with `ContinuousIntegrationBuild`, checks that `vnt --version` prints the version, and creates the
    GitHub release with `gh`.
  - **Contents:** `vnt-<version>-win-x64.zip`, holding `vnt.exe`, `LICENSE` and `THIRD-PARTY-NOTICES.md` (GARbro's
    MIT license asks for its notice in every copy, so the exe doesn't ship alone), and the zip's SHA-256. About
    8.6 MB for 0.6.0.
  - **Notes:** a header on how to install, then the commit subjects since the previous release (GitHub's generated
    notes list pull requests, and commits go straight to `main`). A stable release counts from the previous stable
    one; a tag with a suffix (`v0.7.0-beta.1`) makes a pre-release and counts from any earlier tag.
  - **No tests:** the workflow doesn't run them; run them before tagging.
- A native (AOT) build can come later for a smaller, faster exe. It needs the Visual Studio C++ build tools.

## Development setup

```powershell
winget install Microsoft.DotNet.SDK.10
```

Then, from the repository root: `dotnet build`, `dotnet test`, and
`dotnet run --project src/Vnt.Cli -- --help`. Tests run on Microsoft.Testing.Platform (set in `global.json`).

## References

Documentation only. No code from these projects is linked into ours.

| Project | Language | License | Used for |
|---|---|---|---|
| [KirikiriTools](https://github.com/arcusmaximus/KirikiriTools) | C# / C++ | MIT | Xp3Pack format, descrambler, `version.dll` (used as-is by `install`) |
| [VNTranslationTools (VNTextPatch)](https://github.com/arcusmaximus/VNTranslationTools) | C# | MIT | `.ks` rules, `.scn` formatting codes, word wrap ideas |
| [GARbro](https://github.com/morkt/GARbro) | C# | MIT | XP3 reading, encryption schemes; Shiina Rio's WARC archives and `.S25` images. Its game database is the source of vnt's list of known Shiina Rio games (`THIRD-PARTY-NOTICES.md`) |
| [Niflheim](https://github.com/Yggdrasill-Moe/Niflheim) (`RioShiina`) | C / Python | None stated | Writing WARC archives, the fifth test game's scheme. **Do not copy code.** |
| [Shiina-Rio-TL-Tools](https://github.com/MishaIac/Shiina-Rio-TL-Tools) | C++ | None stated | How Shiina Rio English patches are delivered, `.TXT` samples. **Do not copy code.** |
| [scn-tool](https://github.com/storycraft/scn-tool) | Rust | MIT | `.scn` scenario layout |
| [emote-psb-rs](https://github.com/storycraft/emote-psb-rs) | Rust | MIT | PSB / MDF format |
| [xp3-rs](https://github.com/storycraft/xp3-rs) | Rust | Apache-2.0 | XP3 format |
| [FreeMote](https://github.com/UlyssesWu/FreeMote) | C# | CC BY-NC-SA 4.0 | Reading only to understand PSB. **Do not copy code.** |

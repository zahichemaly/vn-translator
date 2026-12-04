# Tsukikage

A fourth KiriKiri game, and the first on KiriKiri Z. vnt read it without changes. Findings come from vnt's debug build
and the probe scripts on 2026-11-26; the game folder wasn't modified.

| | |
|---|---|
| Title | 月影のシミュラクル 解放の羽 |
| Location | The `path` of `tsukikage` in `tests/games.json`, in the repo's `games/` folder (git ignores it; game files are never committed) |
| Engine | KiriKiri Z (`tuki2.exe`) with KAGEX |
| Script system | Compiled `.txt.scn` scenarios (PSB v3) for the story, `.ks` / `.tjs` for the system and UI; most `.tjs` are compiled |
| Main difference from the other KiriKiri games | **179 of the 221 `.tjs` scripts are compiled TJS2 bytecode**, so few interface lines are offered |

## Files in the game folder

| File | Size | Notes |
|---|---|---|
| `tuki2.exe` | 4.5 MB | Game executable, plus `.sig` |
| `data.xp3` | 416 MB | Main archive: 1,109 files (scripts, interface pictures, fonts) |
| `evimage.xp3`, `fgimage.xp3` | 439 MB, 82 MB | CGs (303 files) and sprites (504) |
| `video.xp3`, `voice.xp3` | 163 MB, 485 MB | 12 movies, 3,986 voices |
| `plugin/` | | `KAGParserEx.dll`, `PackinOne.dll`, `extNagano.dll`, `extrans.dll`, `AlphaMovie.dll` and others |
| `tuki2_EN.exe`, `tukiPatch.dll`, `tuki2_EN.cf` | | **A fan patch** (2021) translating the first two endings; `readme.txt` is its readme. Its `.cf` saves into `save_EN`. |
| `コンプリート.txt.scn` | 58 KB | A loose scenario at the folder's root (2024), not part of the game's archives |
| `BootStrap.exe`, `ファイル破損チェックツール.*`, `Uninstall.exe` | | Launcher, file check tool, uninstaller |

`vnt inspect` names the engine from `tuki2.exe` and lists `tuki2_EN.exe` too.

## XP3 archives

- **Layout:** header version 2, a compressed index, `time` chunks and the `$$$` decoy entry, as in Beyond Clouds.
- **Not encrypted:** all 83 sampled files pass their checksums.
- **Root files a patch can't replace:** `AppConfig.tjs`, `currev.ini` and `startup.tjs` at the root of `data.xp3`.
- **No official patch:** our patch is `patch.xp3`.

## Scripts

| Kind | Where | Count | Format |
|---|---|---|---|
| Story scenarios | `data.xp3` → `scn/*.txt.scn` | 87 | PSB version 3, all with text; no data tables |
| `.ks` scripts | `data.xp3` | 31 | Shift-JIS; text only in 3: the help and config pages (`sysscn/brows_help.ks`, `brows_conf.ks`) and a replay test (`scenario/dummy_replay.ks`) |
| `.tjs` scripts | `data.xp3` | 221 | **179 compiled** (they start with `TJS2100`), among them `system/Initialize.tjs` and `startup.tjs`; 42 plain Shift-JIS |
| Interface pictures | `image/`, `sysscn/`, `system/`, `uipsd/` and others | 122 | PNG |
| Menu designs | `data.xp3` → `uipsd/*.pimg` | 12 | PSB holding the layers of each menu's design, 299 of them TLG5 pictures ([Menu pictures](#menu-pictures-pimg)) |

### Scenario text

From `scn_survey.py`, matching what vnt finds:

- **Totals:** 13,780 dialogue lines and 26 choices, about 346,000 characters. Scene titles are empty.
- **Text entries:** the v1 layout; 4,386 of them have the speech and search copies, as in Nikuniku.
- **Speakers:** 21, led by 誠一 (3,063 lines) and 零 (1,371). `display_name` is set on 389 lines.
- **Line breaks:** the `\n` escape, 4,908 of them, as in Nikuniku.
- **Ruby:** 47 readings (`[せいいち,1]誠一`); no other codes.

### Interface text

- **11 lines in 4 plain scripts:** `main/Config.tjs` (the title `吉里吉里`), `main/custom.tjs` (yes/no questions and
  window titles of the sprite viewer), `main/scnchart.tjs` and `main/scnchart_ui.tjs` (the scene chart).
- **The compiled scripts aren't read:** their strings are in the bytecode's constant area (UTF-16), so their interface
  text isn't offered. KiriKiri also loads a plain `.tjs` in place of a compiled one, so a patch could replace one, but
  vnt has no decompiler.

## How the game loads patches

- **`system/Initialize.tjs` is compiled,** so `vnt inspect` says it couldn't read it.
- **Its constants** hold `useArchiveIfExists`, `patch.xp3`, `patch` and `.xp3>`, the strings of the KAGEX loader the
  other games use (`patch.xp3`, then `patch2.xp3`, …). Another copy of the game on the PC carries fan patches named
  `patch2.xp3` and `patch3.xp3`. **The game loads our `patch.xp3`** ([In-game tests](#in-game-tests)).

## Message font and word wrap

- **`main/Config.tjs`:** `MessageDefaultFontFace = "源ノ角ゴシックB"`, `mw = 800-32`, 8 px margins, `marginRCh = 2`,
  `defaultFontSize = 26`: the same template as Nikuniku.
- **What the game draws with:** `main/custom.tjs` switches messages to a pre-rendered font, マティス, stored in
  `data.xp3` as `main/font1_26.tft` (a save file has `chDefaultFace = "マティス"`). It sets the face with `= list[0]`,
  the first entry of a font list, which vnt doesn't recognise, so vnt falls back to the `Config.tjs` font.
- **What vnt suggests:** 700 px with `SourceHanSansJP-Bold.otf` at 26 px, up to 4 lines, long lines drawn down to 80%.
  Both the font and the width are wrong.
- **Settings that work:** 765 px with `font1_26.tft` at 26 px, up to 3 lines, `minScale` 100.
  - **Width:** a digit is 17 px wide, and the `vnt repack --wrap-test` ruler showed 45 digits a row in the game
    (2026-12-04).
  - **Rows:** none of the game's 13,909 story messages needs more than 3 rows at 765 px in this font.
  - **In the game:** the line breaks of the Opus translation of `00_01`, which has 11 messages of 3 rows, were all
    right (2026-12-04).
  - **No shrinking:** a pre-rendered font exists at one size only.
- **Characters the `.tft` lacks are still drawn:** `font1_26.tft` (2,548 glyphs) has all of ASCII but no em dash (—),
  en dash or accented letters. Opus's em dashes in `00_01` showed correctly in the game (2026-12-04), so KiriKiri draws
  a character missing from a pre-rendered font with another font. vnt's word wrap counts such a character as wide as
  "?" (17 px); a full-width dash would be 26 px.

## Interface pictures

- **421 offered:** 122 PNG files and the 299 layers of the menus (2026-12-04; 122 before vnt read `.pimg` files).
- **The PNG files:** 88 of them are in `image/`. Most of those have no text: effect masks, cinema bars, explosions,
  icons, the character art of the title screen. The birthday cards (`image/sys/birth*.png`) are already in English.
- **With Japanese in `image/` (19):**
  - **`sysmessage_*.png`:** the pop-ups for the six "promises" (`炎の約束` and the others), the 100% reward and the
    bonus scenario. Flat teal box `#00A8C1`, navy `#003F7A` text with a white edge.
  - **`img_003/08_03.png` to `08_11.png`:** date cards, `#0D0056` serif with a white glow, on transparency.
  - **`menseki01.png`:** the notice shown at start-up (`main/custom.ks`, `[ev file=menseki01]`).
  - **`sys/svmode_copyright.png`:** a note at the top right of the replay mode, over transparency.
- **The title logo** (`titllogo.png`, `月影のシミュラクル 解放の羽`) and the brand logo are drawn artwork.
- **The promise names are also text** in `main/default.tjs` and `scenario/get_item.ks` (`[seladd text="炎の約束" …]`).
  vnt doesn't offer either file for translation, so those menus stay Japanese.
- **Redrawn in English (2026-12-04):** the 19 pictures above, at their sizes, with Windows fonts (Arial Rounded MT
  Bold, Century Schoolbook, Century). Not checked in the game yet.
- **The title logo in English (2026-12-04):** "Tsukikage no Simulacre", subtitle "Wings of Liberation", in Adobe
  Garamond Pro Bold Italic. Not checked in the game yet.
  - **Four versions:** `image/titllogo.png` (1280×720, on white), and in `title.pimg` `title/ロゴ` (the title
    alone), `title/解放の羽` (with the subtitle and a butterfly) and `title/クリア後` (after clearing: a blue
    butterfly at the top left, no butterfly by the subtitle). `titllogo.png` is `解放の羽` 1.834 times larger.
  - **The original's look:** near-black ink turning navy at the bottom, white dry-brush scratches mostly near the
    top, a white glow (about 2 px solid, fading over 7), a thin line through the title, and a spider web over the
    first letter.
  - **Changed:** the line runs along the baseline, not through the middle: through English lowercase it hurt
    reading. The butterflies are copied from the originals; where `羽` hid the subtitle butterfly's body, a body is
    drawn.
- **The title buttons in English (2026-12-04):** `title/buttons/main` (New Game, Continue, Load, Flowchart, Settings,
  Extras, Quit) and `title/buttons/extra` (CG Mode, Sound Mode, Sprite Viewer, Replay Mode, Back), in Adobe Garamond
  Pro Bold at 28.5 px, every label at one size. Not checked in the game yet.
  - **Layout:** one label per row, 50 px apart, row centres at y 14, 64, 114 and so on, each centred across the
    layer. The English keeps those places, so the click areas still match.
  - **States:** the three states have the same lettering and differ only in colour: `off` black with a light grey
    `#D9D9D9` halo, `over` cyan `#00C0FF` with a slightly wider black halo, `on` white with a cyan halo. The halo is
    about 1 px solid, then fades over 3 px.
  - **Words:** `前回の続きから` (continue from the last play) is "Continue" and `続きから` (the load screen) is "Load".
    `立ち絵鑑賞モード` is "Sprite Viewer", as the menu items in `main/custom.tjs` call it.
- **The other menu layers in English (2026-12-04):** 35 layers, each at its size, redrawn over the old lettering. Not
  checked in the game yet.
  - **Which:** in `option`, the System and Shortcut tabs, the Tablet tab, the voice panels (`キャラ/0`–`7`) and the
    voice name grid (`キャラセット`, 3 states). The shortcut help's text (`shortcuthelp`, `ショートカット/文字`). In
    `saveload`, the help line, the Delete/Edit/Move/Copy buttons (4 states) and the Protect badges. The quick menu's
    tips (`ボタンの説明/tips`). In `flowchart`, Load Scenario (3 states). In `extra_stand`, the option buttons (3
    states), `chstate`, `chkeep` and `faceright`. In `extra`, the track names (`サウンドモード/曲名/A`).
  - **Style:** the menus' cyan labels are `#00C0FF` with a 2 px black outline and leader dots; their existing English
    ("Enter", "Shift+S", "SLOW") looks like Rockwell, so the new labels are Rockwell. Pills keep their colour and get
    Rockwell Bold or, where the menu's own letters are sans (the sprite viewer), Segoe UI Bold.
  - **Backgrounds:** the System tab is `#040404` at alpha `0x99`, the Shortcut and Tablet tabs black at `0x99`; the
    help text, track names and sprite labels are on transparency, so they are drawn again from scratch.
  - **Voice panels:** white names on a vertical gradient, painted over row by row from a clean column. The portraits'
    white glow reaches x 180, so the names keep to x 21–177 (Segoe UI Semibold, 19.25 px). The grid uses given
    names only, the panels full names in Western order.
  - **Found afterwards, done the same day:** the sprite viewer's name list (`extra_stand`, `名前/B/オフ` and `オン`)
    and the logo on the Replay mode banner (`extra`, `Replayモード/選択中のシーン/10`). No Japanese is left in
    `uipsd`.
  - **The name list:** given names, as the dialogue shows them (Seiichi, Rei, Kazuha, Miyu, Shinobu, Kanesada, Sae,
    Kurenai). Each bar fades out to the right but is even from top to bottom, so the rows under a name are copied
    from the bar's second row.
  - **The Replay banner:** the title layer `解放の羽` at 1.19 times its size, top left at (226, 58), over dark red
    clouds. The old logo's area (its alpha, grown 3 px) was filled from around it by averaging coarse to fine, then
    the English `解放の羽` layer was placed the same way.
  - **The banner fades the logo's glow:** the dark letters show fully, but the white glow shows at about
    (alpha/255)^4 of its alpha, so the red comes through and the white edge stays thin. The English logo gets the
    same fade (alpha x (alpha/255)^3 on its light pixels).

### Menu pictures (`.pimg`)

Every menu is drawn from a `.pimg` file in `uipsd/` of `data.xp3`: title, options, save/load, backlog, dialogs,
flowchart, extras. vnt offers each layer that has a picture as a PNG (2026-12-04).

- **The files:** 12 menus with 299 pictures: `backlog` 17, `dialog` 5, `extra` 80, `extra_stand` 24, `flowchart`
  32, `message` 5, `novel` 4, `option` 53, `quickmenu` 7, `saveload` 60, `shortcuthelp` 3, `title` 9. None is
  MDF-compressed.
- **Layout:** a PSB file. The root holds the canvas `width` and `height`, a `layers` list, and one key
  `<layer_id>.tlg` per picture, pointing at a resource.
  - **Each layer:** `layer_id`, `name`, `group_layer_id` (its group's id), `left`, `top`, `width`, `height`,
    `opacity`, `visible`, `type` 13, and sometimes `same_image` (the id of a layer with the same picture).
  - **Groups** are layers with `layer_type` 2. **Layers without a picture** (`layer_id` -1) hold text or button
    areas.
  - **The `.func` files** next to each `.pimg` name layers by their group path, such as `title/buttons/main/off`.
    vnt names the PNGs the same way.
- **Pictures:** all TLG5 with 4 channels, none in a TLG0 wrapper, no TLG6. 35,246 of their 35,280 colour planes
  are LZSS-compressed and 34 stored as they are (`pimg_survey.py kinds`). vnt's TLG5 decoder and encoder are its own
  (`Tlg/TlgCodec.cs`), written from the format, not ported; the encoder compresses every plane.
- **Resources start 4 bytes apart,** counted from the start of the data, with zero padding between them. vnt's PSB
  writer now does the same.
- **Names:** layer names repeat across groups (`オン`, `オフ`, `オンマウス`, `off`, `over`, `on`, numbers) but never
  within one group, so no name gets a layer number added.
- **The title menu** (`title.pimg`): the logo (`title/ロゴ`), two captions, and two button columns in three states,
  `title/buttons/main/{off,over,on}` (178×330, seven buttons) and `title/buttons/extra/{off,over,on}` (205×229).
- **Checked against an independent decoder:** `pimg_survey.py` (Python, written apart from vnt) decodes the same 299
  pictures to the same pixels.
- **Round trip:** writing a `.pimg` with nothing edited gives the same file. With one picture edited, every other
  resource keeps its bytes and the value tree is unchanged. Writing all 299 again keeps their pixels, at 2–3% more
  bytes.
- **In the patch:** an edited `.pimg` goes at the root of the patch (`title.pimg`), like the game's other files.

## Run with the debug vnt.exe (2026-11-26)

| Step | Result |
|---|---|
| `vnt init` | Word wrap detected: 700 px, `SourceHanSansJP-Bold.otf`, 26 px, 4 lines, down to 80% |
| `vnt inspect` | KiriKiri Z (`tuki2.exe`), not encrypted, 87 `.scn`, 31 `.ks`, 221 `.tjs` (13 of 40 sampled unreadable: compiled), our patch `patch.xp3` |
| `vnt unpack` | 461 files from 5 archives, **13,954 lines in 94 scripts**, 122 interface images |
| `vnt export` | 94 translation files, 21 speaker names |
| 3 dialogue lines, 1 interface line, 1 choice, 1 name and 1 picture translated; `import`, `validate`, `repack` | 0 errors. 87 scripts patched (the name is in all of them), 1 picture added, `build/patch.xp3` of 2.4 MB |

### Menu pictures (2026-12-04)

A project of its own, with the title menu's main buttons redrawn in English (`title/buttons/main/off`, `over`, `on`):

| Step | Result |
|---|---|
| `vnt unpack` | 421 interface images (122 PNG files, 299 menu layers) |
| `vnt export` | `translation/images/uipsd/title.pimg/title/buttons/main/off.png` and the others, under their groups |
| `vnt import` | 3 of 421 edited |
| `vnt repack` | A patch holding only `title.pimg` (366 KB) at its root, with the three new pictures and the other six as they were |

## In-game tests

### Test patch (2026-11-27)

`vnt repack --test` with the built-in cases, in `scn/00_01.txt.scn`, checked by the user after a new game:

- **The game loads `patch.xp3`:** the ruler and T1 to T5 showed in place of the opening lines.
- **T6 stopped the game:** a fatal error box, "Syntax error" at `start.ks` line 20, the `[sceneplay]` that plays the
  scenarios. T6 is `T6: Symbols: "quotes", it's 1,234.5; 50% & more! Really? (yes/no) a-b: end.`
- **The game's log says why:** `savedata/krkr.console.log` (in the game folder) has "Un-terminated string/regexp/octet
  literal" with the trace `applyInlineStringVariableExtract` (`Utils.tjs`) ← `getSpeechText` ← `checkLineVoice`
  (`MainWindow.tjs`). Before it plays a line without voice, KAGEX reads the line's speech copy (index 7 of a text), or
  its text when it has none, as a TJS string `@'…'`. `&…;` there becomes `${…}`, an expression, so a plain `&` with no
  `;` after it leaves the string unterminated. Nikuniku's readable `MainWindow.tjs` and `Utils.tjs` have the same code.
- **First fix, needed but not enough:** messages are drawn by KAGEX's text renderer (`main/custom.tjs` loads
  `rendermsgwin.tjs`), which reads `%` (font), `$` (a value), `&` (a picture), `#` (a colour), `\` (an escape) and `[`
  (ruby) as codes. KAGEX's own `TagTextConverter.tjs` writes these with a `\` before them, so `.scn` messages now do
  too (`ScnText.FromTranslation`). The game still stopped at T6, since T6's speech copy had the plain `&`.
- **Second fix:** speech copies hold `&` and `$` as `＆` and `＄` (`ScnText.ToSpeechText`), and a text without copies
  gets them when its English has one of these characters, so the game never evaluates the text itself. The search copy
  keeps the plain text. Choices and titles stay as written, since a game may draw them without the renderer. No
  scenario of Tsukikage, Nikuniku or Beyond Clouds has one of these characters outside a code, so untouched lines still
  give the original files.
- **After the second fix:** the user ran the test patch again and reported that it went fine, T6 included.

### Menu pictures in the game (2026-12-04)

The patch of [Menu pictures](#menu-pictures-2026-12-04), installed as `patch2.xp3` (the only patch in the folder),
with the title menu's main buttons redrawn in English in all three states:

- **The game loads the edited `title.pimg`** from the patch's root, and `patch2.xp3` without a `patch.xp3`.
- **All three states showed in English,** as the user checked: the buttons as drawn, under the mouse and clicked.
- **The rest of the title screen** looked as before. `vnt uninstall` removed the patch afterwards.

## Round-trip targets

- **PSB round trip:** all 87 `.scn` files read, write and read back to the same value tree. **Passing.**
- **Extraction:** 13,780 dialogue lines and 26 choices with unique IDs, 4,908 line breaks, no code outside a
  placeholder. **Passing.**
- **Untouched lines:** putting every line's Japanese back changes no scenario. **Passing.**
- **Whole pipeline:** a dialogue line and its speaker, an interface line, a choice and a picture end up in
  `patch.xp3`. **Passing.**
- **Menu pictures:** all 299 layers decode to the pixels of an independent decoder, and the 12 `.pimg` files write
  back unchanged, or with only the edited picture changed. **Passing.**
- **Menu pictures in the pipeline:** an edited layer ends up in a `.pimg` in the patch, with every other layer
  looking as before. **Passing.**

## How tests use it

Tests read its folder from the game map ([GAMES.md](../GAMES.md), `tests/games.json`) and are skipped when it isn't on
the PC: `TsukikageTests` (inspect, scenarios, compiled scripts, word wrap, menu pictures), and the whole pipeline in
`KiriKiriGameTests`, as for every KiriKiri game. The pipeline edits the first PNG file and the first menu layer.

## Not checked yet

- In the game: accented letters (é), which `font1_26.tft` also lacks.
- Whether the fan patch's `tukiPatch.dll` changes which archives `tuki2_EN.exe` loads.
- Interface text in the compiled `.tjs` scripts.
- A larger or smaller menu layer: vnt sets the layer's new `width` and `height`, but the `.func` files keep their
  button areas.

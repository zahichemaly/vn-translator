# Test games

The games vnt is tested on. Where each one is on the PC is set in one place only,
[tests/games.json](../tests/games.json): its `path`. The real-game tests read it there, and nothing else repeats
it. Game files are never committed: the repository's `games/` folder is ignored by git, and other games live
outside it.

## The games

| Game | Title | Engine | Notes |
|---|---|---|---|
| Beyond Clouds | ひこうき雲の向こう側 (FLAT, 2012) | KiriKiri 2, `.scn` scenarios | [beyond-clouds.md](games/beyond-clouds.md) |
| Nikuniku | 死に逝く君、館に芽吹く憎悪 (Bug System, 2016) | KiriKiri 2, `.scn`, cxdec archives (block hidden in the plugin) | [nikuniku.md](games/nikuniku.md) |
| Meiki | 冥契のルペルカリア (2021) | KiriKiri 2, `.ks` scenarios | [meiki.md](games/meiki.md) |
| Tsukikage | 月影のシミュラクル 解放の羽 | KiriKiri Z, `.scn` scenarios | [tsukikage.md](games/tsukikage.md) |
| SINCLIENT | SINCLIENT シンクライアント (Boost5, 2012) | KiriKiri 2, `.ks` in KAGEX line mode, cxdec archives | [sinclient.md](games/sinclient.md) |
| BLOODY RONDO | BLOODY†RONDO (3rdEye, 2011), 1.01b | Shiina Rio 2.48 | [bloody-rondo.md](games/bloody-rondo.md) |
| Libra | Libra of the Vampire Princess (Steam, English, X-rated patch) | Shiina Rio 2.50 | [libra.md](games/libra.md) |
| NUKITASHI | 抜きゲーみたいな島に住んでる貧乳はどうすりゃいいですか？ (Qruppo) | Shiina Rio 2.50 | [nukitashi.md](games/nukitashi.md) |
| MinDeaD BlooD | MinDeaD BlooD Complete Edition (Black Cyc, 2010) | SystemNNN, loose `.spt` scripts | [mindead-blood.md](games/mindead-blood.md) |

- **MinDeaD BlooD's folder** is a copy of the install, so in-game checks change the copy, never the install.
- **Encrypted games:** SINCLIENT's and Nikuniku's archives are encrypted with cxdec. `vnt unpack` works out
  SINCLIENT's keys from the game's own files, and takes Nikuniku's from GARbro's database, since its plugin hides
  them; the pipeline tests unpack both that way.
- **Extracted files:** no game folder holds any now. The tests of the `--from-folder` route decrypt the files they
  need into a temporary folder, as another tool would extract them. A game whose archives vnt can't read would get a
  `fromFolder` in `tests/games.json`; none needs one now.
- **Registered installs:** a Shiina Rio game reads its archives from the folder its registry key names
  (`InstPath`), wherever it's started from. BLOODY RONDO's and NUKITASHI's paths are those installs, so in-game
  checks go there.

## How tests use it

- **One entry per game** in `tests/games.json`:
  - **`id`:** the game's name in tests and projects.
  - **`title`** and **`engine`** (`kirikiri` or `shiinario`).
  - **`path`:** the game's folder, relative to the repository's root or absolute, with `%ProgramFiles(x86)%` and
    other Windows variables instead of a user name.
  - **`notes`:** its notes, `dev-docs/games/<id>.md`.
  - **`fromFolder`:** for an encrypted game, its extracted files.
- **Nothing to set:** no environment variables. A test whose game folder isn't on the PC is skipped (inconclusive).
- **The map is checked:** `GameMapTests` (no game needed) checks every entry has its notes, and that no note
  repeats a game's path.
- **Per engine:** `tests/Vnt.Cli.Tests/Games/KiriKiriGameTests.cs` and `ShiinaRioGameTests.cs` run the whole
  pipeline on every game of their engine: `init`, `unpack`, `export`, a translated dialogue line and speaker name, an
  interface line or a choice, an edited interface image, `import`, `validate`, `repack`, then the patch read back the
  way the game reads it.
- **Per game:** `tests/Vnt.KiriKiri.Tests/Games/` and `tests/Vnt.ShiinaRio.Tests/Games/` hold one class per game with
  what it taught: counts from independent probes, keys, encryption and formats.
- **A new game:** add its entry to `tests/games.json` and its row here; the per-engine tests run on it at once. Then
  write its notes in `games/` and its own test class (see the `new-game-bringup` skill).
- **A moved game:** change its `path` in `tests/games.json`, and nothing else.

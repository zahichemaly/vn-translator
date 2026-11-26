# Test games

The games vnt is tested on, and where they are on the development PC. The real-game tests read the same paths from
[tests/games.json](../tests/games.json), so that file and this table change together. Game files are never
committed: the repository's `games/` folder is ignored by git, and the other games live outside it.

## The map

Paths in the repository's `games/` folder are relative to its root. Other paths are absolute, with no user name:
`%ProgramFiles(x86)%` and other Windows variables are expanded.

| Game | Title | Engine | Folder | Notes |
|---|---|---|---|---|
| Beyond Clouds | ひこうき雲の向こう側 (FLAT, 2012) | KiriKiri 2, `.scn` scenarios | `games/vn-game1` | [beyond-clouds.md](games/beyond-clouds.md) |
| Nikuniku | 死に逝く君、館に芽吹く憎悪 (Bug System, 2016) | KiriKiri 2, `.scn`, encrypted archives | `games/vn-game2` | [nikuniku.md](games/nikuniku.md) |
| Meiki | 冥契のルペルカリア (2021) | KiriKiri 2, `.ks` scenarios | `games/vn-game3` | [meiki.md](games/meiki.md) |
| Tsukikage | 月影のシミュラクル 解放の羽 | KiriKiri Z, `.scn` scenarios | `games/vn-game4` | [tsukikage.md](games/tsukikage.md) |
| BLOODY RONDO | BLOODY†RONDO (3rdEye, 2011), 1.01b | Shiina Rio 2.48 | `D:\VNs\3rdEye\BLOODY RONDO` | [bloody-rondo.md](games/bloody-rondo.md) |
| Libra | Libra of the Vampire Princess (Steam, English, X-rated patch) | Shiina Rio 2.50 | `D:\VNs\Libra` | [libra.md](games/libra.md) |
| NUKITASHI | 抜きゲーみたいな島に住んでる貧乳はどうすりゃいいですか？ (Qruppo) | Shiina Rio 2.50 | `%ProgramFiles(x86)%\Qruppo\抜きゲーみたいな島に住んでる貧乳はどうすりゃいいですか？` | [nukitashi.md](games/nukitashi.md) |

- **Extracted files:** Nikuniku's archives are encrypted, so its tests and `vnt unpack --from-folder` read the
  originals another tool extracted into its `data` folder (`fromFolder` in `tests/games.json`).
- **Registered installs:** a Shiina Rio game reads its archives from the folder its registry key names
  (`InstPath`), wherever it's started from. BLOODY RONDO's and NUKITASHI's folders above are those installs, so
  in-game checks go there. An older copy of BLOODY RONDO in `games/vn-game5` isn't used.

## Other games on the PC

Not in the tests:

- **`D:\VNs\Nikuniku`, `D:\VNs\Rupekari`, `D:\VNs\TSUKIKAGE`:** other copies of Nikuniku, Meiki and Tsukikage. The
  last two hold fan patches (`patch.xp3`; `patch2.xp3`, `patch3.xp3` and `patch_EN`), so vnt would read them as the
  game's own archives.
- **`D:\VNs\Full Metal Daemon Muramasa`:** `.npk` archives, an engine vnt doesn't support.
- **`D:\VNs\M6830`:** EXTRAVAGANZA Complete Edition, not looked at.

## How tests use it

- **One entry per game** in `tests/games.json`: `id` (the name of its notes in `games/`), `title`, `engine`
  (`kirikiri` or `shiinario`), `path`, and `fromFolder` for an encrypted game.
- **Nothing to set:** no environment variables. A test whose game folder isn't on the PC is skipped (inconclusive).
- **Per engine:** `tests/Vnt.Cli.Tests/Games/KiriKiriGameTests.cs` and `ShiinaRioGameTests.cs` run the whole
  pipeline on every game of their engine: `init`, `unpack`, `export`, a translated dialogue line and speaker name, an
  interface line or a choice, an edited interface image, `import`, `validate`, `repack`, then the patch read back the
  way the game reads it.
- **Per game:** `tests/Vnt.KiriKiri.Tests/Games/` and `tests/Vnt.ShiinaRio.Tests/Games/` hold one class per game with
  what it taught: counts from independent probes, keys, encryption and formats.
- **A new game:** add its entry to `tests/games.json` and its row here; the per-engine tests run on it at once. Then
  write its notes in `games/` and its own test class (see the `new-game-bringup` skill).
- **Moved games:** change the path in both places.

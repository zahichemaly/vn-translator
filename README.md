<p align="center">
  <img src="icon.ico" alt="VNT icon" width="128" height="128">
</p>

<h1 align="center">VN Translator</h1>

<p align="center">
  Translate Japanese visual novels into English, in a desktop app or from the command line.
</p>

<p align="center">
  <a href="https://github.com/zahichemaly/vn-translator/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/zahichemaly/vn-translator?sort=semver"></a>
  <img alt="Platform: Windows" src="https://img.shields.io/badge/platform-Windows-0078D6">
  <a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-green"></a>
</p>

<p align="center">
  <a href="https://github.com/zahichemaly/vn-translator/releases/latest"><b>Download</b></a>
  &nbsp;·&nbsp;
  <a href="https://zahichemaly.github.io/vn-translator/getting-started.html"><b>Getting started</b></a>
  &nbsp;·&nbsp;
  <a href="https://zahichemaly.github.io/vn-translator/"><b>Documentation</b></a>
</p>

---

VNT extracts a game's text into JSON files, lets you translate them by hand or with an AI model, and builds the
translation into a patch the game loads. It comes as a desktop app and as the `vnt` command-line tool, which share
their projects.

## Features

- **Desktop app:** every step as a page, with editors for the lines, speaker names, glossary, translation brief and
  interface pictures, so no text editor is needed.
- **Three engines:** KiriKiri (KiriKiri 2 and KiriKiri Z, `.xp3` archives), Shiina Rio (`.WAR` archives) and
  SystemNNN (Black Cyc's engine, loose `.spt` scripts).
- **All the text a player sees:** the story and speaker names, choices, menus and message boxes, and interface
  pictures as PNG files to edit.
- **Translate your way:** fill in the JSON files in any text editor, or let `vnt translate` fill them with Claude,
  GPT or a model on your own machine, guided by the game's story and characters from VNDB.
- **Fits the window:** English is word-wrapped to the game's message window, from the game's own settings.
- **Encrypted games:** vnt works out the keys of cxdec KiriKiri games and reads Shiina Rio's from the game's program.
- **Nothing lost:** `vnt install` keeps every game file it replaces, and `vnt uninstall` puts them back.
- **Nothing to install:** both programs carry their own copy of .NET.

## Quick start

Download the zip from the [latest release](https://github.com/zahichemaly/vn-translator/releases/latest) and unzip it
into a folder such as `C:\Tools\vnt`. Open `app\vnt-app.exe` for the desktop app, or run:

```powershell
vnt init "D:\Games\SomeVN"   # create a project for the game
vnt unpack                   # extract the game's text
vnt export                   # write the files to translate
vnt translate                # optional: fill them with an AI model, or edit the JSON files yourself
vnt import                   # read the translations back
vnt repack                   # build the patch
vnt install                  # put the patch into the game
```

[Getting started](https://zahichemaly.github.io/vn-translator/getting-started.html) walks through each step, and the
[documentation](https://zahichemaly.github.io/vn-translator/) covers every command, encrypted games and
troubleshooting. It's built from the [docs/](docs/index.md) folder.

## Building from source

Requires the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`). From the repository root:

```powershell
dotnet build                                       # build everything
dotnet test                                        # run the tests
dotnet run --project src/Vnt.Cli -- --help         # run vnt from source
dotnet publish src/Vnt.Cli -c Release -r win-x64   # publish vnt.exe
dotnet publish src/Vnt.App -c Release              # publish the desktop app
```

- **Published exe:** one self-contained file of about 14 MB in `artifacts/publish/Vnt.Cli/release_win-x64/`. It
  carries a trimmed, compressed copy of the .NET runtime, so it runs on a PC without .NET.
- **Published app:** a self-contained folder of about 83 MB in `artifacts/publish/Vnt.App/release_win-x64/`, which
  ships as `app\` next to `vnt.exe`.
- **Real-game tests** run on the games listed in `tests/games.json` and skip any that aren't on the PC.
- **Standard library only:** `vnt.exe` and the libraries use no NuGet packages. The app uses the Windows App SDK
  (WinUI 3), and nothing else. MSTest is used in tests only.

| Folder | What's in it |
|---|---|
| `src/Vnt.Core` | The engine-agnostic pipeline: unpack, export, import, repack and install, word wrap, images |
| `src/Vnt.KiriKiri` | KiriKiri: XP3 archives, `.scn` and `.ks` scripts, cxdec decryption |
| `src/Vnt.ShiinaRio` | Shiina Rio: WARC archives, `.TXT` and `.SCN` scripts, `.S25` pictures |
| `src/Vnt.SystemNNN` | SystemNNN: `.spt` scripts and `.fxf` settings, as loose files |
| `src/Vnt.Translation` | AI translation: Anthropic, OpenAI and local servers, VNDB |
| `src/Vnt.Workflows` | What each command does, shared by `vnt.exe` and the app |
| `src/Vnt.Cli` | The `vnt` commands |
| `src/Vnt.App` | The desktop app, `vnt-app.exe` (WinUI 3) |
| `tests/` | MSTest projects |
| `docs/` | The documentation site |
| `dev-docs/` | The [plan](dev-docs/PLAN.md) and its status, and notes on each test game |

## Releasing

Set `<Version>` in `Directory.Build.props`, which `vnt.exe` and the app share, commit it, then push a tag of the
same version:

```powershell
git tag v0.7.0
git push origin v0.7.0
```

The [release workflow](.github/workflows/release.yml) publishes `vnt.exe` and the app, checks that both start, and
creates the GitHub release, with a zip of the exe, the app in `app\`, the license and the third-party notices. It
doesn't run the tests, so run them first. A tag with a suffix, such as `v0.8.0-beta.1`, makes a pre-release. Run the
workflow by hand (Actions > Release > Run workflow) to rehearse a release without making one.

## License

MIT; see [LICENSE](LICENSE). The cxdec decryption is ported from [GARbro](https://github.com/morkt/GARbro), and data
from GARbro's game database is built in. The app carries the Windows App SDK under Microsoft's license terms. See
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

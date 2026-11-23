# VN Translator

`vnt` is a command-line tool for translating Japanese visual novels into English. It unpacks a game's
dialogue, exports it to JSON files for translation, and repacks the translated text into a patch that
is installed into the game. The first supported engine is KiriKiri.

**Status:** KiriKiri games whose story is in compiled `.scn` scenarios can be translated end to end, tested
in a real game:
- lines and speaker names are extracted to JSON (from encrypted games too, using files extracted by another
  tool with `vnt unpack --from-folder`)
- translations are checked and wrapped to the game's message window
- everything is repacked into a patch the game loads (for encrypted games, encrypted to match, so no extra DLL
  is needed)

Story text in KAG `.ks` scripts is read too. AI translation is being built: `vnt translate`, the model choice,
API keys and the golden prompt are in, and the Claude, GPT and local-model providers come next. See
[dev-docs/PLAN.md](dev-docs/PLAN.md) for the full plan.

## Using vnt

`vnt.exe` is a single self-contained file; nothing needs to be installed. Choose the game folder once,
then every command works on that project:

```powershell
vnt init "D:\Games\SomeVN"
vnt unpack
vnt export
vnt import
vnt validate
vnt repack
vnt install
```

Translate between `export` and `import`: one JSON file per script in the project's `translation/` folder,
plus `names.json` for speaker names. `vnt status` shows progress.

Word wrap is detected when the project is created. Check it once in the game:
1. Run `vnt repack --wrap-test`, then `vnt install`, and start a new game.
2. Set the width you measured with `vnt config wrap-width <n>`.

Run `vnt --help` for all commands and `vnt help <command>` for details.

## Development

Requires the .NET 10 SDK:

```powershell
winget install Microsoft.DotNet.SDK.10
```

Build, test and run from the repository root:

```powershell
dotnet build
```

```powershell
dotnet test
```

```powershell
dotnet run --project src/Vnt.Cli -- --help
```

Publish the single-file `vnt.exe` to `artifacts/publish/Vnt.Cli/release_win-x64/`:

```powershell
dotnet publish src/Vnt.Cli -c Release -r win-x64
```

The shipped program uses only the .NET standard library. MSTest is used for tests only.

For AI coding agents:
- **`CLAUDE.md`:** the project's rules, commands and known pitfalls.
- **`.claude/skills/`:** step-by-step procedures, such as bringing up a new game and handling encrypted games.

## Documentation

- [docs/index.md](docs/index.md): the user documentation, also published as a GitHub Pages site from `docs/`:
  getting started, every command, translation files, word wrap, encrypted games, troubleshooting
- [dev-docs/JOURNEY.md](dev-docs/JOURNEY.md): translating a game from start to finish, step by step
- [dev-docs/PLAN.md](dev-docs/PLAN.md): decisions, architecture, phases and risks
- [dev-docs/TEST-GAME1.md](dev-docs/TEST-GAME1.md): the game used for testing and what was found in it
- [dev-docs/TEST-GAME2.md](dev-docs/TEST-GAME2.md): a second test game, with encrypted archives
- [dev-docs/TEST-GAME3.md](dev-docs/TEST-GAME3.md): a third test game, whose story is in `.ks` scripts
- [dev-docs/PHASE-7-AI-TRANSLATION.md](dev-docs/PHASE-7-AI-TRANSLATION.md): the plan for AI translation

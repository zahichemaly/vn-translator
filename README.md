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

Story text in KAG `.ks` scripts is read too. `vnt translate` fills empty lines with Claude, GPT or a local model,
with the game's story and characters from VNDB; it hasn't been tried in a real game yet. See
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

The Windows frontend is `src/Vnt.Application` (`vnt-app.exe`), using WinUI 3. The CLI remains `vnt.exe`.
The desktop builds and publishes, and local step-5 checks cover navigation, editing, conflicts, and a real-game sample.
It is a development build; clean-machine deployment and live-provider verification remain outstanding.
See [Windows application](docs/windows-app.md) and [implementation handoff](dev-docs/WINUI-APPLICATION.md).
Microsoft's official WinUI skills are installed in `.claude/skills`.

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

The CLI and backend use only the .NET standard library. The Windows frontend additionally uses Microsoft's Windows App SDK
and CommunityToolkit.Mvvm; its WinUI analyzer is development-only. MSTest is used for tests only.

For AI coding agents:
- **`CLAUDE.md`:** the project's rules, commands and known pitfalls.
- **`.claude/skills/`:** step-by-step procedures, such as bringing up a new game and handling encrypted games.

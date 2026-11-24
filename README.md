# VN Translator

`vnt` is a command-line tool for translating Japanese visual novels into English. It unpacks a game's
dialogue, exports it to JSON files for translation, and repacks the translated text into a patch that
is installed into the game. It supports KiriKiri and Shiina Rio games.

**Status:** KiriKiri games whose story is in compiled `.scn` scenarios can be translated end to end, tested
in a real game:
- lines and speaker names are extracted to JSON (from encrypted games too, using files extracted by another
  tool with `vnt unpack --from-folder`)
- translations are checked and wrapped to the game's message window
- everything is repacked into a patch the game loads (for encrypted games, encrypted to match, so no extra DLL
  is needed)

Shiina Rio games (`.WAR` archives) can be translated end to end too, tested in a real game:
- **Getting the text:** the engine encrypts the story's `.TXT` scripts with each game's own keys. `vnt unpack`
  finds them in the game's program and decrypts the scripts itself; files extracted by GARbro still work, through
  `vnt unpack --from-folder`.
- **Engine 2.49 and later:** these add steps whose data isn't in the game's program. vnt carries it for the games
  GARbro's database knows (see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)), so their scripts unpack and
  their patches work too (tested in a 2.50 game).
- **The patch:** a copy of each script archive with the translations in it. `vnt install` keeps each original as
  `.BAK`.
- **Not yet:** the choices.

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

The shipped program uses only the .NET standard library. MSTest is used for tests only. Data from GARbro's game
database is built in; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

For AI coding agents:
- **`CLAUDE.md`:** the project's rules, commands and known pitfalls.
- **`.claude/skills/`:** step-by-step procedures, such as bringing up a new game and handling encrypted games.

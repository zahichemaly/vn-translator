# VN Translator

`vnt` is a command-line tool for translating Japanese visual novels into English. It unpacks a game's
dialogue, exports it to JSON files for translation, and repacks the translated text into a patch that
is installed into the game. It supports KiriKiri and Shiina Rio games.

<p align="center"><img src="icon.ico" alt="VNT icon" width="128" height="128"></p>

## Documentation

The official documentation can be found **[here](https://zahichemaly.github.io/vn-translator/)**:
getting started, every command, encrypted games and troubleshooting. It's built from the [docs/](docs/index.md)
folder.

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

Publish `vnt.exe` to `artifacts/publish/Vnt.Cli/release_win-x64/`:

```powershell
dotnet publish src/Vnt.Cli -c Release -r win-x64
```

The result is one file of about 14 MB that runs on a PC without .NET installed. It carries its own trimmed and
compressed copy of the .NET runtime (the settings are in `src/Vnt.Cli/Vnt.Cli.csproj`), so it can be shared on its
own.

The shipped program uses only the .NET standard library. MSTest is used for tests only. Data from GARbro's game
database is built in; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The plan and its status are in
[dev-docs/PLAN.md](dev-docs/PLAN.md).

## License

MIT; see [LICENSE](LICENSE).

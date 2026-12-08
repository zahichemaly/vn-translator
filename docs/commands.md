---
title: Commands
nav_order: 4
has_children: true
has_toc: false
---

# Commands

Every command, grouped by the stage you use it in. Each one has its own page with its options and an example.

```
vnt [--project <name>] <command> [arguments] [options]
```

## Set up

- **[init](commands/init.md)**

  Creates a project for a game and makes it the active project.
- **[inspect](commands/inspect.md)**

  Checks the game's archives, encryption and script types.
{: .vnt-cards .vnt-links .vnt-commands }

## Get the text

- **[unpack](commands/unpack.md)**

  Extracts the game's scripts and interface pictures, and reads their text.
- **[export](commands/export.md)**

  Writes the files to translate.
{: .vnt-cards .vnt-links .vnt-commands }

## Translate

- **[context](commands/context.md)**

  Gets the game's story and characters from VNDB, for the AI model.
- **[translate](commands/translate.md)**

  Fills empty lines with an AI model: Claude, GPT or a local model.
- **[import](commands/import.md)**

  Reads the translations back into the project.
- **[status](commands/status.md)**

  Shows translation progress per script.
- **[validate](commands/validate.md)**

  Checks the translations for problems.
{: .vnt-cards .vnt-links .vnt-commands }

## Build and install

- **[repack](commands/repack.md)**

  Builds the patch from the translations and edited pictures.
- **[install, uninstall](commands/install.md)**

  Puts the patch into the game folder, or takes it out.
{: .vnt-cards .vnt-links .vnt-commands }

## Projects and settings

- **[projects, use, open, delete](commands/projects.md)**

  Lists projects, switches the active one, opens its folder, deletes one.
- **[app](commands/app.md)**

  Opens the desktop app on the active project.
- **[config](commands/config.md)**

  Changes a setting: game folder, projects folder, word wrap.
{: .vnt-cards .vnt-links .vnt-commands }

## Options for every command

| Option | Meaning |
|---|---|
| `--project <name>` | Run on this project instead of the active one, without switching. It may come before or after the command |
| `-h`, `--help` | Show help for the command instead of running it |

## Help

- **`vnt --help`:** lists every command.
- **`vnt help <command>`** or **`vnt <command> --help`:** describes one command, its arguments and options.
- **`vnt --version`:** prints the version.
- **Typos:** an unknown command gets a suggestion of the closest one.

## How options are written

- `--name value` and `--name=value` both work.
- Flags such as `--all` take no value.
- Everything after `--` is read as arguments, not options.
- Paths with spaces need quotes: `vnt init "D:\Games\Some VN"`.

## What every command prints first

Commands that work on a project start by naming it, so it's always clear what will change:

```
Project: SomeVN
```

## Exit codes

For scripts that run vnt:

| Code | Meaning |
|---|---|
| 0 | Success |
| 1 | The command failed, or `validate` found errors |
| 2 | The command line was invalid |
| 130 | Stopped with Ctrl+C |

Error messages start with `error:` and warnings with `warning:`, on standard error. The problems that
`vnt validate` lists use the same prefixes but go to standard output, as its report.

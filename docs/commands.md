---
title: Commands
nav_order: 3
has_children: true
has_toc: false
---

# Commands

```
vnt [--project <name>] <command> [arguments] [options]
```

## In the order you use them

| Command | What it does |
|---|---|
| [init](commands/init.md) | Creates a project for a game and makes it the active project |
| [inspect](commands/inspect.md) | Checks the game's archives, encryption and script types |
| [unpack](commands/unpack.md) | Extracts the game's scripts and reads their text |
| [export](commands/export.md) | Writes the files to translate |
| [translate](commands/translate.md) | Fills empty lines with an AI model (providers coming next) |
| [import](commands/import.md) | Reads the translations back into the project |
| [status](commands/status.md) | Shows translation progress per script |
| [validate](commands/validate.md) | Checks the translations for problems |
| [repack](commands/repack.md) | Builds the patch from the translations |
| [install, uninstall](commands/install.md) | Puts the patch into the game folder, or takes it out |

## Managing projects and settings

| Command | What it does |
|---|---|
| [projects, use, open](commands/projects.md) | Lists projects, switches the active one, opens its folder |
| [config](commands/config.md) | Changes a setting: game folder, projects folder, word wrap |

`vnt translate` is new: the command, the model choice and API keys are in, and translating with Claude, GPT and
local models arrives in the next updates.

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

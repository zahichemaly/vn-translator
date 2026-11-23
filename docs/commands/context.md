---
title: context
parent: Commands
nav_order: 5
---

# vnt context

Gets the game's story and characters from [VNDB](https://vndb.org), the visual novel database, so the AI model
knows who is speaking, their gender and how they relate. It also fills in speaker names.

```
vnt context search [<title>]
vnt context fetch <id> [--replace]
```

| Option | Meaning |
|---|---|
| `--replace` | With `fetch`: replace context files you already have |

## Find the game

```powershell
vnt context search "Summer Days"
```

```
Project: SomeVN
Searching VNDB for "Summer Days". Only the title is sent.
  1. v17  Summer Days (夏の日) - 2002, KID
  2. v2   Summer Nights - 2010
Number to fetch (Enter to skip): 1
```

- **Without a title,** it searches for the game folder's name.
- **In a terminal,** type the number to fetch that entry. In a script it only lists them; then use
  `vnt context fetch <id>`.
- **Nothing is picked for you:** you choose the entry, since titles can match several games.

## Fetch it

```powershell
vnt context fetch v17
```

```
Fetching v17 from VNDB. Only the ID is sent.
Wrote context/story.md and context/characters.md (24 characters) for Summer Days.
Read them once: VNDB is written by its users, and parts that give away the story are marked.
Filled 6 speaker names in names.json:
  春香 → Haruka (given name of Satou Haruka)
  …
12 names are still empty. Translate them with 'vnt translate --names', then review names.json.
```

It writes into the project's `context` folder:

| File | Contents |
|---|---|
| `story.md` | The title, release, developer and synopsis |
| `characters.md` | Each character: Japanese and romanized name, role, other names, gender, age and description |
| `vndb.json` | VNDB's answer as it came, for reference |

- **Spoilers** in descriptions are marked `(spoiler: …)`. They help the translator, so they're kept.
- **Edit the files freely.** They go into every request `vnt translate` sends. Fetching again asks before
  replacing them (or add `--replace`).
- **Not on VNDB?** Write `context/story.md` and `context/characters.md` by hand; they work the same.

## Speaker names

Empty names in `translation/names.json` are filled from the characters' romanized names when the speaker matches a
character's Japanese name, part of it (family or given name), or an alias. Names you already translated are never
changed. A speaker who could be more than one character is left empty for you. Run `vnt export` first, so
`names.json` exists.

Minor speakers (メイド, 謎の男) aren't on VNDB; `vnt translate --names` translates the rest.

## Privacy

Only the title you search for, or the ID you fetch, is sent to VNDB. VNDB's API needs no account or key.

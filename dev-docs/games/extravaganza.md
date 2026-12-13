# EXTRAVAGANZA

A SystemNNN game with a flowchart: the story is played as scenes on nine chart maps, and what a scene opens depends
on flags the scripts set. It was read on 2026-12-14 to work out its route conditions, with the probe
`.claude/skills/new-game-bringup/scripts/nnn_routes.py`. vnt was not run on it, and it is not a test game.

| | |
|---|---|
| Title | EXTRAVAGANZA ～蟲愛でる少女～ 2016Ver, Complete Edition |
| Location | Not in the game map: a player's install, with no vnt project |
| Engine | SystemNNN (`mushiEx_CE.exe`, and `mushiEx_CE_chs.exe` beside it) |
| Script system | 45 files in `spt\`, and the chart maps in `chart\chart1.fxf` to `chart9.fxf` |
| Patched | Another group's patch is installed: 17 `.spt`, the 8 charts of maps 1 to 8, 2 `init2\` and 2 `dwq\` files each have a `.bak` original beside them |

## The flowchart

- **Chart maps:** `chart\chartN.fxf`, every byte XORed with `0xFF` like the scripts. Each node is
  `@<slot> <variants> <x> <y> <next nodes…> <descriptions…> !<teaser>`, its title in `【】`.
- **Fields split on ASCII spaces only:** a title may hold full-width spaces. The patch writes its English titles in
  full-width letters with full-width spaces, which is the way to keep a translated title in one field.
- **Not read by vnt:** the chart titles and descriptions are text the player sees, and vnt doesn't offer them yet.
- **Every node starts open.** The scripts close and open nodes with `eraberu(<slot>, 0 or 1)`, count a variant as
  seen with `mita(<slot>, <variant>)` and set the current node with `genzaichi`.
- **Any seen, open node can be clicked:** `init2\chart.fxf` has `allClickOK 1`.
- **A replay restores the path:** clicking a node loads `sav\chartN\slotX.dat`, the variables saved when the node
  was played (all but 200 to 299), with the chart's open and closed states. So per-path flags come back with the
  node, and only the global ones carry across paths.
- **Global unlocks:** `sys.spt` runs between scenes and applies the global flags' `eraberu` on each pass. It opens
  map 9 (`[213]`) when `[215 コンプ・ＭＡＰＴＯＴＡＬ]` reaches 100. No script sets `[215]`: the engine fills it.
- **Size:** maps 1 to 8 hold 431 nodes and 515 variants; map 9 holds 27 nodes.

## Scripts

- **`next` (`55560006`) and `exit` (`5556000B`):** `next` returns from a scene's script to the `sys.spt` loop, and
  so to the chart. `exit` saves the global variables and leaves the game: it ends the story, even where the
  chart draws lines on from the node.
- **Variables:** 200 to 299 are global, kept in the system save across new games. 100 to 199 and 300 to 999 belong
  to a save and are zeroed at a new game. The `[7xx …を通過]` flags record that a path passed a node.
- **Choice records (`22220006`):** `[count][question, when flagged][options…][choice numbers][has question]`. The
  `case` after it counts from 1. Without the question flag the first symbol is option 1, as in `_exgame.spt`'s cat
  menu.
- **Dispatch by node:** a map's script tests the current node and calls that node's code. One script (`062.spt`)
  dispatches twice, so the probe follows only the node's own branch of the second dispatch.

## The route probe

```
python -I -X utf8 .claude/skills/new-game-bringup/scripts/nnn_routes.py routes "<game>"
python -I -X utf8 .claude/skills/new-game-bringup/scripts/nnn_routes.py dump "<game>" <script> [<from> [<to>]]
```

- **`routes`:** every chart node with what playing it sets, closes and opens, and under which conditions; every
  flag with where it's set and tested; every choice and what each option does. Variables by their `var.fxf` names,
  titles from the original files and, where a patch changed them, the title the game shows.
- **`dump`:** one script's code, one record a line. Text, sound and picture records are left out.
- **No dialogue:** the probe reads only the control code, the symbols it names, the variables and the charts.
- **Runs on:** EXTRAVAGANZA, and MinDeaD BlooD, which has no charts (its choices and flags only).

## Not checked yet

- **Nothing in the game:** every condition comes from the code. The player's guide written from the report has not
  been played through.
- **How the engine counts `[215]`:** assumed from the variants marked seen.
- **The cat's extra menu** in map 9 (`_exgame.spt`) tests `(start minute − end minute + 60) % 60 ≥ 2` over its
  opening scene, from the clock: read from the code, not timed in the game.

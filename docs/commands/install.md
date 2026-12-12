---
title: install, uninstall
parent: Commands
nav_order: 11
---

# vnt install, vnt uninstall

Put the patch into the game folder, or take it out again. These are the only commands that change the game
folder.

## vnt install

Copies the patch built by `vnt repack` into the game folder.

```
vnt install
```

```
Project: SomeVN
Installed patch2.xp3 into D:\Games\SomeVN
Run 'vnt uninstall' to remove it again.
```

- **Close the game first.** A running game keeps its archives open, so the copy fails.
- **A game file with the same name** is backed up to the project's `backup` folder first, and put back by
  `uninstall`:

  ```
  Backed up the game's own patch2.xp3 to C:\Tools\vnt\projects\SomeVN\backup
  ```

- **After every `repack`,** run `install` again to put the new patch in.
- **"No patch has been built yet":** run `vnt repack` first.

### Shiina Rio games

The patch is a copy of the game's archive that holds the scripts (for example `BR_T.WAR`), with the translated
scripts swapped in. Installing it replaces that archive:

```
Renamed the game's own BR_T.WAR to BR_T.WAR.BAK, which keeps the original
Installed BR_T.WAR into D:\Games\SomeVN
Run 'vnt uninstall' to put the original back. Installing again needs a new 'vnt repack': the patch was moved, not copied.
```

- **The original stays next to it,** as `BR_T.WAR.BAK`. vnt reads the original from there while the patch is
  installed.
- **Installing an updated patch** keeps the `.BAK` as it is and only replaces `BR_T.WAR`:
  `Kept BR_T.WAR.BAK, the original from an earlier install`.
- **A patch of several archives** (when the scripts come from more than one) installs each the same way, each
  with its own `.BAK`. If an updated patch no longer needs one of them, its original is put back.
- **The patch is moved,** not copied, so run `vnt repack` before installing again.
- **"The game reads its files from …":** the game uses the folder its registry entry names, not the folder you
  gave `vnt init`, so a patch installed there wouldn't show. Run `vnt config game "<that folder>"` and install
  again.

### SystemNNN games

These games read loose files, so the patch is the changed files themselves: each translated script in `spt`, the
game's settings in `init2` with its text mode for English, any settings file whose text you translated, such as
the backlog's heading, and each picture pack in `dwq` with edited pictures, with its index (`sys0.gpk` and
`sys0.gtb`). Installing replaces each file the same way as a Shiina Rio archive:

```
Renamed the game's own init2/game.fxf to init2/game.fxf.BAK, which keeps the original
Renamed the game's own spt/op.spt to spt/op.spt.BAK, which keeps the original
Installed init2/game.fxf, spt/op.spt into D:\Games\SomeVN
```

- **Each original stays next to its file,** as a `.BAK`, and vnt reads the original from there while the patch
  is installed.
- **The other files** of the game aren't touched.

## vnt uninstall

Removes the patch from the game folder and puts back any game file it replaced.

```
vnt uninstall
```

```
Project: SomeVN
Removed patch2.xp3 from D:\Games\SomeVN
```

- **Only what vnt installed** is removed: the project remembers what it put into the game folder.
- **Close the game first,** for the same reason as `install`.
- **"Nothing is installed for this project":** there's nothing to remove.
- **Already deleted by hand?** It says "The patch was already gone" and forgets it.
- **Shiina Rio and SystemNNN games:** each `.BAK` is renamed back, replacing the patch:
  `Put the game's own BR_T.WAR back from BR_T.WAR.BAK, replacing the patch`. Without a `.BAK`, the archive is
  left as it is, with a warning, since it may be the original.

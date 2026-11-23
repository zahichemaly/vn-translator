---
title: install, uninstall
parent: Commands
nav_order: 10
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

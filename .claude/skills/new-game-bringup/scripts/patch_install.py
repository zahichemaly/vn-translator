# Probe: installs a patch file the way phase 8 plans for Shiina Rio (dev-docs/PHASE-8-SHIINA-RIO.md, "Installing:
# original renamed to .BAK"), for in-game checks before vnt can do it.
#
# install:   the first time, the game's file is renamed to <name>.BAK; if <name>.BAK already exists, it's kept as
#            it is. Then the patch is moved into the game folder, replacing <name>.
# uninstall: <name>.BAK is renamed back to <name>, replacing the patch. Without a .BAK, nothing is touched.
#
# Usage:
#   python -I -X utf8 patch_install.py install <patch file> <game folder>
#   python -I -X utf8 patch_install.py uninstall <file name> <game folder>
import os
import shutil
import sys


def install(patch, folder):
    name = os.path.basename(patch)
    target = os.path.join(folder, name)
    bak = target + ".BAK"
    if not os.path.isfile(target) and not os.path.isfile(bak):
        raise SystemExit(f"Neither {name} nor {name}.BAK is in {folder}: nothing to replace, so it isn't the game folder.")

    made_bak = False
    if os.path.isfile(bak):
        print(f"{name}.BAK already exists: kept as it is.")
    else:
        os.rename(target, bak)
        made_bak = True
        print(f"Renamed {name} to {name}.BAK.")

    temp = target + ".vnt-new"
    try:
        shutil.copyfile(patch, temp)  # copy next to the target first, so the swap below is one rename
        os.replace(temp, target)
    except BaseException:
        if os.path.exists(temp):
            os.remove(temp)
        if made_bak:
            os.replace(bak, target)
            print(f"Moving the patch failed: renamed {name}.BAK back to {name}.")
        raise
    os.remove(patch)  # moved, not copied
    print(f"Moved the patch into {target}.")


def uninstall(name, folder):
    target = os.path.join(folder, name)
    bak = target + ".BAK"
    if not os.path.isfile(bak):
        print(f"No {name}.BAK in {folder}: {name} left alone, since it may be the original.")
        return
    os.replace(bak, target)
    print(f"Renamed {name}.BAK back to {name}, replacing the patch.")


if __name__ == "__main__":
    action, what, folder = sys.argv[1:4]
    if action == "install":
        install(what, folder)
    elif action == "uninstall":
        uninstall(what, folder)
    else:
        raise SystemExit("The action is install or uninstall.")

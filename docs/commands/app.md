---
title: app
parent: Commands
nav_order: 13
---

# vnt app

Opens the desktop app on the active project.

```
vnt app
```

```
Opened the desktop app on 'SomeVN'.
```

- **What it opens:** `bin\vnt-app.exe` next to `vnt.exe`, which comes in the same zip, on the project's Overview page.
  Without an active project, it opens on the projects.
- **`--project <name>`:** opens on that project instead, without making it the active one.
- **It doesn't wait:** the prompt comes back at once, while the app opens.
- **The same projects:** the app uses the same settings and projects as `vnt.exe`, so you can go on in either.

If the app isn't there, it says where it looked:

```
error: The desktop app isn't beside vnt.exe: there's no C:\Tools\vnt\bin\vnt-app.exe. It comes in the release zip, in the bin folder: unzip all of it into C:\Tools\vnt.
```

More: [Desktop app](../desktop-app.md).

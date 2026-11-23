---
title: Windows application
nav_order: 8
---

# Windows application

**Development status:** built, published, and locally exercised on 2026-11-24, including a small real-game translation.
Clean-machine deployment, live providers, and the full accessibility matrix remain unverified; this is a development build.

The desktop executable is `vnt-app.exe`. The existing `vnt.exe` remains a standalone CLI.
Keep the full desktop distribution together; both executables share project files and portable settings when beside each other.

1. Choose a game folder in **Overview** and create or activate its project.
2. Inspect, unpack, and export. For encrypted games, choose a folder extracted by another tool when necessary.
3. Configure the provider/model and API key in **Settings**. A local server can be used instead.
4. Fetch or edit **Context & glossary**, then preview, estimate, or run **Translate**.
5. Review dialogue and names in the editor. Save changes before running other operations.
6. Use **Build patch** to import, validate and repack. Install the patch separately with the game closed.
7. **Uninstall / restore** removes the recorded patch and restores backed-up files.

Advanced translation settings use the same JSON fields as the CLI. Text files can still be edited externally.
The editor detects external changes before saving and offers reload or separate conflict copies.

**Open CLI** opens a terminal in the distribution folder with the selected project active. Run `.\vnt.exe --help` there.
Finish or cancel a running operation before starting another one on that project.

Cancellation preserves completed translation work. Submitted provider batches continue remotely after the window closes;
use the batch status and collection controls later. A local cancellation does not cancel a remote batch.

This build uses the existing KiriKiri support and Japanese-to-English instructions. The Windows interface does not add
support for other game engines or previously unsupported script formats.

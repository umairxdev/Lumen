# Lumen guides

**Beta 07 · 0.1.1** brings a persistent [Clipboard History](CLIPBOARD.md) and a redesigned [Notes editor](NOTES.md). See the [upgrade guide](RELEASE.md) for installation and recovery.


Start with the [Windows download and keyboard shortcuts](../README.md). The launcher runs in the system tray. Press **Ctrl + ,** in the launcher to change shortcuts, appearance and privacy settings.

## Choose a task

| I want to… | Open this guide |
| --- | --- |
| Install, verify a download or switch builds | [Windows releases](RELEASE.md) |
| Find old copies, exclude apps or clear history | [Clipboard history](CLIPBOARD.md) |
| Capture a thought, organize tasks or restore a note | [Notes](NOTES.md) |
| Format, encode or convert text | [Developer tools](DEVELOPER.md) |
| Inspect scripts or automate a sequence of commands | [Extensions and workflows](EXTENSIONS.md) |
| Run local chat, translation or dictation | [Language models and runtimes](LANGUAGE.md) |
| Give AI access to a tool or connect a local MCP server | [Tools, skills and permissions](AI-TOOLS.md) |
| Understand local storage and network access | [Privacy](PRIVACY.md) |
| Back up a profile or exchange data between PCs | [Backup and sync](TRANSFER.md) |
| Build or test Lumen | [Contributing](../CONTRIBUTING.md) |

## Troubleshooting

**The shortcut does nothing.** Open Lumen from Start or the extracted folder. Check the tray menu for the active shortcut. If another app owns Alt + Space, try Ctrl + Alt + Space and choose an unused shortcut in Settings.

**Files are missing.** Choose folders in Indexing Settings and allow the first scan to finish. Search names with `file invoice ext:pdf`. Lumen does not index document contents.

**History is empty.** Enable capture in Clipboard History settings, check whether it is paused and copy a new sample. Previous copies cannot be recovered retroactively.

**An extension fails.** Start Lumen with `Lumen.exe --safe-mode` after quitting the running instance. Review the script, interpreter and permissions before enabling it again.

**AI has no model.** Open Manage Local Models and set up both the model and its runtime. For an external provider, check the destination and pricing before approving requests.

If a problem persists, [open an issue](https://github.com/umairxdev/Lumen/issues/new) with the beta number, Windows build, installation method and steps to reproduce. Remove personal paths, clipboard contents, model prompts and credentials.

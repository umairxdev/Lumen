<div align="center">

# Lumen

**A keyboard-first launcher for Windows.**

Open an app, find a file, recover a copied link or jot down a thought. All from one shortcut.

[![Download the Windows x64 installer](https://img.shields.io/badge/Windows_x64-Download_MSI-285ABA?style=for-the-badge)](https://github.com/umairxdev/Lumen/releases/download/v0.1.1-beta.7/Lumen-0.1.1-win-x64.msi)
[![Download the portable ZIP](https://img.shields.io/badge/Beta_07-Portable_ZIP-344155?style=for-the-badge)](https://github.com/umairxdev/Lumen/releases/download/v0.1.1-beta.7/Lumen-0.1.1-win-x64.zip)

[Website](https://umairxdev.github.io/Lumen/) · [Windows setup guide](https://umairxdev.github.io/Lumen/guide/) · [Release notes](https://github.com/umairxdev/Lumen/releases/tag/v0.1.1-beta.7) · [Quick start](#quick-start) · [Feature tour](#feature-tour) · [Documentation](#documentation) · [Contribute](CONTRIBUTING.md)

<img src="docs/screenshots/Widgets.png" alt="Lumen launcher showing the clock, upcoming meeting and keyboard shortcuts" width="740">

Free and open source · MIT license · Offline by default · No account or telemetry

</div>

## New in Beta 07

Keep **Clipboard History** open beside **Notes**. Type to find a link, double-click to copy it, then switch back to your note. Your search and selection stay in place. In Notes, use **Aa** to format text or click the checklist progress bar to jump to a task.

## Quick start

1. [Install the MSI](https://github.com/umairxdev/Lumen/releases/download/v0.1.1-beta.7/Lumen-0.1.1-win-x64.msi) or [extract the portable ZIP](https://github.com/umairxdev/Lumen/releases/download/v0.1.1-beta.7/Lumen-0.1.1-win-x64.zip) and open **Lumen.exe**. Both include .NET. These unsigned previews were tested on Windows 11 x64. [Verify your download](docs/RELEASE.md).
2. Press <kbd>Alt</kbd> + <kbd>Space</kbd>. If another app owns that shortcut, check the tray for <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd>.
3. Type `250 * 18%`. Press <kbd>Enter</kbd> to copy **45**. Search for **Calculator History** to edit the expression and use it again.

> **Upgrading from another beta?** Back up your data and quit Lumen from the tray first. Beta 07 upgrades the installed version from 0.1.0 to 0.1.1. Keep portable builds in separate folders. They share a Windows profile. [Upgrade and recovery guide](docs/RELEASE.md)

## Feature tour

Select a walkthrough to see the Windows interface with sample data.

<details>
<summary><strong>Find the right file and act on it</strong></summary>

Open **Indexing Settings** and choose folders. Try `file report ext:pdf` or `folder projects`. Preview supported files with **F3**. Use **Ctrl + K** to see actions for the selected result.

![Find the right file and act on it](docs/screenshots/Graphite.png)

</details>

<details>
<summary><strong>Recover a link, image or paragraph</strong></summary>

Enable **Clipboard History** in Settings. Press **Ctrl + P** to filter by type, app or date. **Ctrl + T** previews a transformation before you paste. [Clipboard guide](docs/CLIPBOARD.md)

![Recover a link, image or paragraph](docs/screenshots/Clipboard-Types.png)

</details>

<details>
<summary><strong>Capture a note without leaving your work</strong></summary>

Type `note Book the meeting room`. Find it later with `notes meeting`. Organize longer notes with headings, checklists and an outline. [Notes guide](docs/NOTES.md)

![Notes with a checklist and task progress in Glacier](docs/screenshots/Notes-Glacier.png)

</details>

<details>
<summary><strong>Arrange a window with the arrow keys</strong></summary>

Focus the window you want to move, open Lumen and search **Arrange Window**. Pick one of 12 positions. Press **Enter** to apply or **Esc** to cancel.

![Arrange a window with the arrow keys](docs/screenshots/SnapWindow.png)

</details>

<details>
<summary><strong>Format JSON and inspect conversions</strong></summary>

Open **Developer Tools** to format JSON, convert tables, inspect a timestamp or generate a UUID. Preview the result before copying it. [Developer tools](docs/DEVELOPER.md)

![Format JSON and inspect conversions](docs/screenshots/Developer-JSON.png)

</details>

<details>
<summary><strong>Turn a repeated task into a command</strong></summary>

Open **Scripts and Extensions → Examples → Link Kit**. Inspect the script before installing. Use **Remove URL Tracking** by itself or in a workflow. Extensions run with your Windows permissions. [Build an extension](docs/EXTENSIONS.md)

![Turn a repeated task into a command](docs/screenshots/Link-Kit.png)

</details>

<details>
<summary><strong>Ask a local model about a command result</strong></summary>

Configure a model in **Manage Local Models**. Choose **Ask AI** on a result, review the text and open Quick AI. **Ctrl + R** previews the request. **Ctrl + Enter** sends it. [Models and runtimes](docs/LANGUAGE.md) · [Tools and permissions](docs/AI-TOOLS.md)

![Ask a local model about a command result](docs/screenshots/AI-Extension.png)

</details>

<details>
<summary><strong>Make the launcher yours</strong></summary>

Open **Settings → Appearance** to choose a theme, density and backdrop. Enable the clock or next appointment above suggestions. Widgets disappear when you start typing.

![Make the launcher yours](docs/screenshots/Porcelain.png)

</details>

## Keyboard essentials

| Shortcut | Action |
| --- | --- |
| ↑ / ↓ and Enter | Select and open a result |
| Ctrl + K | Search available actions |
| Ctrl + 1 … 9 | Open a numbered result |
| Ctrl + , | Open Settings |
| Esc | Go back or dismiss Lumen |

## Privacy and optional services

Lumen starts in strict offline mode with clipboard capture off. Local search and built-in utilities work without a subscription or AI model. Local chat, translation and dictation require separate models and runtimes. Hosted providers can charge for usage. Third-party code can access files and the network with your Windows permissions.

[Privacy and storage](docs/PRIVACY.md) · [Encrypted backups and folder sync](docs/TRANSFER.md)

## Documentation

- [User and developer guides](docs/README.md) and [release history](https://github.com/umairxdev/Lumen/releases)
- [Performance measurements](https://github.com/umairxdev/Lumen/blob/main/docs/performance/README.md) and [feature coverage](https://github.com/umairxdev/Lumen/blob/main/docs/RAYCAST-BETA05.md)
- [Report a bug](https://github.com/umairxdev/Lumen/issues/new) or [contribute](CONTRIBUTING.md)

## Build from source

On Windows, install the .NET SDK specified in `global.json`. Run these commands in PowerShell.

```powershell
git clone https://github.com/umairxdev/Lumen.git
cd Lumen
./build.ps1 restore
./build.ps1 test
./build.ps1 run
```

See [Contributing](CONTRIBUTING.md) for optional integration tests, screenshots and packaging.

---

Created by [umairxdev](https://github.com/umairxdev). Licensed under [MIT](LICENSE). [Third-party notices](THIRD-PARTY-NOTICES.md).

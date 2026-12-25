# Lumen Beta 07 for Windows · 0.1.1

**Unsigned Windows x64 development preview.** [Download Beta 07](https://github.com/umairxdev/Lumen/releases/tag/v0.1.1-beta.7) or [browse the release archive](https://github.com/umairxdev/Lumen/releases). Betas 01–04 preserve the original binaries. Their tags contain archival metadata only. No signing certificate or update service is configured. Windows may display an unknown-publisher warning. Keep Windows protections enabled and use a build whose origin you can verify.

## What changed in Beta 07

- [Clipboard History](CLIPBOARD.md) stays open when you switch apps or copy an entry. Type from the list or preview, then double-click a result to copy. A brief confirmation shows when the copy succeeds.
- [Notes](NOTES.md) has a formatting toolbar, a clickable checklist summary and a sidebar that folds away in narrow windows.
- Windows and Check for Updates now report **0.1.1**. Betas 01–06 reported 0.1.0. Use the new MSI to upgrade an installed copy.

## Starting Lumen with Windows

The Beta 07 MSI installs a per-user **Lumen sign-in** shortcut. Lumen starts in the tray after you sign in. Press **Alt + Space** to open the launcher. Opening Lumen from the Start menu still shows the launcher immediately.

To disable automatic startup, turn off **Settings → General → Start in the tray at sign-in**. The installed edition remembers this choice across upgrades. Portable builds leave startup off unless you enable it. Earlier MSI releases may require you to turn it on manually.

## Included

- Keyboard launcher, ranked apps and indexed paths, shortcuts, themes, calculator, symbols, quicklinks and window layouts.
- Opt-in clipboard history with type, app and date filters, multi-selection, preview, text recognition and sequential paste. Notes support Markdown, checklists, search, replace, moving list items, collapsible headings and version history.
- Calendar, reminders, timers, capture, previews, process controls, text conversions and reviewed workflows.
- Optional local language and AI workers, extension SDK, encrypted backups and folder exchange. Model files and optional inference runtimes are separate. No remote inference is required.

The [README](../README.md) covers opening the launcher. The [privacy guide](PRIVACY.md) explains personal storage and third-party code.

## Verify a build

Keep `release.json` and `SHA256SUMS.txt` with the MSI and ZIP. In **Check for Updates**, choose a trusted release file, then select the package to verify its size and checksum. An explicit HTTPS lookup is available outside strict offline mode. The launcher does not install updates automatically.

From PowerShell in the release folder, compare the hashes to an independently trusted copy of the checksums.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Lumen-0.1.1-win-x64.zip
Get-FileHash -Algorithm SHA256 -LiteralPath .\Lumen-0.1.1-win-x64.msi
Get-FileHash -Algorithm SHA256 -LiteralPath .\release.json
Get-Content -LiteralPath .\SHA256SUMS.txt
```

A matching digest establishes that the file matches the supplied reference. It does not authenticate its publisher. Several local test builds can share this preview version. Compare the digest when identifying a specific build.

## Install, upgrade and roll back

1. Choose the ZIP or MSI. For the ZIP, extract to a new local folder. The per-user installer targets `%LOCALAPPDATA%\Programs\Lumen` and creates a Start shortcut. Both use `%LOCALAPPDATA%\Lumen` for personal data.
2. Before changing versions, export an encrypted backup and read its [exclusions](TRANSFER.md). Quit via the tray. Keep a complete separate copy of the closed profile, including SQLite companion files, and the previous trusted build. Account-protected data requires the original Windows account.
3. Open the new portable folder or run the newer MSI. Check startup and the optional browser registration if the executable path changed. Avoid overlaying ZIP versions. For builds with the same version number, use separate portable folders for testing.
4. To roll back, quit the app and preserve the current profile separately. For MSI, uninstall the newer build via **Installed apps** before reinstalling the older MSI. For ZIP, reopen the older folder. Restore a matching closed profile if formats changed. Keep the newer copy intact to recover edits made since the backup.
5. To remove a portable build, disable startup and quit before removing its program folder. To remove the MSI, use **Installed apps**. Separately remove optional browser registration and provider credentials. Personal data is preserved.

## Troubleshooting and access

| Symptom | What to try |
| --- | --- |
| Another build appears | Quit the existing tray process first. Copies using the same profile share an instance. |
| Shortcut is unavailable | Open from the tray, check the active binding and choose another shortcut in Settings. |
| Missing files | Check indexing folders, patterns and pause state. Allow the first scan to finish. Search uses filenames and paths. |
| Empty clipboard | Enable capture and copy a new non-sensitive item. Check pause state, exclusions and type, source and date filters. |
| A script causes trouble | Quit and start `.\Lumen.exe --safe-mode` from its program folder. Disable or remove the command in **Scripts and Extensions**. |
| Local language tools are unavailable | Check [model setup](LANGUAGE.md) and language pair support. The launcher works independently. |
| Glass is unavailable | Use a solid theme or check Windows transparency settings. High contrast uses system colors. |
| Profile recovery fails | Quit, keep the entire directory intact, check permissions and free space, and restore a known-good closed copy if necessary. |

Use Tab and Shift + Tab to move between controls, arrows to navigate lists, Ctrl + K for actions and Esc to dismiss. Appearance offers adjustable text, row height and a high-contrast option. Test keyboard focus, IME, assistive technology and scaling on your display before relying on this preview.

## Verification boundary

Local package checks compare all files in the extracted ZIP and the administrative MSI image and start each in a separate profile. Administrative extraction does not exercise registered installation, upgrade or uninstall. The Windows workflow includes those steps on a disposable runner. Physical tests on Windows 10, ARM64, mixed-DPI monitors, system sleep, microphone access and a network-blocked machine remain outstanding. Release latency targets have not been established. See the source repository's engineering log and performance measurements for details.

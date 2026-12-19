# Privacy and local storage

Lumen has no sign-in, analytics endpoint, ads or telemetry service. It starts in **strict offline mode**. This is an application preference. Windows, other apps, cloud-synced folders and third-party executables have their own network behavior.

## On this PC

The portable and installed builds use the same Windows profile directory, `%LOCALAPPDATA%\Lumen`. Moving the executable does not move this folder.

| Data | What Lumen keeps |
| --- | --- |
| Search | Cached application names and locations, indexed filenames, directory paths and metadata. The filename index does not crawl document contents. Paths can reveal private information. |
| Preferences | Readable JSON, including appearance, shortcuts, aliases, links, app rules, layout data, command settings, model paths, schedules and local activity counts. Previous settings may exist in a `.bak` file. |
| Notes and calendar | Readable local storage including note text, revisions, full-text indexes, trashed notes and calendar entries. Markdown and calendar exports are readable. |
| Clipboard | Off until enabled. Text, images, paths, names and recognized text are protected at rest. Copy times, sizes, counts and pin state remain visible. See the [capture and exclusion limits](CLIPBOARD.md). |
| Snippets, saved chats and assistant memory | Protected for the Windows account. Explicitly exported text or JSON can be readable. The app can read protected data when running as you. |
| Provider keys | Stored separately in Windows Credential Manager under a Lumen model entry. Remove keys when you stop using a provider. |
| Backup and sharing | A personal backup is encrypted with your passphrase. A shared pack is readable. Review the [exact scope and exclusions](TRANSFER.md) before exporting. |

Account protection does not isolate this data from other software running as you. Treat the whole profile as sensitive. Normal deletion is not a secure erase of disk blocks, previous backups or copies held by other apps.

## Choices you control

- Disable personalization and clear activity from **Local Usage**. Pinning and aliases are separate preferences.
- Keep **Clipboard History** off, pause it, exclude apps, limit retention or clear entries. Exclusion detection is best effort. Other apps and Windows clipboard history can retain anything you copy. Insertion and selection commands may change the system clipboard.
- Capture, text recognition, selection access and microphone recording start through user actions. Image text recognition can also be enabled for captured clipboard images. Microphone capture uses an in-memory stream. Automatic history capture can save images or text that you copy from other tools.
- **Temporary chat** skips the local conversation archive. Review the model and destination before sending a prompt. A hosted service can receive text, attachments, context and tool output you approve, and apply its own retention and billing policies. Lumen has no automatic switch from local inference to a hosted service.
- Browser integration needs the optional companion and permissions. Remove the native messaging registration separately as described in the browser folder.
- Review [extensions](EXTENSIONS.md), [AI tools](AI-TOOLS.md), models, MCP servers and scripts as trusted software. A worker can access files and network resources with your permissions. **Safe mode** disables Lumen extension commands and tool calls. It cannot reverse past effects.

## Online operations

Explicit website searches, update lookups, rates, connector requests, package managers, model downloads and hosted models can disclose your request and connection information. Review URLs, including query parameters. Local model endpoints run on your PC, but the server you select controls its own behavior. A sync folder shares data through the transport you choose.

## Leaving Lumen

Disable startup, remove credentials and disconnect optional components before uninstalling. Quit from the tray before copying the entire profile for recovery. The installer leaves personal data in place. To remove that data permanently, verify your exports first and remove only your own Lumen profile after quitting. Check any separate sync destinations and backups as well.

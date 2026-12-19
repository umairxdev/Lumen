# Lumen Beta 05 and Raycast for Windows

19 December 2026 · Lumen 0.1.0 · Raycast for Windows v2.18

**30 implemented, 33 partial, 13 missing across 76 selected workflows.** The categories include Lumen alternatives and features in the broader Raycast manual. These counts measure coverage of this checklist. They do not measure a percentage of Raycast or the work remaining.

Implemented means the named workflow has a working Lumen path. Partial means the workflow is narrower, requires substantial setup or still needs key integration tests. Missing means no comparable built-in path was found. This is a source, test and documentation audit. It does not cover every third-party extension or establish equal quality, platform availability or speed.

The baseline is the [Windows product page](https://www.raycast.com/windows) and [Windows release history](https://www.raycast.com/changelog/windows). The [Raycast manual](https://manual.raycast.com/) also covers other platforms. The separate Agents app was macOS-only in the v2.18 announcement and is excluded here. [Raycast pricing](https://www.raycast.com/pricing) distinguishes bundled and paid features. Lumen has no app subscription. Downloaded runtimes and hosted providers have their own terms.

See the [engineering record](STATUS.md), [performance results](performance/README.md) and [feature checklist](CHECKLIST.md). See the [previous comparison](RAYCAST-BETA04.md) for the earlier baseline.

### Extensions and AI priorities

Raycast offers a [React, TypeScript and Node SDK with Store distribution](https://developers.raycast.com/). Lumen uses Windows scripts, locally reviewed packages and optional GitHub catalogs. The next priorities are package provenance, searchable community distribution, a richer component library and integration tests with real providers. Compatibility with existing Raycast packages would require a separate runtime and API implementation.

[Raycast for Windows](https://www.raycast.com/changelog/windows) supports subscription connections and MCP sharing. Lumen emphasizes local inference and editable context. Next priorities are simplifying model setup, testing more models for response quality, and adding authenticated integrations with per-tool consent. Local AI has no Lumen fee. Hosted models can incur provider charges.

## Launcher and search

[Windows launcher](https://www.raycast.com/windows)

| # | Workflow | Lumen | What works and what remains |
|---:|---|---|---|
| 1 | App launcher | Implemented | Global shortcut, tray, installed and packaged apps, fuzzy matching and Enter to open. |
| 2 | Ranking and favorites | Implemented | Pin results, learn from successful actions, disable or reset personalization. |
| 3 | Action panel | Implemented | Ctrl+K filters actions and preserves the original selection. |
| 4 | Aliases and command shortcuts | Implemented | Assign both, detect conflicts with preferred and fallback launcher shortcuts. |
| 5 | Hyper Key | Partial | Lumen understands a chosen modifier combination. No system-wide physical key remapping. |
| 6 | File and folder names | Implemented | Local index, watched folders, path fragments, extension and modified-date filters. |
| 7 | Search document contents | Missing | No full-text index of personal files. Note search is separate. |
| 8 | Explorer actions | Partial | Open, reveal, copy, pin and inspect properties. Missing tab targeting and custom Explorer routing. |
| 9 | File previews | Implemented | F3 for supported images, PDF, text, code and metadata, with size limits. |
| 10 | Web searches and quicklinks | Partial | Aliases, encoded query, local paths and system links. Missing richer arguments and per-link browser choice. |
| 11 | Unified game library | Missing | No library import from Steam, Epic, Battle.net or cloud gaming services. Ordinary shortcuts may appear as apps. |

## Clipboard and snippets

[Raycast Clipboard](https://manual.raycast.com/clipboard-history) · [Lumen Clipboard](CLIPBOARD.md)

| # | Workflow | Lumen | What works and what remains |
|---:|---|---|---|
| 12 | Clipboard browser | Implemented | Opt-in history, timeline, pinning, previews, rename, edit and search. |
| 13 | Type filters | Implemented | All Types, Text, Images, Files, Links, Emails, Colors and Pinned. Ctrl+P opens the picker. |
| 14 | App and date filters | Implemented | Combine source, date, type and search text. Includes recognized and formatted text filters. |
| 15 | Retention and privacy | Implemented | Account-protected history, unlimited option, pause, app exclusions, storage totals and reviewed deletion. |
| 16 | Multi-selection | Implemented | Select ranges, combine text and pin or delete groups. Files can be stored together. |
| 17 | Paste and sequential paste | Partial | Plain, HTML, RTF, images, file references and sequential paste exist. External-app compatibility and private formats remain incomplete. |
| 18 | Transform a copy | Implemented | Ctrl+T previews cleanup, checklists, JSON, file names, colors and links. Ctrl+E edits the outgoing text. |
| 19 | Clipboard OCR and QR | Partial | On-device extraction and searchable OCR exist. Language availability and real-world accuracy need more testing. |
| 20 | Share from history | Missing | No native share sheet for the selected clipboard entry. |
| 21 | Missing-file indicators | Partial | Selected file groups report unavailable local files in the preview. Up to 64 paths are checked. Network and offline paths are skipped. No warning on every history row. |
| 22 | Snippet manager | Implemented | Create, organize, search, import, export and explicitly insert snippets. |
| 23 | Dynamic placeholders | Partial | Date, time, prompt, clipboard and cursor fields. No general nested or shared placeholder engine across all commands. |
| 24 | System-wide snippet expansion | Missing | Trigger expansion is limited to the launcher. No automatic expansion in other editors. |
| 25 | Rich-text snippets | Missing | Saved snippets are text. Rich clipboard formats are a separate feature. |

## Notes, time and focus

[Raycast Notes](https://manual.raycast.com/notes) · [Widgets](https://manual.raycast.com/widgets) · [Lumen Notes](NOTES.md)

| # | Workflow | Lumen | What works and what remains |
|---:|---|---|---|
| 26 | Note library | Implemented | Quick capture, daily and floating notes, pins, search, autosave, versions, Trash, Markdown import and export. |
| 27 | Note navigation and editing | Implemented | Slash commands, outline, find and replace, internal links, checklists, folded headings and preview. |
| 28 | Rich note editing | Partial | Markdown editor and preview. Reorder siblings with Alt+drag or the keyboard. Ctrl+click toggles task branches. Inline rich-text editing remains open. |
| 29 | Images inside notes | Missing | No embedded image attachments. |
| 30 | Calendar and meetings | Partial | Local agenda, events, recurrence, meeting links and ICS exchange. Missing live provider sync and automatic meeting join. |
| 31 | Timers and reminders | Implemented | Timers, reminders, stopwatch, compact view and a Pomodoro command. Breaks are manual. |
| 32 | Focus sessions | Partial | A reversible app distraction reminder exists. Missing browser-site blocking and full app, game and website categories. |
| 33 | Root-search widgets | Partial | Optional clock, running timer and upcoming appointment on empty search. No third-party widget platform. |

## Windows and utilities

[Windows release history](https://www.raycast.com/changelog/windows) · [Lumen developer tools](DEVELOPER.md)

| # | Workflow | Lumen | What works and what remains |
|---:|---|---|---|
| 34 | Basic calculator | Implemented | Safe arithmetic, percentages, scientific functions, date math, units and time zones. |
| 35 | Currencies | Partial | Imported rates or explicit refresh. Live refresh remains unverified. |
| 36 | Live calculator answers | Missing | No live weather, flights, places or travel-time calculations. |
| 37 | Calculator history | Implemented | Search, reuse, copy, remove or clear the latest 100 copied calculations in the current session. |
| 38 | Emoji and symbols | Partial | Curated picker, pins and aliases. Limited coverage of the full emoji set and variants. |
| 39 | Window switching and tiling | Implemented | Switch, resize, transfer and restore windows. Arrange Window offers 12 visual choices. Real multi-monitor interaction remains to be tested. |
| 40 | Saved layouts and monitors | Partial | Save, restore, undo and transfer windows. Mixed-DPI and display changes need physical testing. |
| 41 | Auto Quit | Partial | Per-app rules request normal close. Broader exception handling and long-running behavior need testing. |
| 42 | System commands | Implemented | Windows Settings links, media keys, volume, version copy and confirmed power actions. Destructive actions were not executed in tests. |
| 43 | Wi-Fi, Bluetooth and audio devices | Partial | Opens the relevant Windows Settings pages. Missing in-launcher device and connection management. |
| 44 | Processes and installed software | Partial | Resource snapshots and close controls exist. Uninstall delegates to Windows. WinGet flows need live validation. |
| 45 | Screen capture | Implemented | Region, window and screen capture, color picking, copy and save. Mixed-DPI testing remains open. |
| 46 | Screenshot library | Missing | No dedicated gallery with automatic indexing, pinned shots and screenshot search. |
| 47 | Developer utilities | Implemented | 20 built-in text tools covering JSON, CSV, encodings, hashes, timestamps, colors and UUIDs. |

## Appearance, integrations and extensions

[Raycast integrations](https://www.raycast.com/windows) · [Lumen SDK](EXTENSIONS.md)

| # | Workflow | Lumen | What works and what remains |
|---:|---|---|---|
| 48 | Appearance and themes | Implemented | Dark, light, system, high contrast, custom themes, density, font size, position, import and export. |
| 49 | Glass and interaction consistency | Partial | Supported Windows backdrops and a solid fallback. Some secondary editors still use older forms. Physical blur, scaling and accessibility require review. |
| 50 | Browser companion | Partial | Optional tabs, bookmarks and history via native messaging. Mock-tested. Live browser and permission-revocation checks remain open. |
| 51 | Script commands and Run | Implemented | Trusted PowerShell, CMD and Python scripts, typed input, timeout, cancellation and output. |
| 52 | Command chains | Implemented | Ordered steps, placeholders, conditions, error handling and dry-run review. |
| 53 | Extension SDK | Partial | Local manifests, forms, list results, previews, workflows, settings migration, integrity checks and safe mode. Trusted code has user permissions. Four example packages. |
| 54 | Raycast Store compatibility | Missing | No direct installation of Raycast packages or access to its extension marketplace. Lumen has its own package format and optional catalog. |
| 55 | GitHub and Spotify | Partial | Public GitHub repository, issue and pull-request searches plus Spotify playback control. No account linking, issue edits or library browsing. Search uses mock tests. |
| 56 | Other popular integrations | Missing | No bundled Slack, Linear, Notion or Todoist connectors. These are examples, not an inventory of the Store. |

## AI and language

[Windows AI releases](https://www.raycast.com/changelog/windows) · [Local language setup](LANGUAGE.md) · [Lumen AI permissions](AI-TOOLS.md)

| # | Workflow | Lumen | What works and what remains |
|---:|---|---|---|
| 57 | Quick AI and AI Chat | Implemented | Temporary chat, protected history, streaming, cancellation, projects and comparison with a compatible configured model. |
| 58 | Writing commands and presets | Implemented | Reusable prompts, rewrite, summarize and review before replacement. |
| 59 | Local inference | Implemented | Local GGUF streaming and stop tested. Optional Ollama adapter. Models and runtimes are separate. |
| 60 | Hosted models | Partial | Explicit approval for compatible and custom endpoints with user keys. Tested with stubs. No managed model subscription or included credits. |
| 61 | Connect existing AI subscriptions | Missing | No direct sign-in to use an existing Claude or ChatGPT subscription. |
| 62 | Personal context | Implemented | Opt-in local memory, profile controls, temporary sessions, export and deletion. |
| 63 | Screen and file context | Partial | User-selected OCR, text and note context with review. Missing broad multimodal attachment and interactive screen control. |
| 64 | Dictation | Partial | Local transcription, correction rules, styles and preview. Live microphone, cross-app insertion and context-aware rewriting remain open. |
| 65 | Translation | Partial | Installed direct language pairs, target filtering, reversible swaps and local preview. Coverage depends on installed packs. |
| 66 | AI tools and skills | Partial | User-approved steps and skills. Ask AI opens reviewed command results as unsent context. Extension code gets no model API from this action. |
| 67 | MCP | Partial | Local stdio tools and selective mcpServers JSON import. Remote authentication, package runners, arbitrary flags, environment maps and an outbound Lumen MCP server remain open. |
| 68 | Scheduled automations | Partial | Daily briefs use local calculations and upcoming events while Lumen runs. No general unattended AI jobs. |
| 69 | AI browser operation | Missing | No AI-driven site navigation, form filling or uploads. |

## Data, sharing and distribution

[Raycast plans](https://www.raycast.com/pricing) · [Lumen backup scope](TRANSFER.md) · [Installer limitations](RELEASE.md)

| # | Workflow | Lumen | What works and what remains |
|---:|---|---|---|
| 70 | Backup and import | Implemented | Encrypted, selective backups, preview, merge and recovery. Machine-specific and sensitive records are excluded. |
| 71 | Sync | Partial | Encrypted manual exchange through a user-managed folder, conflict copies and deletion markers. No continuous cloud sync. |
| 72 | Sharing | Partial | Export selected data packs and local extensions. No hosted discovery or shared team library. |
| 73 | Usage insights | Partial | Local activity summary and reset. No annual Wrapped report or personalized wallpaper. |
| 74 | Teams and organizations | Missing | No shared administration, SSO, managed policies or team extension store. |
| 75 | Updates | Partial | Manual release manifest and checksum verification. No signed, automatic delivery. |
| 76 | Windows support | Partial | Self-contained x64 ZIP and per-user MSI. Windows 11 x64 tested. Registered upgrade, uninstall, Windows 10 and native ARM64 remain unverified. |

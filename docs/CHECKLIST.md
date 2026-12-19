# Product traceability

Each range refers to [PRODUCT.md](PRODUCT.md). Its individual clauses and acceptance paragraphs remain the specification. Checked work has a runnable path. Partial means some clauses still need implementation or evidence. See [STATUS](STATUS.md) for exclusions by phase.

| Lines | Phase and scope | Implementation | Verification |
|---|---|---|---|
| 1–12, 189–end | Delivery and continuity | build.ps1, docs, solution | Release builds and STATUS checkpoints |
| 13–20 | Free offline Windows product | MIT, Brand, no account or telemetry | Windows 11 x64, other targets pending |
| 21–32 | Components and state | Core, Windows, Desktop, WAL, atomic JSON, query generation | tests/Program.cs, Files.cs |
| 33–45 | Palette and keyboard | Palette, ResultLine, Theme, Hotkeys, Settings | demo and manual matrix, partial |
| 46–64 | Performance | Probe, Bench, matrix | [Performance gates](performance/README.md) unverified |
| 65–74 | 1 · Apps | Apps, Native, Sta, App, Palette | demo, duplicate, shortcut failure, missing file |
| 75–82 | 2 · Ranking and actions | Search, Actions, BindingEditor | tests/Program.cs, demo |
| 83–92 | 3 · Files | FileIndex, FileService, Journal, IndexSettings | Files, Bench, matrix, partial |
| 93–100 | 4 · Calculation, symbols, links | Calculator, Utilities, LinksWindow | UtilityChecks and offline tests |
| 101–108 | 5 · Encrypted clipboard and snippets | Vault, ClipboardAccess, ClipWindow, LibraryEditor, PersonalTools | ProtectedChecks, insertion pending |
| 109–114 | 6 · Notes, calendar and focus | Notebook, NoteWindow, NoteFormatting, Agenda, Schedule, FocusGuard | ScheduleChecks, real sleep pending |
| 115–122 | 7 · Windows and processes | WindowsManager, SystemTools, AutoClose | WindowChecks, physical monitors pending |
| 123–130 | 8 · Previews, OCR and tools | Media, Capture, Developer, PreviewWindow | ToolChecks, mixed DPI pending |
| 131–138 | 9 · Themes and browser | ThemeEditor, Glass, Hyper mapping, browser/, Browser and Companion | ToolChecks, browser.mjs, live extension pending |
| 139–148 | 10 · Trusted extensions and commands | Commands, Workflows, CommandHost, extensions and [SDK](EXTENSIONS.md) | CommandChecks, ConnectorChecks, live third-party services pending |
| 149–156 | 11 · Offline language workers | ModelStore, Media/Microphone, Language, LanguageTools, [setup](LANGUAGE.md) | LanguageChecks, live mic pending |
| 157–166 | 12 · AI | Chat, PrivateStore, LocalInference, WritingWindow and Assistant | InferenceChecks, local GGUF and mock online approval. Network-blocked QA pending |
| 167–172 | 13 · AI tools | AssistantTools, McpHost, SkillEditor, ToolService, [usage](AI-TOOLS.md) | AgentChecks, ToolsGallery, local MCP and GGUF. Live third-party tools and alarms pending |
| 173–180 | 14 · Sync | Archive, Sync, FolderExchange, ProfileFiles, Transfer and [data exchange](TRANSFER.md) | ExchangeChecks and TransferGallery, actual third-party transport pending |
| 181–188 | 15 · Distribution | installer/Lumen.wxs, package, verify, ReleaseInfo and UpdatesWindow | ReleaseChecks, ZIP and administrative image smoke. Registered install and CI pending |

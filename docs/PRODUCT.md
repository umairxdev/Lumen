# Lumen product specification

Lumen is an independent, open-source Windows launcher. Its core workflows are launching apps, finding files and acting on results from the keyboard.

## Reading this specification

These requirements describe the intended product. Some features are still in development.

See the [feature checklist](CHECKLIST.md) for implementation and test coverage.

The [engineering log](STATUS.md) records measurements and unresolved release work.

## Product commitments

- Windows 10 and 11 desktop, x64 first. Provide an ARM64 build after native dependencies are verified. Run as a normal user. No permanent elevated service.
- Free, community-driven, open source, no ads, subscription, account wall, telemetry, artificial quotas or mandatory backend. Propose MIT for original code unless the repository specifies otherwise. Track licenses and redistribution rights for dependencies, icons and models separately.
- The main launcher, app and file search, commands and local utilities must work with networking disabled. No background network calls in the default configuration. Clearly mark network actions and support a strict offline mode. Make downloads explicit and support local model imports.
- Core features must work without an AI subscription or API key. Advanced hosted models are optional and may cost the user money.
- Do not replace the Start menu, intercept the Windows key or disable Windows Search. Make the launcher useful enough that people choose its shortcut.

## Engineering choices

Use C# with .NET 10 LTS and WPF/XAML, a lightweight MVVM approach, Windows interop for native behavior and SQLite through Microsoft.Data.Sqlite. Pin a compatible SDK and dependency versions. Keep search and scoring logic portable and testable. Avoid a browser runtime for the main UI.

Start with a desktop project, core library, Windows integration layer and tests. Add workers only when needed. Separate discovery, indexing, querying, ranking, presentation and action execution. Avoid loading every feature at startup.

- Represent each result with a stable ID, source, title, subtitle, type, icon reference, match ranges, score and ordered actions. Let providers stream cancellable batches tagged with the query generation. Ignore stale batches after every asynchronous boundary.
- Keep normal typing local and side-effect free. Parse known prefixes first. Fan out only to relevant providers. Merge and deduplicate a bounded top set. Preserve selection by ID after manual navigation. Enter must execute the visible selected result for the current query.
- Use a single SQLite writer, batched transactions, WAL where appropriate, versioned migrations and separate read paths. Keep rebuildable indexes separate from notes and settings. Store data per user under LocalAppData. Recover from index corruption without losing user content.
- Use native hotkeys, Shell APIs, clipboard notifications and filesystem events. Release native handles, hooks and subscriptions. Never block the WPF dispatcher on file I/O, database work, icon extraction, networking, model calls or process enumeration.
- Lazy-load previews, model runtimes, script hosts and third-party extensions. Use bounded caches, asynchronous cancellation, explicit timeouts and process isolation for heavy work. No permanent polling loops or hidden animation timers.

## Visual and keyboard specification

Build one compact floating command palette. The initial view consists of the input, useful results and a slim shortcut footer. No dashboard, sidebar, onboarding carousel, large logo, promotional cards or permanent AI panel.

- Start around 680 device-independent pixels wide. Use a 56-unit input, 40-unit rows, up to eight visible results and a 32-unit footer. Shrink for small screens. Position horizontally centered near the upper third of the active monitor’s work area. Respect taskbars, mixed DPI, display removal and 100–200% scaling.
- Use Segoe UI Variable with Segoe UI fallback. Input 19, row titles 14, secondary labels 12. Use restrained spacing, a 14-unit outer radius, thin border and subtle shadow. Use original or permissively licensed icons around 20 units.
- Dark baseline colors are #191A1E for the panel, #2C3039 for selection, #F5F6F8 for text, #B5BBC7 for secondary text and #93B4FF for focus. Provide light, system and high-contrast modes. Use native backdrop effects only when supported and fast. Provide a solid fallback.
- Empty query shows pinned items followed by recent or frequent actions. While typing, show matched characters, app icons, concise names, disambiguating folder paths and a muted type label. Keep a stable layout as icons arrive. Show a useful no-match message and an explicit web-search action only when enabled.
- Example flow with VS Code installed — press Alt+Space, type “vsc”, see Visual Studio Code selected, press Enter to launch or Ctrl+K to see actions such as Open, Open File Location, Pin and Assign Hotkey. Escape backs out one level, then closes and restores prior focus. When launching an app, transfer focus to the destination.
- Alt+Space is the preferred configurable shortcut. Handle conflicts with the system menu and other launchers. If registration fails, offer Ctrl+Alt+Space and a tray-based shortcut picker. Never silently hijack an existing binding.
- Support arrows, Enter, Escape, Ctrl+K for actions, Ctrl+, for settings, Ctrl+1 through Ctrl+9 for visible results and context-appropriate copy/paste. Show real active shortcuts in the footer. Support IME composition, Unicode, keyboard-only use, screen readers and reduced motion. Keep standard text editing shortcuts intact.
- Show usable content on the first frame. No animation before input becomes responsive. Any optional transition must be interruptible. Hide on focus loss except during owned dialogs. Keep settings and advanced editors outside the main search flow.

## Performance contract

Treat these as release gates. Optimize against measurements from the beginning. The reference workload below is a proposed reproducible test configuration. Document the actual machine used and any differences.

| Metric | Required result | Measurement |
|---|---|---|
| Warm launcher appearance | p95 below 50 ms | Global shortcut input to first presented frame with focused input and usable results |
| Local search response | p95 below 30 ms | Keystroke to presented frame containing correctly ranked current-query results |
| Idle RAM | Below 100 MB | Combined private working set of the app and resident helpers, excluding only separately measured AI model processes |
| Idle CPU | Below 0.5% | Average total machine CPU share of all app processes during a five-minute idle interval |

1. Use a physical Windows 11 x64 reference PC with an SSD, 4 or more CPU cores and 16 GB RAM where available. Record CPU, RAM, OS build, display refresh rate, power mode, build revision, SDK and dataset seed. Test lower-spec hardware and Windows 10 separately. Run Release builds without a debugger.
2. Generate deterministic datasets with 500 app entries, 1,000 commands and 100,000 filenames. Add a one-million-file stress run. Include duplicate names, varied depth, multilingual paths, typos, short prefixes, misses and rapid edits. Verify result IDs against expected matches. Blank, stale or placeholder frames never qualify.
3. Run at least 200 warm activations and 1,000 varied query edits per suite, three runs. Report p50, p95, p99, worst case and failures for each workload. Include mixed app/file queries and file-only results. Measure cold boot, first indexing, concurrent index updates, preview loading and AI startup separately. Never present warm figures as cold start.
4. Use high-resolution timestamps for input, scoring, dispatcher work and rendering. Correlate with Windows presentation traces using ETW or PresentMon where possible. A WPF rendering callback alone is only a proxy. Label proxy data and keep end-to-end gates unverified when presentation cannot be measured.
5. After indexing settles, measure idle with the launcher hidden, then visible, sampling once per second after a warm-up. Report peak and mean private working set, private bytes, CPU, handles and thread count. Repeat after 500 open/close cycles and after activating optional features. Report model resources separately. Never force garbage collection or trim working sets to pass.
6. Keep a warm single-instance shell. Precompute normalized keys, use bounded top-K ranking and indexed candidate retrieval, virtualize rows, decode icons at display size and avoid per-keystroke full-table scans. Profile before changing architecture. Avoid a fixed debounce that consumes the latency budget.
7. Save raw traces or reproducible summaries, benchmark commands and results under docs/performance. On a miss, profile, identify the bottleneck, fix it and rerun. Do not lower thresholds, shrink fixtures, hide slow providers or claim success from microbenchmarks. A missed or unverified gate blocks a performance-qualified release. Continue independent feature work if hardware verification is unavailable.

## Feature implementation phases

For every phase, implement the complete user flow, persistence where needed, accessible UI, errors, cancellation, automated tests and a short manual acceptance check. Run earlier regression tests and update the performance report. Keep unfinished commands out of the user interface.

### Phase 1 — Open the launcher and launch real applications

Build the single-instance tray app, reusable search window, configurable shortcut, focus restoration and Settings, Open and Quit tray commands. Discover per-user and common Start Menu shortcuts and packaged apps through Windows Shell. Resolve shortcuts safely, retain launch arguments and deduplicate equivalent entries. Cache metadata and load icons asynchronously. Refresh after installs and removals. Add opt-in run at sign-in.

Pass when a fresh install can open the palette, find an actual installed application by partial name, launch it, reopen the palette and quit cleanly. Test a missing shortcut target, duplicate launch, hotkey conflict and rapid toggles. Establish the first warm activation and idle measurements now.

### Phase 2 — Make search feel intelligent

Implement exact, prefix, word-boundary, acronym, subsequence and bounded typo matching. Handle case folding, punctuation and multilingual text. Rank explicit aliases and strong lexical matches above weak popularity matches. Add pinning, favorites, recent items, per-command hotkeys and a bounded frequency/recency boost based on successful local actions. Allow history reset and disabling personalization.

Implement the action menu, keyboard hints and stable selection. Add app actions for open, open location, copy path, pin and assign alias. Support an explicit Run as Administrator action through normal Windows consent.

Pass when “chr” finds Chrome, “vsc” finds Visual Studio Code and “clac” finds Calculator in deterministic fixtures. Verify typing, deleting and retyping cannot launch an older result. Add ranking tests and query latency measurements.

### Phase 3 — Find files and folders instantly

Build a persistent filename and path index independent of Windows Search. Default to user-accessible locations such as Desktop, Documents and Downloads. Let users add drives or folders, exclude patterns, pause scanning and rebuild. Show quiet progress and partial results during first scan. Index metadata first. Avoid reading file contents by default.

Use cancellable directory enumeration and incremental change events. On NTFS, add optional USN Journal acceleration where permitted. Persist volume identity and checkpoints. Detect journal resets, overflow and missed events. Fall back to scoped rescans on inaccessible volumes and non-NTFS drives. Respect permissions, prevent reparse loops and avoid hydrating cloud placeholders. Never require elevation for basic search.

Support “file ” and “folder ” scopes, filename fragments, extension filters, path segments, modified-date filters and recent files. Provide open, reveal in Explorer, copy file, copy path, properties and pin. Recheck availability before execution. Use compact disk-backed indexes and bounded candidate caches to meet the RAM budget.

Pass when newly created, renamed, moved and deleted files appear correctly without restarting. Test duplicate filenames, disconnected drives, denied paths, watcher overflow and recovery after restart. Run the full 100,000-file suite and million-file stress test. This is the first usable search MVP.

### Phase 4 — Calculate, convert and open quicklinks

Implement a safe expression parser with arithmetic, precedence, parentheses, percentages, scientific functions, date math, time zones and unit conversion for length, mass, temperature, storage and speed. Support natural phrases and locale-aware numeric input. Never evaluate arbitrary code. Enter copies the answer. Add searchable emoji and symbols, favorites and custom keywords.

Add quicklinks with names, aliases, encoded query placeholders and previews. Support local paths, approved system links and optional explicit browser searches. For currency, allow manual rate import and an optional online refresh. Show source and timestamp, flag stale rates and never fabricate missing values.

Pass when “250 * 18%” yields 45, “10 km to miles” yields about 6.21, invalid expressions are harmless and offline use generates no network traffic.

### Phase 5 — Clipboard history and text snippets

Use clipboard notifications. Provide opt-in searchable history for text, links, colors, images and file references. Support preview, pin, plain-text paste, paste to prior app, copy, delete, clear, pause and per-app exclusions. Offer unlimited retention without an artificial item cap, configurable expiry and disk usage controls. Deduplicate entries, generate thumbnails lazily and handle locked clipboards. Respect Windows exclusion metadata and password-manager flags. Explain detection limits. Protect sensitive stored data using per-user Windows encryption and keep plaintext out of logs, indexes and temporary files.

Build a snippet editor with folders, tags, aliases, imports, exports and dynamic date, time, clipboard, cursor and prompted placeholders. Support explicit insertion and opt-in expansion such as “!email”. Keep trigger matching local, retain only a minimal transient buffer and disable expansion in known sensitive fields. Never record general typing.

Pass when pinned content survives restart, ignored clips never appear, a snippet inserts into the correct app and permission failures leave the clipboard usable. Use synthetic secrets in tests.

### Phase 6 — Notes, reminders and focus

Add quick capture, multiple floating always-on-top notes, Markdown, autosave, full-text search, pinning, export and recovery. Implement a local calendar with events, reminders, recurrence, time zones and ICS import/export. Add timers, stopwatch, Pomodoro, focus sessions, optional distraction blocking and compact widgets for upcoming events, notes and timers. Use reversible user-selected rules with an obvious stop control. Restore prior settings on cancellation or crash.

Pass when “note buy milk” saves a real note, reminders handle sleep/resume and a stopped focus session leaves no lingering restrictions. Verify no minute-by-minute polling while idle.

### Phase 7 — Windows controls and window layouts

Implement switching and moving windows, halves, thirds, quarters, center, resize, maximize, restore, monitor transfer and saved custom layouts with shortcuts. Respect work areas, per-monitor DPI, minimum sizes and windows that cannot be moved. Support undo for the last layout. Add optional per-app auto-quit rules with exclusions and normal close requests.

Add Windows Settings deep links, Wi-Fi settings, lock, sleep, restart, shutdown, mute, volume, input/output device selection and media controls. Provide a process manager with on-demand resource snapshots, open location, graceful close and separately confirmed force termination. Provide installed-app lookup, normal uninstall flows and optional WinGet search, install and update with package ID, source and confirmation. Detect unavailable WinGet and avoid bypassing consent.

Pass when “wifi” opens settings and “kill discord” shows the intended process and confirmation before acting. Test power, uninstall and termination through fakes or disposable fixtures. Never terminate unrelated processes during tests.

### Phase 8 — Previews, screenshots, OCR and developer tools

Add an on-demand preview panel for images, PDFs, plain text, source code and metadata. Bound file sizes and decoding time. Disable embedded scripts and external content. Cancel when selection changes. Provide region, window and screen capture, annotation, crop, redact, copy and save. Hide the launcher during capture. Add local OCR through Windows OCR or a compatible optional engine with language packs. Keep captures transient unless explicitly saved.

Add JSON formatting and validation, Base64, URL encoding, UUIDs, hashes, timestamps, color picker and HEX/RGB/HSL conversion. Let users operate on selected text or clipboard content explicitly.

Pass when a screenshot can be converted to editable text offline, a large PDF cannot freeze typing, and closing previews releases resources. Test malformed files and mixed-DPI capture.

### Phase 9 — Personalization and browser search

Expose light, dark, system and custom themes, a live editor, accent color, transparency, blur, font size, density, icons, position and animation preferences. Add accessible defaults, reset, theme import/export with validated data-only schemas and shortcut conflict handling. Support optional modifier remapping such as a Hyper Key with a reliable disable path.

Implement an optional browser companion using supported extension APIs and native messaging. Search permitted open tabs, bookmarks and history. Allow switching tabs and opening bookmarks. Request permissions separately, exclude private browsing by default and do not read browser credential stores. Include installation and removal instructions.

Pass when the launcher works with no browser component, theme changes persist, corrupted themes recover safely and revoking browser access removes those results.

### Phase 10 — Scripts, command chains and community extensions

Support user-created PowerShell, CMD and Python commands with explicit interpreter selection, typed arguments, environment controls, output, timeout and cancellation. Add a Run command and command chains with placeholders, ordered steps, conditional execution, error handling and a dry-run preview. Keep ordinary search text separate from executable input. Never concatenate untrusted search strings into shell code.

Design a versioned extension SDK and manifest for commands, lists, forms, actions, icons, settings, declared permissions and minimum app version. Run third-party code out of process with bounded IPC, cancellation and crash isolation. Enforce capabilities where possible. A separate process alone is not a security sandbox. Clearly label unrestricted plugins as trusted code and require explicit installation. Offer safe mode and immediate disable/remove.

Ship a local example extension, a project template, documentation and tests. Support offline package installation, integrity checks and an optional GitHub-hosted community catalog with explicit updates. Add optional GitHub and Spotify connectors using supported interfaces when available. Document account requirements, API limits and degraded behavior. Provide a simple local game as an optional SDK example. Do not assume compatibility with Raycast extensions.

Pass when a sample plugin registers and runs a command, a hung plugin is terminated without freezing search and a failed chain stops safely. Test with stubbed external services.

### Phase 11 — Offline dictation and translation

Integrate whisper.cpp in a worker for push-to-talk dictation. Add visible microphone state, cancel, transcription preview, punctuation, custom vocabulary or correction rules, reusable dictation styles and insertion into the previous app. No word cap. Release audio devices promptly and discard audio unless explicitly saved.

Support offline translation through Argos Translate or a compatible local runtime in an optional worker. Allow source detection, target selection, copy and replace. Build a model manager for import, explicit download, package size, license, checksums, hardware requirements and removal. State unsupported language pairs clearly.

Pass when installed packs work with the network blocked, denial of microphone access is handled and unloading workers returns the launcher to its idle budget.

### Phase 12 — Local AI, writing and screen context

Offer an optional Ollama loopback adapter and a llama.cpp worker. Start with text streaming, cancellation, model selection and clear setup for machines without models. Never load a model to open the launcher. Add Quick AI, persistent chat, reusable prompt presets, projects, model comparison and commands to rewrite, correct grammar, summarize, explain code, translate and draft replies. Show a preview before replacing selected text.

Add opt-in local memory and profile settings with inspect, edit, export, delete and temporary chat. Support user-selected files and explicit one-time screen or region context through OCR or a compatible multimodal model. Show what will be sent. Never continuously capture the screen or silently transmit clipboard content.

Offer optional OpenAI-compatible and custom provider adapters with user-supplied keys stored in Windows Credential Manager. Display model, destination, potential charges and data-sharing implications. Never fall back to a remote service automatically. Local use has no app-imposed credits. Do not promise hosted-model quality or speed on every device.

Pass when chat streams offline with a supported local model, Stop cancels work, a missing runtime does not affect launch and a network-blocked test confirms no cloud fallback.

### Phase 13 — AI tools, agents and automations

Connect AI to explicitly enabled launcher commands, extension tools and MCP servers. Support saved skills, reusable multistep workflows and optional scheduled local automations. Start with read-only tools. Validate structured arguments and enforce per-tool permissions, bounded steps, timeouts and cancellation outside the model. Treat file, webpage and tool content as untrusted data. Show the proposed target and effects before writes, external messages, script execution, installations or destructive actions. Never let model text authorize itself. Keep a local, redacted action history with clear controls.

Pass when an assistant can find a selected note and draft a summary, denied tools stay blocked and an injected instruction inside a document cannot initiate an action. Provide a global disable switch.

### Phase 14 — Synchronization and community sharing

Implement versioned export/import for settings, themes, aliases, snippets, quicklinks, layouts, notes, presets and workflows. Add optional folder-based sync compatible with user-managed Syncthing or an existing cloud folder. Support encrypted export using a maintained authenticated encryption library, atomic writes, stable IDs, deletion markers, conflict copies and restore previews. Never synchronize a live SQLite database. Exclude secrets, clipboard, history and AI memory by default. Never auto-enable imported scripts, extensions or automations.

Support shareable community packs for themes, snippets, quicklinks, prompts, dictation styles and commands. Offer optional local usage summaries with clear/reset controls and no uploads.

Pass when two offline profiles can exchange changes without losing concurrent edits, malformed imports cannot overwrite live data and a failed sync leaves a recoverable backup.

### Phase 15 — Release, testing and maintenance

Produce a reproducible self-contained Windows x64 portable ZIP and a per-user installer with clean uninstall. Test ARM64 where available. Include a version, license, third-party notices, checksums, release notes, screenshots from the real app, build instructions, troubleshooting, privacy details, accessibility notes, contribution guide and extension author guide. Document unsigned builds honestly. Do not assume a paid signing certificate, existing organization or publishing credentials.

Create Windows CI for restore, build, unit tests, integration tests, packaging and smoke tests. Keep performance qualification on a controlled reference machine. Prepare GitHub Releases artifacts without publishing them. Provide opt-in update checking, integrity verification and rollback guidance. Verify a clean offline launch after installation and preserve user data on upgrades.

Run the full regression matrix with a clean profile, a large profile, networking disabled, missing optional dependencies, high contrast, keyboard-only input, multiple monitors, sleep/resume and extension safe mode. Include all four performance gates in the release report with actual measurements, machine details, failures and remaining limitations.

## Release evidence

Record test commands, system configuration, measured results and remaining limitations for each build.

# Windows workflow comparison

See the [Beta 05 comparison across 76 workflows](RAYCAST-BETA05.md) for implemented features, gaps and verification limits.

The [Raycast for Windows overview](https://www.raycast.com/windows) and [Windows changelog](https://www.raycast.com/changelog/windows) inform these behavior-level checks. They are references for independent implementation. No binary extraction, proprietary assets or third-party extension compatibility is assumed. This is a comparison backlog.

| Workflow | Product phase | Local alternative to verify |
|---|---|---|
| Root search, actions and shortcuts | 1–3 | Stable selection, aliases and shortcuts |
| Files and conversions | 3–4 | Independent index, safe grammar, dated imports |
| Clipboard, text replacement, links, emoji | 4–5 | Optional encrypted capture and explicit insertion |
| Daily note, schedule, focus, widgets | 6 | Local readable content and floating windows |
| Window profiles and switching | 7 | Layout snapshots and undo |
| System commands, software and media | 7 | Consent and normal Windows controls |
| Screenshot text and developer commands | 8 | Local OCR with explicit context |
| Appearance, browser tabs and bookmarks | 9 | Theme editing and revocable companion |
| Extensions and app integrations | 10 | Local SDK with documented trust model |
| Dictation, rewriting and translation | 11 | User-managed offline models |
| Chat, writing, screen context and tools | 12–13 | Explicit models and permissions |
| Shared assets, backup and usage | 14–15 | Local export and opt-in transfer |

Hosted team administration, proprietary store access and paid service entitlements are not provided by this repository. No speed comparison with a competing installed product has been measured.

## What the free build covers

Checked the [official pricing table](https://www.raycast.com/pricing) and [clipboard manual](https://manual.raycast.com/clipboard-history) on 18 December 2026. A product plan is separate from feature availability on each platform.

| Feature | Raycast’s published individual plan | Lumen preview |
|---|---|---|
| Clipboard | Three months free, unlimited on Pro | Optional capture. Set Keep unpinned entries to Forever and Storage limit to Unlimited to remove both retention limits. Local storage still applies. |
| Themes | Custom themes in Pro | Presets and custom colors, type and spacing under Appearance |
| Dictation and translation | Included in Pro | Local engines with separate model installation. No Lumen usage fee. |
| Sync | Cloud Sync in Pro | Encrypted snapshots in a user-managed folder. Run on each device when ready. No hosted sync service. |
| AI | Raycast AI uses subscription credits | Run a local model without account credits. A separately selected remote provider may charge you. |

The Windows app and our launcher both have type filters for clipboard history. The Lumen gallery checks use generated content on an isolated desktop. Feature availability, visual quality and task speed are separate questions. Comparisons here describe the controls and cost model, with no claim of performance superiority.

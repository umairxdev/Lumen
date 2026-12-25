# Clipboard History

Open the launcher, search for **Clipboard History** and press Enter. To assign a dedicated shortcut, go to Settings → Clipboard History → Shortcuts or use Ctrl+K on the result. History starts off. Enable it to store new copies on this computer.

![Clipboard with the content picker open](screenshots/Clipboard-Types.png)

## Finding an entry

**Ctrl+P** opens the filter picker. Left and Right switch between Type, App and Date. Use Up, Down and Enter to apply a filter, or press Ctrl+1 through Ctrl+8 to choose All Types, Text, Images, Files, Links, Emails, Colors or Pinned. **Ctrl+Shift+P** goes straight to recent apps. **Ctrl+D** selects a date range. Remove a filter using its ×. Esc closes the picker, clears an active search or selection, then returns to the launcher.

![Combined app and date filters](screenshots/Clipboard-Filters.png)

Search includes entry text, custom names, source process names and recognized text. Terms can occur in different fields. The app picker shows up to 16 different processes in the latest 256 copies. It matches an exact process name. Use `from:` for partial names and older entries.

| Search | What it finds |
|---|---|
| `from:"Visual Studio" "release notes"` | A quoted phrase from an app with spaces in its name |
| `is:pinned type:links` | Pinned links |
| `is:ocr schedule` | Images with recognized text matching the query |
| `is:rich is:unpinned` | Unpinned entries with HTML or RTF |
| `on:yesterday` | Copies made yesterday, using the local calendar |
| `since:2026-04-01 before:2026-05-01` | Copies made during April. The first date is included and the end date is excluded |

Clipboard History stays open when you switch to Notes or another app. Return from the taskbar or run Clipboard History again to continue with the same search and selection. Use the close button or Alt+F4 to close it.

Type while browsing the list or preview to filter the history and select the first match. Click any row to select it. Ctrl+click selects individual entries and Shift+click selects a range.

The list keeps pins above the timeline. Use Up and Down to select, Page Up or Page Down to move by seven entries, and Ctrl+Page Up or Ctrl+Page Down to change pages of 100 items.

![Selected image and its details](screenshots/Clipboard-Images.png)

## Using an entry

Hover over an entry to reveal its copy button. The footer briefly confirms a successful copy. For a color, select the HEX or RGB value in the preview to copy that format. A narrow window shows the list on its own. Widen it to bring back the preview.

![Color preview in the Glacier theme](screenshots/Clipboard-Glacier.png)

- Double-click a row or press Ctrl+Enter to copy it. Ctrl+C copies selected text in the search box or preview, or the selected entry if no text is highlighted. Copying keeps the window open, including when you combine entries or transform a copy.
- Enter follows your preference in Clipboard History settings. By default, it pastes to the previous app when Lumen can verify the destination. Switching away clears the paste destination, so Enter then copies. To paste into a different app, focus its text field and invoke Clipboard History from there. Both actions replace the Windows clipboard.
- Ctrl+Shift+V pastes plain text or file paths. If a source supplied HTML or RTF together with its Unicode text, Paste as lets you choose one of those representations. Grouped files stay together. File contents are never copied into history.
- Ctrl+K or a right-click shows the actions for the selected item. Ctrl+Period pins or unpins, Ctrl+E renames, Ctrl+N saves a note, and Ctrl+S exports. You can edit text, create a snippet, convert colors or review a clip for AI context. Nothing is sent automatically.
- Image actions read text using Windows OCR, extract QR text using ZXing.Net or save the PNG. Extracted links are copied as text. They never open automatically. Optional background OCR applies only to future images. Detailed recognition enlarges small inputs and allows larger images. Accuracy depends on the input and installed Windows languages.
- Bind the **Paste Sequentially** command to step from the newest copy to older copies. A new copy, a timeout, or **Reset Paste Sequence** restarts the sequence. The order is independent of pinning. **New line after each text item** is optional. It modifies the outgoing text, leaving the original intact. It updates supported [Windows HTML offsets](https://learn.microsoft.com/en-us/windows/win32/dataxchg/html-clipboard-format) and [RTF line breaks](https://learn.microsoft.com/en-us/openspecs/exchange_server_protocols/ms-oxrtfex/1e44fa4c-3ea3-402c-8b21-fb19a617e43b). Malformed rich formats can fall back to plain text. Images and files stay unchanged.
- Ctrl+X deletes the current entry after confirmation. Ctrl+Shift+X opens deletion by time range. Deleting all pins requires the explicit option. This does not clear the Windows clipboard or other clipboard managers.

## Transform a copy

Select text, a link, a color, an email address or a file group and press **Ctrl+T**. Type a format or use the arrow keys to preview it. You can turn lines into a checklist, remove common link trackers, format JSON or extract filenames without opening the files. Press Enter for the primary action, Ctrl+Enter to copy or Ctrl+Shift+Enter to paste into the previous app when available.

**Ctrl+E** inside the transformation view edits a short plain-text result for this transfer only. Esc discards edits. Esc again restores the original history search and selection. The saved entry stays unchanged.

![Checklist preview in Clipboard History](screenshots/Clipboard-Transform.png)

## Privacy and limits

Choose **Exclude source app** in Ctrl+K to stop saving future copies from that process. In Settings → Clipboard History → History you can review exclusions, see separate counts and sizes for regular and pinned content, and preview a time range before deleting entries. If the history changes during review, check the updated count and confirm again.

![Clipboard storage and capture preferences](screenshots/Clipboard-Storage.png)

Ctrl+, opens the Clipboard History settings. Pause before copying sensitive material. Disable capture or edit the list of excluded apps by process name or executable. Lumen checks known private formats, skips unidentifiable owners and excludes its own replayed clips. Some apps provide no trustworthy password or sensitive-data signal. A secret may still be recorded.

Windows account encryption protects payloads, recognized text, source names and custom names at rest. Timing, pin state and counts are stored as metadata. Deduplication uses a keyed digest. Small previews also have an encrypted, rebuildable cache. Lumen uses [Windows DPAPI](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata) for the originals and the separate cache key. [AES-GCM](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm.encrypt?view=net-10.0) protects each cache value with a fresh 12-byte random nonce and a 16-byte tag. Decrypted summaries are retained only while browsing, up to 16,384 items or two million characters. Entries outside this window remain searchable. Older profiles may be slower on first search while encrypted previews are built. Notes and explicit text exports are unencrypted. The app never renders captured HTML as a webpage.

Retention and storage limits default to unlimited. Limits apply to unpinned payloads and encrypted summaries, excluding database overhead. Checks run on new copies and limit changes. Older pinned items can therefore exceed the budget. The app stores supported text, HTML, RTF, PNG, bitmap and file references. Proprietary object formats and every Windows clipboard format are outside this implementation.

## Selecting more than one entry

Use Shift+Up or Shift+Down to extend a range. Ctrl+click also works for separate rows on the current page. Press Enter to review the combined text in display order. Choose the separator and direction, then Copy or Paste. Files contribute their paths and images require recognized text. Each combination is limited to 16,777,216 characters to keep the preview responsive. Esc clears selection. Ctrl+K also offers pin, unpin and confirmed delete. A missing entry cancels the whole batch.

F3 opens a larger preview for a single selection. Click an image or press Enter to switch between fit and actual size. An explicit browser action for an HTTP or HTTPS link is hidden in strict offline mode. No address is loaded for a thumbnail.


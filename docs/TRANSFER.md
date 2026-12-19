# Backups, folder sync and sharing

Use Ctrl+, → Backup & Sync or type **backup and sync** in the launcher. Everything here is opt-in. No Lumen account, server or background monitoring is involved.

## Personal backups

1. Choose **Create encrypted backup** and enter a unique passphrase of at least 12 characters twice. Keep the passphrase separately. There is no recovery key.
2. Choose a local destination for the `.lumenbackup` file.
3. On another installation, choose **Import a backup or pack**. Enter the same passphrase and inspect the changes. Click an item to see its old and new content. Cancel leaves your data in place.

A personal snapshot includes the current theme, note preferences, command aliases and pins, snippets, quicklinks, window layouts, active notes, custom writing prompts, dictation styles, command workflows and AI skills. File pins, shortcut registrations, machine permissions, index locations, scripts, extensions, installed models, servers, calendars, credentials, AI memory, conversations and clipboard or usage history stay local. Notes in Trash and old note revisions stay local. Text you wrote in a note, snippet, URL, prompt or workflow can itself contain secrets. Review the scope before moving a backup.

Imports merge items by stable ID. Existing items absent from the archive remain. Updated or imported workflows and skills are disabled, and incoming data cannot schedule them. A full local recovery copy can also remove items added since that snapshot. Removed notes move to Trash. See the [restore preview](screenshots/ImportPreview.png).

## Exchange between computers

Use a dedicated local folder managed by your existing sync service, Syncthing or a removable drive. Keep all snapshots available offline. Do not point any sync service at the live Lumen profile.

1. On the first PC, choose Sync with a folder. Choose the folder, enter the passphrase twice, review changes and confirm. Each profile writes its own encrypted `.lumensync` file.
2. Let the files reach the second PC. Run the same command there with the same passphrase. Inspect the proposed changes and choose **Sync now**.
3. Run sync on the first PC again to receive changes made elsewhere. Run it explicitly on each computer after edits. Your sync provider handles transport and its own network access.

The last folder and a separate versioned snapshot for that folder are stored under Windows account protection. No passphrase is saved. A snapshot carries per-item version vectors and deletion markers, so changing the system clock does not select a winner. An edit concurrent with a deletion stays visible. Competing edits are resolved consistently across profiles. Extra versions are saved as conflict copies. For single-value preferences, the alternate values can be viewed under Recovery copies. If different items request the same keyword, resolve the duplicate before importing. A changed folder invalidates a preview. If publication fails after the local commit, review sync again to deliver the already saved changes.

## Community packs

A `.lumenpack` is **readable JSON**. Choose which theme, snippets, HTTPS or approved Windows settings links, prompts, voice styles, skills and workflows to include. No items start selected. Preview the values, including URL parameters and workflow arguments. Saving a file does not publish it. Use the [extension SDK](EXTENSIONS.md) for executable packages. Only run programs you trust.

## Storage and recovery

The version-one encrypted envelope uses [AES-256-GCM](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm.encrypt?view=net-10.0) with a fresh 12-byte nonce, 16-byte tag and authenticated header. Each file uses a random 16-byte salt with [PBKDF2-HMAC-SHA256](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.rfc2898derivebytes.pbkdf2?view=net-10.0) and [600,000 iterations](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html). Backups and folder snapshots require encryption. Snapshot limits are 64 MiB of JSON per device, 100,000 entries per snapshot, 64 files and 128 MiB per folder scan. These bounds protect the desktop process from excessive input.

The recovery folder contains Windows-account-protected `.lumenlocal` files. An import journal coordinates atomic file replacement with a SQLite transaction. If startup recovery fails, keep the whole profile intact, including the journal, check disk space and permissions and try again. Local protection cannot defend against malware running as the same user. Copies in a remote sync service may outlive local deletion.

The data-exchange tests in `tests/ExchangeChecks.cs` use two isolated local profiles, altered input, an interrupted file commit and a simulated crash. Tests do not verify a particular cloud provider, network transport, device failure or other Windows accounts.

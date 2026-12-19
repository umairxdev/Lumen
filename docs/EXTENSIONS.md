# Lumen commands and extension SDK v1

## Run a command

Open **Scripts and Extensions**. Use **Ctrl+N** and choose **Add a local script**. Select a local .ps1, .cmd or .py file. Lumen detects its interpreter. Set a timeout and use **Add input** to define labels, variable names, types, defaults and required values. A private copy is installed when you explicitly trust it. Edit the original and reinstall if you want a new version. For a packaged command choose **Install extension**. Assign shortcuts and pins in root search. **Run Command** opens the picker. The command form offers a dry run, review, Run, Stop and result actions. Closing cancels the current worker.

**Link Kit** works offline. Choose Clean Link and Format Markdown, paste an HTTP or HTTPS address and optionally enter a title. Pick the cleaned address, Markdown link, domain or original. Review the result before using it. Removing tracking parameters can break signed links. Remove URL Tracking returns a single text result for workflows and approved AI tools.

**Ask AI** opens a review of the selected command or workflow result. Remove sensitive text, choose Open Quick AI and type a request. Ctrl+R previews the request and Ctrl+Enter sends it to the selected model. Use result lets you review an answer and return it to the output field without running the command again. The extension receives no model access. Ctrl+K offers Dry run and any available paste action.

## Trust

Only install reviewed code from a trusted source. Packages are executable code with the current user's permissions. Declared permissions communicate intent and enable host checks. The host rejects network-declaring extensions in strict offline mode. There is no OS sandbox. Code could make undeclared network requests, access files, spawn processes or change system state. Local checksums detect accidental changes. They do not establish the author's identity or defend against another program already running as you.

Use **Disable extensions** from the tray or turn on **Settings → Extensions → Safe mode** to cancel managed runs and hide their commands. Start a fresh process with `Lumen.exe --safe-mode` if startup settings are broken. To remove a package choose Remove. Lumen removes only its managed files. Stop requests terminate the managed process and its current descendants where possible. Separate processes or changes already made by unrestricted code may survive.

## Create a package

1. Copy [the Python template](../extensions/template) or [the PowerShell example](../extensions/hello). Use a distinct ID and set version and minimum release. Lumen reads a UTF-8 JSON manifest named lumen.json at the ZIP root.
2. Put the manifest and all referenced scripts in a flat ZIP. Use simple filename stems beginning with an ASCII letter. Rename the ZIP to .lumenx. Total size and uncompressed payload are limited to 16 MiB. Use `./build.ps1 examples` from the repository root to build Text Kitchen, Link Kit, Bit Garden and the template in artifacts/extensions. Check the displayed SHA-256 digest independently.
3. Install and run Say Hello or Change Letter Case to inspect single results and choice lists. Bit Garden is an original local puzzle. Water beds by entering a sequence of digits 1–9, with 1 in the upper left. Each move flips the chosen bed and orthogonal neighbors. Make all nine circles solid. No service is needed.

Manifest field names are case sensitive. See [the working manifest](../extensions/hello/lumen.json).

| Field | Values |
|---|---|
| Api | 1 |
| Id and command Id | An ASCII letter, then letters, digits, hyphens or underscores. Up to 64 characters |
| Name, Version, MinimumApp | Visible title and numeric versions |
| Permissions | Include unrestricted. Optional network, clipboard, files, tools |
| Commands | 1–64 entries with Id, Name, File, Runtime and Inputs |
| Runtime | powershell, cmd, python, native. Use ps1, cmd, py or exe respectively |
| Icon | terminal, text, tools or game |
| Actions | copy or paste on user request. Default is copy |
| Timeout | 1–300 seconds, default 15 |
| Output | text by default, or list |
| Inputs and optional Settings | Each supports up to 16 fields with Name, Label, Type, Default, Required and Options |
| Type | text, integer, flag, choice or file. A choice requires an Options array of strings |

Lumen invokes system Windows PowerShell without profiles, normal execution policy, CMD without AutoRun or delayed expansion, or the explicitly selected Python interpreter in isolated UTF-8 mode. The default environment passes core Windows folders, a minimal PATH and Lumen request values. Full inheritance is opt-in and may expose secrets. Settings are local unencrypted preferences for non-secret data. Avoid reading unrelated environment variables.

The host sends a single UTF-8 JSON line on stdin and closes input. For example

```json
{"api":1,"command":"greet","arguments":{"name":"Alex"},"settings":{"greeting":"Hello"},"offline":true}
```

Fields also appear as LUMEN_ARG_name and LUMEN_SETTING_greeting. LUMEN_COMMAND identifies the command and LUMEN_OFFLINE is 1 or 0. Never evaluate arguments as code, interpolate untrusted input in CMD or forward untrusted data to another interpreter. Use Python or PowerShell for data transformations. Scripts should avoid writing files into the package folder. Integrity checks reject additions there.

Return UTF-8 text on stdout. For a list write one JSON object, for example

```json
{"Text":"Select a result","Items":[{"Title":"Greeting","Subtitle":"Text","Value":"Hello"}]}
```

Exit 0 on success. The host bounds stdout at 262,144 UTF-16 characters and stderr at 32,768. Lists are limited to 200 entries. A nonzero exit displays a short error. Do not include secrets in errors. Logs do not receive command output.

## Workflows

Open **Scripts and Extensions** with at least one available extension command. Use **Ctrl+N** and choose **Create workflow**. Name it, then open **Workflow** to add any values you want to supply each time it runs. You can use text, files, integers, flags and menus of choices.

Use **Ctrl+N** to add a step. Choose a command and fill in its fields. Press **Ctrl+I** in a field to insert a workflow input or the previous result. You can also type `{input:text}` for an input named text or `{previous}` for the last output. Substitution runs once, so data containing braces stays literal. The first step sees success. Each step can require success, require failure, or run unconditionally. A failure stops the chain unless you enable **Continue on error**. Error text is never injected into later commands.

Use **Alt+Up** or **Alt+Down** to reorder the current step. **Ctrl+D** duplicates it. **Ctrl+P** previews the plan and **Ctrl+Enter** starts the save process. Review enabled workflows before saving. Disabled drafts stay out of search. You can inspect the actual inputs in a dry run before execution. Lumen checks any known values before the first command and checks results used by later commands as they become available. Workflows have a 16-step and ten-minute safety limit.

## Community catalog and optional connectors

In Settings, disable strict offline mode only if you want online tools. Open the GitHub catalog in Scripts and Extensions, enter an HTTPS raw.githubusercontent.com URL and choose Refresh. No default catalog is contacted. A UTF-8 JSON catalog uses Api 1 and Packages, an array of objects with Id, Name, Version, License, Url and Sha256. URLs must point directly to files on raw.githubusercontent.com. Refresh and Download are separate actions. The package hash, ID and version must match before installation review. Compare the license and hash with the author. A compromised catalog can alter both a package and its hash. Replacing an installed ID requires explicit trust. Review added permissions and removed commands. Settings reset by default. Keep compatible settings transfers listed fields with matching names, types and valid values. Environment sharing requires a separate choice. Disabled packages stay disabled.

**GitHub Search** calls [GitHub's public search endpoint](https://docs.github.com/en/rest/search/search#search-repositories) only on submission. GitHub receives the query and network metadata. Choose repositories, issues or pull requests. Scope issues to a project with `repo:dotnet/runtime is:open`. Lumen returns up to 25 public results and reports rate limits. There is no private repository access.

**Spotify Controls** uses [Windows system media sessions](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager) on demand. An active Spotify desktop session is required. Playback and account restrictions are determined by Spotify. Unsupported player IDs or denied playback controls are reported as unavailable. Lumen does not receive your account credentials or call the Spotify Web API.

The SDK is original. Packages for other launchers require porting.

# Contributing to Lumen

Use the source checkout on Windows x64. Install .NET SDK 10.0.405 as pinned in `global.json`, or put the matching SDK under `.tools/dotnet`. The first restore uses NuGet. Run from the repository root in Windows PowerShell. Build output stays in `bin`, `obj` and `artifacts`.

```powershell
./build.ps1 restore
./build.ps1 build
./build.ps1 test
$env:LUMEN_ISOLATED_UI = '1'
./build.ps1 gallery
./build.ps1 run
```

The gallery creates a synthetic profile and captures the actual WPF views. The isolation flag places the test windows on a separate Windows desktop. The run command opens the normal launcher. Quit any earlier instance if you need to test a changed executable. For targeted tests use `./build.ps1 test -Options clipboard` or `./build.ps1 test -Options notes`. Use `node tests/browser.mjs` for the companion. Optional integration suites require the local runtimes, models and environment described in the engineering log.

## Make a change

- Keep portable calculations and ranking in Core. Keep Shell integration, clipboard handling and native entry points in Windows. Desktop owns WPF views and interaction. Heavy media and browser work have separate executables.
- Follow `docs/PRODUCT.md` and `docs/CHECKLIST.md` in the source tree. Add tests for cancellation, stale results, malformed inputs and keyboard use where applicable. Prototype with synthetic data, especially for clips, notes and model prompts.
- Check the light and dark themes, compact displays, focus order and Escape behavior. Prefer an action under Ctrl + K over another persistent toolbar. Never trigger network, destructive system commands or a real message while testing.
- Keep model binaries, local profiles, test secrets and build output out of source control. Include permission and license changes with new dependencies. Use the [extension guide](docs/EXTENSIONS.md) for optional commands.

## Build the packages

Use WiX 5.0.2. Pick a fresh destination for each package build. `verify` checks the release files, extracts the MSI administratively and uses isolated startup profiles. It does not register or uninstall an app on a developer machine.

```powershell
dotnet tool install wix --version 5.0.2 --tool-path .tools/wix --allow-roll-forward
./build.ps1 package -Options artifacts/local-01
./build.ps1 verify -Options artifacts/local-01
```

The app directory contains the self-contained binary. The files directory contains the unsigned MSI, portable ZIP, release manifest and checksums. See [release notes](docs/RELEASE.md) for verification and rollback. Registered installation tests belong on a disposable Windows runner.

## Measure

```powershell
./build.ps1 bench -Options clipboard,2500
./build.ps1 bench -Options 100000
./build.ps1 bench -Options 1000000
$env:LUMEN_ISOLATED_UI = '1'
./build.ps1 matrix -Options 300
```

Keep raw results from prior runs before reusing fixture directories. Report hardware, load, dataset, failures and percentiles. Distinguish WPF render callbacks from presentation. Record unresolved failures and reproduction commands. Changes should include a short explanation of the behavior, tests run, known gaps and screenshots when the UI changes.

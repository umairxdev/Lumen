# Measurements

Release, no debugger, Windows 11 Pro 10.0.21996 x64, i7-9850H (6 cores), 16 GB, 3840×2160 at reported 59 Hz, Balanced, SDK 10.0.405. This is an interactive development machine. Power, background workload and presentation are uncontrolled.

The probe posts WM_HOTKEY into the real WPF window and checks focus, selected ID and realized title at CompositionTarget.Rendering. This excludes global key handling and display presentation. The self-sampler counts unshared resident pages via QueryWorkingSet and includes its own overhead. CPU is process time divided by elapsed time and logical processors. Columns are milliseconds, bytes, percent, handles and threads. No GC or trimming.

## Phase 1

`./build.ps1 probe -Options 200,10,phase1` measured 200 opens (187 apps, cold discovery excluded). Before caching, p50 64.332, p95 105.823, p99 126.347, max 174.553 ms, 0 invalid. This proxy failed. 10 samples each after 5 s warmup gave 66.30 / 66.84 MB hidden mean / peak private working set and 68.05 / 68.80 MB visible. Average CPU 0.064% hidden and 0.167% visible. Private bytes, threads and handles in phase1.csv. Not a five-minute run.

Stage timestamps in artifacts/profile/stages.csv implicated rebuilding rows on every open. A 32-open A/B found similar native-chrome and transparent timings after caching so the original rounded panel remains.

| Gate | State | Missing proof |
|---|---|---|
| Warm open p95 < 50 ms | unverified | Input to presented frame |
| Query p95 < 30 ms | unverified | Correct current query presented |
| Idle private working set < 100 MB | unverified | Full matrix |
| Idle CPU < 0.5% | unverified | Five minutes per state |

A proxy miss is tracked even when the corresponding end-to-end gate is unverified.
`./build.ps1 probe -Options 200,0,warm` after caching measured p50 32.888, p95 47.363, p99 64.345, max 75.270 ms, zero invalid frames. See warm.csv.

## Phase 2

`./build.ps1 test -Options local` scored 500 apps + 1,000 commands with 1,000 edits (ten repeated queries). Ranking alone took p50 0.178, p95 0.335, p99 0.566, max 7.369 ms. This excludes input, presentation and files.

## Phase 3

`./build.ps1 bench -Options 100000` and `./build.ps1 bench -Options 1000000` build synthetic metadata and write per-edit CSV in artifacts/fixture-COUNT. Seed 73291 plus run number. Fixtures include 500 apps, 1,000 commands, repeated filenames, three directory depths, Arabic, Japanese, Cyrillic, accents, transpositions, short prefixes and misses. The first generator reused identical paths, caught by the count assertion. Folders now rotate every eleven entries. A duplicate-name assertion originally assumed insertion order (62 failures/run). Stable ID ordering decides ties within top K. Expected IDs now reflect that rule.

| Rows | Index s | Bytes excluding WAL | Mixed p95 ms (3 runs) | File p95 ms (3 runs) | Wrong IDs |
|---|---:|---:|---|---|---:|
| 100,000 | 11.61 | 33,157,120 | 4.326 / 4.247 / 4.348 | 4.978 / 4.463 / 4.562 | 0/3000 |
| 1,000,000 | 112.45 | 329,383,936 | 6.423 / 6.176 / 7.017 | 9.538 / 7.737 / 8.677 | 0/3000 |

These are metadata insertion and sequential provider timings, excluding real filesystem walks and UI. See CSV summaries. Repeating reuses the same index. Use a fresh artifacts folder for first indexing. Interactive probes with auto-sizing and many WPF runs showed expensive layout and invalid intermediate frames. Changed the outer HWND to a fixed size with variable inner content, limited row drawings to realized items, and replaced expensive blur with a layered shadow. A frame must contain the expected drawn title and final generation or a visible no-results message for an expected miss. The 64-edit pre-change probe reached 157.537 ms mixed p95. Subsequent full measurements use `./build.ps1 matrix -Options 300` with a copy of the phase 3 binaries, synthetic app catalogs and existing fixture databases. Windows presentation traces are still needed.

### WPF proxy and idle results

See [100k](100000-ui.txt) and [1m](1000000-ui.txt) for per-run p50, p95, p99, worst and invalid counts, and [100k](100000-core.txt) / [1m](1000000-core.txt) for provider-only results. 1,200 activations and 6,000 edit cases across both fixtures with zero invalid final frames. The text is assigned to the actual WPF input. This excludes keyboard delivery. 100k p95 open range 39.048–42.232 ms, mixed 22.641–30.577, file 22.014–32.406. Million p95 open 42.479–53.874, mixed 26.564–48.011, file 26.032–52.165 ms. Both proxies failed in some runs. Concurrent development and variable CPU load occurred during these tests. The suite did not measure actual presentation.

After 500 additional toggles, 300 hidden samples averaged 62,532,048 private resident bytes, 76,439,552 peak, 129,262,988 mean private bytes, 150,384,640 peak, 0.295% mean CPU, 7.455% peak, 963 mean handles (1008 peak), 25 mean threads (30 peak). Visible sampling lost focus and the script correctly rejected the run. See idle-incomplete.csv. These measurements apply to the phase 3 build, before optional features were added.

### Glass and browser build

The first 96-edit spot check failed on 7 mixed cases. Notes starting with “notes ” suppressed matching filenames. Searching now asks both providers. The new About Windows command also outranked atlas0000010.txt for “a”. Both benchmarks now include Windows commands alongside the 500 apps and 1,000 synthetic commands. The expected top ID for “a” is system:About Windows. “at” and “atl” still require the original file. No cases were dropped. The provider uses a warm serialized reader, SQLite cancellation, and a bounded prefix cache invalidated by updates. Application-level timing continues to include both providers.

- Release provider tests passed 3,000 cases per index. 100k mixed p95 3.947 / 3.445 / 3.086 ms, file p95 4.013 / 3.769 / 3.392 ms. Million mixed p95 5.857 / 4.860 / 6.530 ms, file 8.256 / 7.444 / 14.006 ms.
- A synchronous WPF backdrop resize cost as much as 80 ms between preparing rows and assigning the list. Replaced the second WPF target with a native surface. Isolated 192-edit comparisons after this change found zero incorrect selections. With glass, open/mixed/file p95 was 28.681 / 54.885 / 48.882 ms. With solid, 20.310 / 69.531 / 73.920 ms. Workload variance is substantial. Glass remains enabled where supported. Subsequent changes cache static labels, reduce property updates and resolve list layout when results arrive.
- To avoid disturbing current desktop input, set $env:LUMEN_ISOLATED_UI='1' before ./build.ps1 matrix -Options 300. This uses temporary Windows desktop objects without switching the interactive desktop. The extra isolation changes rendering conditions. These data cannot qualify interactive presentation. Omit the variable for an interactive run. The proxy posts the hotkey message to the registered ID. Real key delivery is checked separately by the interactive demo.


### Full phase 9 retest

The isolated matrix used SDK 10.0.405 Release on the same development machine. [Summaries](phase9-ui.txt) cover three runs on 100k, three on 1m, and another 500 activations with idle profiling. [Samples](phase9-idle.csv) include 300 seconds each hidden and visible with a 5-second warmup. All 1,700 activations and 6,000 selections had valid content. This test predates the clipboard browser and extension work.

| Gate | Observation | Status for this build |
|---|---|---|
| Warm open p95 <50 ms | 17.086–48.212 ms in six UI proxy runs | Unverified presentation |
| Local search p95 <30 ms | 37.906–64.095 ms mixed, 40.413–55.266 ms file | Failed proxy, unverified presentation |
| Private working set <100 MB | Mean/peak 59.41/60.03 MB hidden, 56.61/61.19 MB visible | Passed in measured base profile |
| CPU <0.5% average | 0.098% hidden, 0.176% visible | Passed in measured base profile |

Only the tested process was resident for this profile. The existing interactive instance ran separately under its own profile. No optional worker was active. The 500-cycle check used the regular app catalog and no file roots. The matrix has yet to cover resident optional processes and real presentation. Data include concurrent development load and should not be used as an interactive release claim.


## 18 December · expanded catalog and text drawing

The ranking benchmark now includes built-ins, including the Quick AI prompts. It retains all 500 app entries, 1,000 commands, seed 73291 and both file indexes. Six thousand offline ranking checks passed. The launcher uses fixed result slots, precomputed glyph metrics for simple Latin labels and WPF shaping for international and truncated labels. A draw now has to match the selected row object as well as its title. Per-row drawing counters are enabled only in the probe.

The Release run used the same Windows development machine and isolated desktop. The measurement snapshot predates integration of tool permissions and folder sync. Concurrent system load varied substantially. All 1,700 opens and 6,000 query selections were valid. [Run summaries](phase13-ui.txt) include medians, p95, p99, worst and failures. [Idle samples](phase13-idle.csv) include threads, handles, private bytes, CPU and private working set after 500 cycles.

| Gate | Observed | Result |
|---|---|---|
| Warm open below 50 ms p95 | 16.244–78.137 ms across the six full UI runs | Failed proxy, presentation unverified |
| Search below 30 ms p95 | Mixed 37.459–80.559 ms, file 37.690–82.434 ms | Failed proxy, presentation unverified |
| Private working set below 100 MB | Hidden mean/peak 52.19/60.66 MB, visible 41.54/45.16 MB | Passed in the measured base profile |
| Machine CPU below 0.5% on average | Hidden 0.172%, visible 0.293% over 300 samples each | Passed in the measured base profile |

Private bytes peaked at 127.34 MB and are reported separately from the private working set. No optional helper was resident in the base profile. Test command after both fixture runs was `$env:LUMEN_ISOLATED_UI='1'; ./build.ps1 matrix -Options 300`. For individual stages, use `python scripts/analyze.py artifacts/fixture-100000 ui1`. On that run, p95 sourcing was 22.01 ms, binding 5.19 ms, from binding to the rendering event 29.23 ms, of which row drawing itself had p95 6.15 ms. These are individual distributions and cannot be added. One short run below 30 ms failed to generalize. Further work should target provider and layout scheduling. Display presentation remains unverified.


## 19 December · clipboard history

See [clipboard provider measurements](clipboard.md) for encrypted search, repeats, first-query variation and SQLite checkpoint behavior at 2,500 and 10,000 copies. The launcher release gates remain separate.

## Beta 05 · packaged x64, 100,000 indexed items

All four runs used a separate Windows desktop. The first overlapped with local inference and packaging, the second with gallery tests and packaging, and the third with release work. The last repeated run3.csv after those jobs finished. Background activity on this PC remained uncontrolled. Times in milliseconds end at the WPF rendering callback. Actual display timing remains unverified.

```
Run 1
open n=200 invalid=0 median=45.361 p95=96.448 p99=162.417 worst=200.671
mixed n=563 invalid=0 median=25.418 p95=104.136 p99=213.546 worst=801.466
file n=437 invalid=0 median=28.946 p95=106.301 p99=162.861 worst=203.234
Run 2
open n=200 invalid=0 median=31.983 p95=110.095 p99=143.298 worst=187.368
mixed n=563 invalid=0 median=21.035 p95=60.657 p99=97.913 worst=360.83
file n=437 invalid=0 median=24.297 p95=65.907 p99=96.621 worst=116.521
Run 3
open n=200 invalid=0 median=11.194 p95=24.654 p99=42.451 worst=491.636
mixed n=563 invalid=0 median=11.248 p95=41.615 p99=67.776 worst=153.969
file n=437 invalid=0 median=14.812 p95=49.368 p99=77.104 worst=102.173
Run alone
open n=200 invalid=0 median=17.665 p95=40.098 p99=62.887 worst=319.966
mixed n=563 invalid=0 median=12.709 p95=44.44 p99=77.625 worst=221.006
file n=437 invalid=0 median=14.421 p95=44.418 p99=64.176 worst=123.372
```

All 800 opens and 4,000 edits returned current results. The standalone opening proxy met the 50 ms p95 goal, while both search proxies missed 30 ms. Raw samples and stage data are under artifacts/fixture-100000/beta05-*.csv.

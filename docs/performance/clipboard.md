# Clipboard search on Windows 11 x64

Measured on 19 December 2026 on the development PC described in [the launcher measurements](README.md). These figures time the encrypted history provider separately from WPF, global shortcuts and transfer into other programs. There is no comparison run of another launcher.

```powershell
./build.ps1 bench -Options clipboard,2500
./build.ps1 bench -Options clipboard,10000
```

Each run creates an independent temporary Windows account-protected history. The entries are unique synthetic text and links from two artificial sources. The benchmark never reads the real clipboard. It closes the writer and reopens the database, then checks counts for the first 101 results, the next page, links and an older text match. Consequently the first text match has already accessed some rows. This is neither a cold operating system boot nor a measurement of physical disk access alone.

## Results in milliseconds

First page and first text query have **one observation each**. The repeat columns give median and nearest-rank p95 from 20 observations. The links lead to raw CSV files. CPU load varied during development.

| Change | Entries | First page | First text | Repeated miss | Repeated older match |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Original protected lookups](clipboard-2500-20261219-053220.csv) | 2,500 | 124.58 | 1,709.29 | 380.04 / 864.67 | 457.56 / 605.20 |
| [Encrypted previews](clipboard-2500-20261219-053410.csv) | 2,500 | 8.37 | 15.93 | 4.76 / 5.49 | 5.16 / 6.59 |
| [Encrypted previews](clipboard-10000-20261219-053441.csv) | 10,000 | 9.30 | 159.04 | 23.46 / 25.88 | 21.86 / 28.27 |
| [Checkpoint correction](clipboard-2500-20261219-053642.csv) | 2,500 | 12.53 | 14.90 | 5.38 / 12.15 | 6.50 / 9.87 |
| [Ordered browsing cache](clipboard-10000-20261219-053800.csv) | 10,000 | 19.89 | 507.51 | 4.93 / 10.16 | 5.48 / 7.60 |

The ordered cache was cleared and prepared before the repeat measurements. Preparing 10,000 summaries took 158.08 ms across 81 batches without the normal UI gaps. The app paces the work while the browser is open. Newly opened large histories, legacy rows with missing previews and large payloads can still take much longer than repeated lookups. These samples do not establish a latency guarantee.

Database maintenance changed too. The writer now consumes the complete SQLite result for each insert and uses bounded checkpoint settings. The largest write-ahead log observed while sampling every 25 copies was 2,175,392 bytes for 2,500 entries and 2,167,152 bytes for 10,000 entries after the fix. These samples are not hard limits on file size.

See [clipboard privacy and controls](../CLIPBOARD.md) for cache lifetime and storage details. The next performance checks are repeated first searches after reopening, interruption by new copies, large rich text, long image OCR and WPF rendering under load.

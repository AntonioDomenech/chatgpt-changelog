# How it works

## Inputs

On Windows the program asks the current user's package registry for `OpenAI.Codex_2p2nqsd0c76g0`. It selects the highest readable numeric package version with `app/resources/app.asar`. It checks the package again after the scan so a concurrent Store update will not mix two builds.

For the optional deployment table it calls the Windows copy of `wevtutil.exe` with a fixed, local query. It requests up to 500 recent Event 400 records from the AppX deployment log for ChatGPT or Codex within 30 days. It filters by package family again and retains just the earliest observed local day per version. Stored captures can retain older dates. A registration or repair can produce another event. Missing permissions or unavailable logs do not block comparison.

## Extraction

1. Hash the complete `app.asar` and, if present, `webview.asar` with SHA-256. Parse their Chromium pickle headers and JSON directories. Read packed UTF-8 JS and MJS files directly. Skip links, unpacked files and duplicate byte ranges. No script is executed or extracted to disk.
2. Match literal `id` or `messageId` fields followed by `defaultMessage`, optionally with a literal description in between. Decode common JavaScript escapes. Skip dynamic expressions, concatenations and interpolated templates. Keep distinct variants per archive and ID in ordinal order. `desktop/` and `view/` distinguish archives.
3. Read recognizable settings records with a section, ID and title. Capture literal title and description references where available. For indirect titles a unique property name must also agree with the area and slug or a sibling description. Otherwise the fallback is a readable form of the ID. Both forms of estimate have a `~` prefix. A changed guess alone never triggers an edit.
4. Look for desktop command declarations, static menu titles, search groups, keyboard bindings and platform defaults. Use the non-Mac default for platform tables. Normalize Ctrl aliases when comparing shortcuts. Only nonempty literal defaults appear in the shortcut index. These are shipped definitions, not active user preferences.

Patterns are intentionally narrow and depend on the app's packaging. The scanner is not a full JavaScript interpreter. Literal text in examples, inactive branches or shared platform resources can appear. A different bundler, dynamic properties or a renamed ID can hide changes or look like additions and removals.

## Comparison

A build number and the set of archive hashes identify a capture. A changed hash with the same version still produces a comparison. Identical repeat scans reuse the last capture. Scans are compared in capture order, including rollbacks.

- A record added or removed produces one entry. Edited fields on the same command can produce several entries.
- All detected text changes include the ID and old and new values. `◇` separates variants. Categories are estimates based on ID prefixes.
- A unique unchanged label of 6 to 100 characters under a different ID is a clue. Both original records remain in the detailed list. The hint is excluded from counts.
- The document contains all adjacent comparisons, newest first. The current inventory focuses on settings and shortcuts. It does not reproduce the entire app text catalog.
- Pure styling, geometry, runtime logic and feature entitlements cannot be verified from these records. A changed archive hash alone does not establish a fix or feature.

## Files and recovery

The default report is `Documents\ChatGPT Changelog\ChatGPT Changes.md`. History lives in `%LOCALAPPDATA%\ChatGPT Changelog`. Each distinct scan creates a sequential `NNNNNNNN-<sha256>.snapshot.gz` containing gzip-compressed JSON. The digest covers compressed bytes. It detects accidental corruption, not malicious tampering. Space use grows with distinct builds. Keep the complete sequence. There is no automatic pruning.

Schema 1 stores the tool version, package version, UTC timestamp, archive hashes and counts, text variants, settings, commands and optional deployment dates. The tool writes no app source code or personal chat content into the snapshot. Do not redistribute snapshots. They contain many packaged strings and are intended for local comparison only.

An exclusive `scan.lock` file handle prevents overlapping writers to the same history. The lock file can remain after a run. Every scan checks the sequence and verifies each stored digest while rebuilding the document. New files are staged beside their destinations. If replacing the report fails after the snapshot is saved, rerun to recover. A report without the generated first-line marker is protected.

A scan refuses empty archives, invalid script ranges, ASAR headers over 64 MiB, individual scripts over 96 MiB and more than 1 GiB of unique script bytes per archive. It requires at least 100 text IDs in total, or 1,000 for a single archive. Losing an archive or over 35% of a tracked category with at least ten previous records stops the comparison. A legitimate major reorganization may require an updated extractor or a fresh, separate baseline.

## Optional command line

Normal use requires no arguments. These examples use PowerShell in the folder containing the executable.

```powershell
.\ChatGPTChangelog.exe --help
.\ChatGPTChangelog.exe --version
.\ChatGPTChangelog.exe --licenses
.\ChatGPTChangelog.exe --no-open
.\ChatGPTChangelog.exe --output "D:\My reports" --no-open
```

An explicit output directory keeps its own history under `.snapshots`. Use the same directory on subsequent runs. Do not mix it with the default report directory. A custom build accepts a local resources directory that you already have permission to read. Run in capture order.

```powershell
.\ChatGPTChangelog.exe --resources "D:\Older\app\resources" --build 1.0.1.0 --output "D:\Comparison" --no-open
.\ChatGPTChangelog.exe --resources "D:\Newer\app\resources" --build 1.0.2.0 --output "D:\Comparison" --no-open
```

Custom mode requires all three values, skips package discovery and does not query Windows events. Only use trusted local resources. Success exits with code 0. An error exits with code 1. The default interactive run waits for Enter on errors.

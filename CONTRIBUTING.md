# Contributing

Run the developer commands from the repository root on Windows x64 with the .NET 10 SDK and PowerShell. A normal user only needs the release executable.

## Build and test

```powershell
dotnet build ChatGPTChangelog.slnx -c Release
dotnet run --project tests/ChatGPTChangelog.Tests -c Release
dotnet format ChatGPTChangelog.slnx --verify-no-changes
.\scripts\Build.ps1
```

The console test runner returns a nonzero exit code on failure. It creates temporary synthetic archives, runs the same parser as the real app and removes its own fixtures. No account or installed ChatGPT package is required for these tests. The release script also runs the published executable three times against synthetic builds.

For a real scan isolated from your normal history, use

```powershell
dotnet run --project src/ChatGPTChangelog -- --output ".\artifacts\local" --no-open
```

## Repository map

| Path | Purpose |
| --- | --- |
| `src/ChatGPTChangelog/Program.cs` | Arguments, console and Explorer handoff |
| `WindowsApp.cs` | Store package discovery and optional deployment evidence |
| `Asar.cs`, `JavaScript.cs`, `Extract.cs` | Bounded archive reads, literals and field extraction |
| `Model.cs`, `Store.cs` | Snapshot schema, integrity checks and persistence |
| `Compare.cs`, `Format.cs`, `Report.cs` | Differences and the Markdown document |
| `tests/ChatGPTChangelog.Tests/` | Synthetic ASAR writer, tests, example generator and executable checks |
| `examples/` | Fictional report safe for publication |
| `scripts/` | Manual build and release tools |
| `docs/` | Detection limits, maintenance guide and release notes |

## Change guidelines

- Add a small, invented example to reproduce an extraction issue. Never attach an installation, snapshot, private report, account details or proprietary source.
- Keep observed changes and inferred hints distinct. Check that rerunning an unchanged build preserves the latest comparison.
- Maintain compatibility with old snapshots. If a format must change, document migration and test the transition.
- For intended report changes, run `.\scripts\Build.ps1 -RefreshExample` and review the sample diff. The default build rejects stale examples.
- Keep all network activity outside the scanner. No tracking, signing in or uploading.

See [the release guide](docs/releasing.md) for publishing.

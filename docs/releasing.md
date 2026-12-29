# Publishing a release

Releases are manual. Nothing runs on a timer or on a user's machine in the background.

1. Use Windows x64, a current .NET 10 SDK with its runtime, PowerShell, Git and an authenticated GitHub CLI with write access to the intended repository.
2. Set `VERSION` to `major.minor.patch`. Add `docs/releases/vX.Y.Z.md`, update `CHANGELOG.md`, then run `.\scripts\Build.ps1 -RefreshExample`. Check the synthetic example and review the source diff.
3. Commit all intended files, push to `main` and start with a clean checkout. Use a new version for each release. Never replace a public tag.
4. Run the preflight command, then publish.

```powershell
.\scripts\Release.ps1 -Repository AntonioDomenech/chatgpt-changelog
.\scripts\Release.ps1 -Repository AntonioDomenech/chatgpt-changelog -Publish
```

Preflight checks the remote commit, runs tests, verifies the example, builds a self-contained win-x64 executable with the .NET notices embedded, and runs an isolated baseline, update and repeat scan against the executable. It checks the version and writes a SHA-256 digest. The SDK may restore runtime and trimming packs during a build.

Publishing creates a draft GitHub release at the checked commit. The only manually uploaded files are `ChatGPTChangelog.exe` and `SHA256SUMS.txt`. The script downloads the draft assets into a unique verification folder, checks both against the local build and then publishes the release as latest. GitHub supplies the source archives. Verify the public download URL, release tag and checksum after publication.

If publication fails, inspect the draft with GitHub CLI before retrying. Do not publish unverified assets. If an existing draft is valid, verify its downloaded files against the local build and complete it manually. Do not delete an existing release to reuse its version.

## Checking a download

Download both assets from the same [release](https://github.com/AntonioDomenech/chatgpt-changelog/releases). Run this in their folder if you want to check file integrity.

```powershell
$expected = (Get-Content .\SHA256SUMS.txt -Raw).Split(' ')[0]
(Get-FileHash .\ChatGPTChangelog.exe -Algorithm SHA256).Hash -eq $expected
```

A matching digest confirms the file matches the published checksum. It does not authenticate the publisher. The current executable is unsigned. The .NET runtime is bundled, so rebuild and publish a new patch release when the bundled runtime needs a servicing update.

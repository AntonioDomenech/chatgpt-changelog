# Manual release only. Requires a clean main branch on the specified GitHub repository.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Repository, [switch]$Publish)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    function Invoke-ReleaseCommand {
        $program, $arguments = $args
        & $program @arguments
        if ($LASTEXITCODE -ne 0) { throw "$program failed with exit code $LASTEXITCODE" }
    }
    if ($Repository -notmatch '^[\w.-]+/[\w.-]+$') { throw 'Supply owner/repo.' }
    if (Invoke-ReleaseCommand git status --porcelain) { throw 'Commit or set aside local changes first.' }
    $version = (Get-Content VERSION -Raw).Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version.' }
    $tag = "v$version"
    $notes = "docs/releases/$tag.md"
    if (-not (Test-Path -LiteralPath $notes)) { throw "Missing $notes" }
    $sha = Invoke-ReleaseCommand git rev-parse HEAD
    $remote = Invoke-ReleaseCommand gh api "repos/$Repository/commits/main" --jq .sha
    if ($sha -ne $remote) { throw 'HEAD must match the published main branch.' }
    & "$PSScriptRoot\Build.ps1"
    if (Invoke-ReleaseCommand git status --porcelain) { throw 'Build modified source files.' }
    if (-not $Publish) { Write-Host "Ready to release $tag from $sha. Pass -Publish to publish."; return }

    $path = "artifacts/release/$version"
    $assets = @('ChatGPTChangelog.exe','SHA256SUMS.txt')
    $common = @('--repo', $Repository)
    $create = @('release','create',$tag,'--draft','--target',$sha,'--title',"ChatGPT Changelog $version",
        '--notes-file',$notes,"$path/ChatGPTChangelog.exe","$path/SHA256SUMS.txt") + $common
    Invoke-ReleaseCommand gh @create
    $verify = Join-Path $path ("verify-" + [guid]::NewGuid().ToString('N'))
    Invoke-ReleaseCommand gh release download $tag --dir $verify @common
    foreach ($asset in $assets) {
        if ((Get-FileHash "$path/$asset").Hash -ne (Get-FileHash "$verify/$asset").Hash) {
            throw "Draft asset does not match local file. Check $asset before publishing."
        }
    }
    Invoke-ReleaseCommand gh release edit $tag --draft=false --latest @common
    Invoke-ReleaseCommand gh release view $tag --json 'url,tagName,isDraft,assets' @common
}
finally { Pop-Location }

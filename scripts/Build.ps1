# Run on Windows x64 with the .NET 10 SDK. Nothing is published by this script.
[CmdletBinding()]
param([switch]$RefreshExample)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    function Invoke-CheckedDotnet {
        & dotnet @args
        if ($LASTEXITCODE -ne 0) { throw "dotnet failed with exit code $LASTEXITCODE" }
    }
    $version = (Get-Content VERSION -Raw).Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'VERSION must be major.minor.patch' }
    $target = Join-Path (Get-Location) "artifacts\release\$version"
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    $tests = 'tests/ChatGPTChangelog.Tests'
    Invoke-CheckedDotnet run --project $tests -c Release
    $example = Join-Path $target 'example.md'
    Invoke-CheckedDotnet run --project $tests -c Release --no-build -- --example $example
    if ($RefreshExample) { Copy-Item -LiteralPath $example -Destination 'examples/changes.md' -Force }
    if ((Get-FileHash $example).Hash -ne (Get-FileHash 'examples/changes.md').Hash) {
        throw 'Example differs. Review the report and use -RefreshExample to update it.'
    }

    $runtime = dotnet --list-runtimes | ForEach-Object {
        if ($_ -match '^Microsoft\.NETCore\.App (10\.0\.\d+) ') { [version]$Matches[1] }
    } | Sort-Object -Descending | Select-Object -First 1
    if (-not $runtime) { throw 'Install the .NET 10 SDK first.' }
    $rid = 'win-x64'
    $project = 'src/ChatGPTChangelog'
    Invoke-CheckedDotnet restore $project -r $rid "-p:RuntimeFrameworkVersion=$runtime" '-p:PublishTrimmed=true' '-p:SelfContained=true'
    $cache = (dotnet nuget locals global-packages --list --force-english-output) -replace '^global-packages:\s*',''
    $notices = Join-Path $cache "microsoft.netcore.app.runtime.$rid\$runtime"
    if (-not (Test-Path -LiteralPath "$notices\THIRD-PARTY-NOTICES.TXT")) { throw 'Runtime notices missing.' }
    $build = @('publish', $project, '-c', 'Release', '-r', $rid, '--self-contained', 'true',
        "-p:RuntimeFrameworkVersion=$runtime", "-p:RuntimeNotices=$notices", '-p:PublishSingleFile=true',
        '-p:PublishTrimmed=true', '-p:EnableCompressionInSingleFile=true', '-p:DebugType=None',
        '-p:IncludeNativeLibrariesForSelfExtract=true', '-o', $target)
    Invoke-CheckedDotnet @build

    $exe = Join-Path $target 'ChatGPTChangelog.exe'
    if ((& $exe --version) -ne $version -or $LASTEXITCODE -ne 0) { throw 'Version verification failed.' }
    if ((& $exe --licenses | Out-String).Length -lt 10000) { throw 'Bundled license check failed.' }
    Invoke-CheckedDotnet run --project $tests -c Release --no-build -- --smoke $exe
    $digest = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    "$digest  ChatGPTChangelog.exe" | Set-Content -LiteralPath "$target\SHA256SUMS.txt" -Encoding ascii
    Write-Host "Verified $exe"
    Write-Host "SHA-256 $digest"
}
finally { Pop-Location }

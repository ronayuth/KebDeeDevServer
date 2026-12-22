[CmdletBinding()]
param([string]$Output)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $Output) { $Output = Join-Path $PSScriptRoot '..\dist\KebDeeDevServer' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ((Test-Path -LiteralPath $out) -and @(Get-ChildItem -LiteralPath $out -Force).Count -gt 0) {
    throw "Output already contains files: $out. Choose a fresh directory; existing databases are never overwritten."
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK for Windows x64 first.' }
$project = Join-Path $repo 'src\KebDeeDevServer\KebDeeDevServer.csproj'
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $out
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
if (-not (Test-Path -LiteralPath (Join-Path $out 'KebDeeDevServer.exe'))) { throw 'Expected EXE was not produced.' }
New-Item -ItemType Directory -Path (Join-Path $out 'scripts') -Force | Out-Null
foreach ($name in @('Prepare-Runtimes.ps1','Install-Runtimes.ps1','New-ReleaseZip.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $out 'scripts')
}
foreach ($name in @('README.md','LICENSE','THIRD-PARTY.md','RECOVERY.md')) {
    Copy-Item -LiteralPath (Join-Path $repo $name) -Destination $out
}
Write-Host "Portable launcher built: $out" -ForegroundColor Green
Write-Host 'Next: open KebDeeDevServer.exe and click Download missing components.'

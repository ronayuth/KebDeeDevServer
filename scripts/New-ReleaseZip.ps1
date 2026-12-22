[CmdletBinding()]
param(
  [string]$Root,
  [string]$Output
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Join-Path $PSScriptRoot '..' }
if (-not $Output) { $Output = Join-Path $PSScriptRoot '..\..\KebDeeDevServer-Portable-Lite-0.5.0.zip' }
$Root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Root)
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $Output) { throw 'Output already exists.' }
if (-not (Test-Path -LiteralPath (Join-Path $Root 'KebDeeDevServer.exe'))) { throw 'Build the launcher first.' }
# Stage only known files, preserving the scripts directory; never include instance data.
$allow = @('KebDeeDevServer.exe','README.md','RECOVERY.md','THIRD-PARTY.md','LICENSE','scripts\Prepare-Runtimes.ps1','scripts\Install-Runtimes.ps1','scripts\New-ReleaseZip.ps1')
$stage = Join-Path ([IO.Path]::GetTempPath()) ('KebDeeRelease-' + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path (Join-Path $stage 'scripts') -Force | Out-Null
    foreach ($item in $allow) {
        $path = Join-Path $Root $item
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required release file missing: $item" }
        Copy-Item -LiteralPath $path -Destination (Join-Path $stage $item)
    }
    foreach ($notice in @('LICENSE.txt','THIRD-PARTY-NOTICES.txt')) {
        $path = Join-Path $Root $notice
        if (Test-Path -LiteralPath $path -PathType Leaf) { Copy-Item -LiteralPath $path -Destination $stage }
    }
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $Output
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
Get-FileHash -LiteralPath $Output -Algorithm SHA256 | Format-List
Write-Host 'Lite ZIP created. Review third-party notices and perform Windows smoke testing before public release.'

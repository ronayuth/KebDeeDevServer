[CmdletBinding()]
param([string]$BuiltRoot,[string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $BuiltRoot) { $BuiltRoot = Join-Path $repo 'dist\KebDeeDevServer' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repo 'dist' }
$BuiltRoot = (Resolve-Path -LiteralPath $BuiltRoot).Path
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$expected = Join-Path $OutputDirectory 'KebDeeDevServer-Setup-0.5.0.exe'
if (Test-Path -LiteralPath $expected) { throw 'Setup output already exists. Choose a fresh folder.' }
$compiler = Get-Command ISCC.exe -ErrorAction SilentlyContinue
if ($compiler) { $iscc = $compiler.Source }
else {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )
    $iscc = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (-not $iscc) { throw 'Inno Setup 6 compiler not found. Install it from https://jrsoftware.org/isinfo.php and retry.' }
$stage = Join-Path ([IO.Path]::GetTempPath()) ('KebDeeSetup-' + [Guid]::NewGuid().ToString('N'))
$allow = @('KebDeeDevServer.exe','README.md','LICENSE','RECOVERY.md','THIRD-PARTY.md','scripts\Prepare-Runtimes.ps1','scripts\Install-Runtimes.ps1','scripts\New-ReleaseZip.ps1')
try {
    New-Item -ItemType Directory -Path (Join-Path $stage 'scripts') -Force | Out-Null
    foreach ($f in $allow) {
        $source = Join-Path $BuiltRoot $f
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Required launcher file missing: $f" }
        Copy-Item -LiteralPath $source -Destination (Join-Path $stage $f)
    }
    $version = (Get-Item -LiteralPath (Join-Path $stage 'KebDeeDevServer.exe')).VersionInfo.ProductVersion
    if ($version -notmatch '^0\.5\.0(\+|$|\.)') { throw "Expected 0.5.0 launcher, got $version. Build the current source first." }
    $installer = Join-Path $repo 'installer\KebDeeDevServer.iss'
    & $iscc "/DSourceDir=$stage" "/DOutputDir=$OutputDirectory" $installer
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $expected)) { throw 'Setup compilation failed.' }
    Get-FileHash -LiteralPath $expected -Algorithm SHA256 | Format-List
    Write-Host "Setup generated: $expected" -ForegroundColor Green
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}

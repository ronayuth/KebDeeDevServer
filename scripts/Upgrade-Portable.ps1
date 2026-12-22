[CmdletBinding()]
param(
  [Parameter(Mandatory=$true)][string]$BuiltRoot,
  [Parameter(Mandatory=$true)][string]$InstalledRoot
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$BuiltRoot = (Resolve-Path -LiteralPath $BuiltRoot).Path
$InstalledRoot = (Resolve-Path -LiteralPath $InstalledRoot).Path
$source = Join-Path $BuiltRoot 'KebDeeDevServer.exe'
$target = Join-Path $InstalledRoot 'KebDeeDevServer.exe'
if ($source -ieq $target) { throw 'Build into a different directory first.' }
if (-not (Test-Path -LiteralPath $source -PathType Leaf) -or -not (Test-Path -LiteralPath $target -PathType Leaf)) { throw 'Both folders must contain KebDeeDevServer.exe.' }
if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash) { Write-Host 'The launcher is already identical.'; return }
$prefix = $InstalledRoot.TrimEnd('\') + '\'
foreach ($proc in @(Get-Process -Name KebDeeDevServer,httpd,mysqld -ErrorAction SilentlyContinue)) {
    $path = $null
    try { $path = $proc.Path } catch { }
    if ($path -and $path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)) {
        throw "Stop all services and close the installed launcher first: $($proc.ProcessName)"
    }
}
$bakDir = Join-Path $InstalledRoot 'launcher-backup'
New-Item -ItemType Directory -Path $bakDir -Force | Out-Null
$stamp = (Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,6)
$backup = Join-Path $bakDir "KebDeeDevServer-$stamp.exe"
$temp = Join-Path $InstalledRoot "KebDeeDevServer-$stamp.new"
try {
    Copy-Item -LiteralPath $source -Destination $temp
    [IO.File]::Replace($temp,$target,$backup)
    Write-Host "Updated launcher: $target" -ForegroundColor Green
    Write-Host "Previous launcher backed up: $backup"
    Write-Host 'Runtime binaries, data, etc, www, logs and credentials were not modified.'
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force }
}

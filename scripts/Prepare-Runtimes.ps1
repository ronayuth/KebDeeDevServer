[CmdletBinding()]
param(
  [string]$Root,
  [string]$ApacheZip, [string]$PhpZip, [string]$MysqlZip, [string]$PhpMyAdminZip,
  [string]$PhpFolder = 'php-8.3',
  [string]$ApacheSha256, [string]$PhpSha256, [string]$MysqlSha256, [string]$PhpMyAdminSha256
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $Root) { $Root = Join-Path $PSScriptRoot '..' }
$Root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Root)
if (-not (Test-Path -LiteralPath (Join-Path $Root 'KebDeeDevServer.exe'))) {
    throw 'Root must be the built portable launcher folder containing KebDeeDevServer.exe.'
}
if ($PhpFolder -notmatch '^php-[a-zA-Z0-9][a-zA-Z0-9._-]{0,50}$') { throw 'Invalid PHP folder name.' }
if (-not ($ApacheZip -or $PhpZip -or $MysqlZip -or $PhpMyAdminZip)) {
    throw 'Specify at least one local ZIP archive. See README.md.'
}
function Install-Runtime {
    param([string]$Zip,[string]$ExpectedHash,[string]$Destination,[string]$Sentinel,[ValidateSet('Apache','PHP','MySQL','phpMyAdmin')][string]$Kind)
    if (-not $Zip) { return }
    $Zip = (Resolve-Path -LiteralPath $Zip).Path
    if ([IO.Path]::GetExtension($Zip) -ne '.zip') { throw "Use a ZIP archive: $Zip" }
    if (Test-Path -LiteralPath $Destination) { throw "Refusing to overwrite existing runtime: $Destination" }
    $hash = (Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash
    Write-Host "$Kind ZIP SHA256: $hash"
    if ($ExpectedHash) {
        if ($ExpectedHash -notmatch '^[a-fA-F0-9]{64}$' -or $hash -ne $ExpectedHash.ToUpperInvariant()) { throw "SHA256 mismatch for $Kind." }
    } else {
        $answer = Read-Host "Have you verified this $Kind archive against a trusted publisher signature/checksum? Type YES"
        if ($answer -cne 'YES') { throw 'Aborted before extraction.' }
    }
    $temp = Join-Path ([IO.Path]::GetTempPath()) ('KebDee-' + [Guid]::NewGuid().ToString('N'))
    $staged = $Destination + '.staging-' + [Guid]::NewGuid().ToString('N')
    try {
        New-Item -ItemType Directory -Path $temp -Force | Out-Null
        Expand-Archive -LiteralPath $Zip -DestinationPath $temp
        $candidates = @(Get-ChildItem -LiteralPath $temp -Filter $Sentinel -File -Recurse)
        if ($Kind -eq 'phpMyAdmin') {
            $candidates = @($candidates | Where-Object { Test-Path -LiteralPath (Join-Path $_.DirectoryName 'config.sample.inc.php') })
        }
        if ($candidates.Count -ne 1) { throw "Expected exactly one $Sentinel in $Kind archive." }
        $runtime = $candidates[0].DirectoryName
        if ($Kind -in @('Apache','MySQL')) {
            if ((Split-Path $runtime -Leaf) -ne 'bin') { throw "Unexpected $Kind archive layout." }
            $runtime = Split-Path $runtime -Parent
        }
        $required = switch ($Kind) {
            'Apache' { @('bin\httpd.exe','modules\mod_dir.so','conf\mime.types') }
            'PHP' { @('php.exe','php8apache2_4.dll','php8ts.dll','ext\php_mysqli.dll','ext\php_pdo_mysql.dll') }
            'MySQL' { @('bin\mysqld.exe','bin\mysql.exe','bin\mysqladmin.exe') }
            'phpMyAdmin' { @('index.php','config.sample.inc.php') }
        }
        foreach ($item in $required) {
            if (-not (Test-Path -LiteralPath (Join-Path $runtime $item) -PathType Leaf)) { throw "Missing $Kind file: $item" }
        }
        if ($Kind -ne 'phpMyAdmin') {
            # Check the selected executable PE machine field for AMD64.
            $stream = [IO.File]::OpenRead($candidates[0].FullName)
            $reader = [IO.BinaryReader]::new($stream)
            try {
                if ($reader.ReadUInt16() -ne 0x5A4D) { throw 'Not a valid PE file.' }
                $stream.Position = 0x3C; $offset = $reader.ReadInt32(); $stream.Position = $offset
                if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664) { throw "Use the Windows x64 version of $Kind." }
            } finally { $reader.Dispose(); $stream.Dispose() }
        }
        New-Item -ItemType Directory -Path (Split-Path $Destination -Parent) -Force | Out-Null
        Copy-Item -LiteralPath $runtime -Destination $staged -Recurse
        if (Test-Path -LiteralPath $Destination) { throw 'Destination appeared during setup.' }
        Copy-Item -LiteralPath $staged -Destination $Destination -Recurse
        Write-Host "Installed $Kind at $Destination" -ForegroundColor Green
    } finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
        if (Test-Path -LiteralPath $staged) { Remove-Item -LiteralPath $staged -Recurse -Force }
    }
}
Install-Runtime -Zip $ApacheZip -ExpectedHash $ApacheSha256 -Destination (Join-Path $Root 'bin\apache') -Sentinel 'httpd.exe' -Kind Apache
Install-Runtime -Zip $PhpZip -ExpectedHash $PhpSha256 -Destination (Join-Path $Root "bin\php\$PhpFolder") -Sentinel 'php.exe' -Kind PHP
Install-Runtime -Zip $MysqlZip -ExpectedHash $MysqlSha256 -Destination (Join-Path $Root 'bin\mysql') -Sentinel 'mysqld.exe' -Kind MySQL
Install-Runtime -Zip $PhpMyAdminZip -ExpectedHash $PhpMyAdminSha256 -Destination (Join-Path $Root 'tools\phpmyadmin') -Sentinel 'index.php' -Kind phpMyAdmin
Write-Host 'Setup complete. Open KebDeeDevServer.exe (or Refresh if already open).'

# KebDee DevServer - automatic portable runtime setup
# Run from Windows PowerShell 5.1 or newer. No Administrator required.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Root,
    [string]$CacheDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path
if (-not (Test-Path -LiteralPath (Join-Path $Root 'KebDeeDevServer.exe') -PathType Leaf)) {
    throw 'Root must contain the previously built KebDeeDevServer.exe.'
}
if (-not $CacheDirectory) { $CacheDirectory = Join-Path (Split-Path $Root -Parent) 'runtime-cache' }
$CacheDirectory = [IO.Path]::GetFullPath($CacheDirectory)
New-Item -ItemType Directory -Path $CacheDirectory -Force | Out-Null

# Pinned versions and publisher download URLs checked on 2026-12-22.
# MySQL's official download page publishes MD5, not SHA256. MD5 detects
# transfer errors but is not a substitute for an independently verified PGP signature.
$packages = @(
    [pscustomobject]@{
        Name = 'Apache 2.4.72 (VS18 x64)'
        Kind = 'Apache'
        File = 'httpd-2.4.72-261209-Win64-VS18.zip'
        Url = 'https://www.apachelounge.com/download/VS18/binaries/httpd-2.4.72-261209-Win64-VS18.zip'
        Algorithm = 'SHA256'
        Hash = '12940BA85884332B3CBF6C0E3B03DD74819087DF6BC42032B4105B7D847C61A2'
        Folder = 'bin\apache'
        Sentinel = 'httpd.exe'
        Required = @('bin\httpd.exe','modules\mod_dir.so','conf\mime.types')
    },
    [pscustomobject]@{
        Name = 'PHP 8.3.38 (Thread Safe VS16 x64)'
        Kind = 'PHP'
        File = 'php-8.3.38-Win32-vs16-x64.zip'
        Url = 'https://downloads.php.net/~windows/releases/archives/php-8.3.38-Win32-vs16-x64.zip'
        Algorithm = 'SHA256'
        Hash = '302f54e27d56df546f88ed684263d0197a5c2aa091fa09499125058a06d047a7'
        Folder = 'bin\php\php-8.3.38'
        Sentinel = 'php.exe'
        Required = @('php.exe','php8apache2_4.dll','php8ts.dll','ext\php_mysqli.dll','ext\php_pdo_mysql.dll')
    },
    [pscustomobject]@{
        Name = 'MySQL Community 8.4.13.1 LTS (x64)'
        Kind = 'MySQL'
        File = 'mysql-8.4.13.1-winx64.zip'
        Url = 'https://dev.mysql.com/get/Downloads/MySQL-8.4/mysql-8.4.13.1-winx64.zip'
        Algorithm = 'MD5'
        Hash = 'd05e97a33b1bb0f49d88f09447bc3f9c'
        Folder = 'bin\mysql'
        Sentinel = 'mysqld.exe'
        Required = @('bin\mysqld.exe','bin\mysql.exe','bin\mysqladmin.exe')
    },
    [pscustomobject]@{
        Name = 'phpMyAdmin 5.2.3 (all languages)'
        Kind = 'phpMyAdmin'
        File = 'phpMyAdmin-5.2.3-all-languages.zip'
        Url = 'https://files.phpmyadmin.net/phpMyAdmin/5.2.3/phpMyAdmin-5.2.3-all-languages.zip'
        Algorithm = 'SHA256'
        Hash = '2d2e13c735366d318425c78e4ee2cc8fc648d77faba3ddea2cd516e43885733f'
        Folder = 'tools\phpmyadmin'
        Sentinel = 'config.sample.inc.php'
        Required = @('index.php','config.sample.inc.php')
    }
)

function Test-PackageFiles {
    param([string]$Directory,[string[]]$Required)
    foreach ($file in $Required) {
        if (-not (Test-Path -LiteralPath (Join-Path $Directory $file) -PathType Leaf)) { return $false }
    }
    return $true
}

function Test-Checksum {
    param([string]$Path,$Package)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    return (Get-FileHash -LiteralPath $Path -Algorithm $Package.Algorithm).Hash -ieq $Package.Hash
}

function Get-PackageArchive {
    param($Package)
    $archive = Join-Path $CacheDirectory $Package.File
    if (Test-Checksum $archive $Package) {
        Write-Host "Verified cached archive: $($Package.File)" -ForegroundColor Green
        return $archive
    }
    if (Test-Path -LiteralPath $archive) {
        throw "Cached file has a checksum mismatch. Move it out of the cache and retry: $archive"
    }
    $partial = $archive + '.partial'
    if (Test-Path -LiteralPath $partial) {
        # The .partial file is created only for this tool's verified package download.
        Remove-Item -LiteralPath $partial -Force
    }
    Write-Host "Downloading $($Package.Name) ..." -ForegroundColor Cyan
    try {
        if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
            & curl.exe --fail --location --proto '=https' --proto-redir '=https' --retry 2 --connect-timeout 30 --max-time 1800 --output $partial $Package.Url
            if ($LASTEXITCODE -ne 0) { throw "curl returned exit code $LASTEXITCODE for $($Package.Url)" }
        } else {
            $old = [Net.ServicePointManager]::SecurityProtocol
            try {
                [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
                Invoke-WebRequest -Uri $Package.Url -OutFile $partial -UseBasicParsing
            } finally { [Net.ServicePointManager]::SecurityProtocol = $old }
        }
        if (-not (Test-Checksum $partial $Package)) {
            throw "Checksum mismatch for $($Package.File). Nothing from this archive will be installed."
        }
        Move-Item -LiteralPath $partial -Destination $archive
        Write-Host "Verified $($Package.Algorithm): $($Package.File)" -ForegroundColor Green
    } catch {
        if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force }
        throw
    }
    return $archive
}

function Install-Package {
    param($Package)
    $destination = Join-Path $Root $Package.Folder
    if (Test-Path -LiteralPath $destination) {
        if (Test-PackageFiles $destination $Package.Required) {
            Write-Host "Already present; not overwritten: $destination" -ForegroundColor Yellow
            return
        }
        throw "Existing incomplete runtime folder; not overwritten: $destination"
    }
    $archive = Get-PackageArchive $Package
    $parent = Split-Path $destination -Parent
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    # A private, unique staging folder adjacent to the target lets us move the
    # whole extracted runtime into place, rather than leave a partial installation.
    $stage = Join-Path $parent ('.kd-stage-' + [Guid]::NewGuid().ToString('N'))
    try {
        New-Item -ItemType Directory -Path $stage | Out-Null
        Write-Host "Extracting $($Package.Name) ..."
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($archive,$stage)
        $hits = @(Get-ChildItem -LiteralPath $stage -Filter $Package.Sentinel -File -Recurse)
        if ($hits.Count -ne 1) { throw "Unexpected archive layout: $($Package.File)" }
        $runtime = $hits[0].DirectoryName
        if ($Package.Kind -in @('Apache','MySQL')) {
            if ((Split-Path $runtime -Leaf) -ine 'bin') { throw 'Expected a bin directory.' }
            $runtime = Split-Path $runtime -Parent
        }
        if (-not (Test-PackageFiles $runtime $Package.Required)) {
            throw "Missing runtime files: $($Package.File)"
        }
        if ($Package.Kind -ne 'phpMyAdmin') {
            $stream = [IO.File]::OpenRead($hits[0].FullName)
            $reader = [IO.BinaryReader]::new($stream)
            try {
                if ($reader.ReadUInt16() -ne 0x5A4D) { throw 'Invalid executable.' }
                $stream.Position = 0x3C
                $stream.Position = $reader.ReadInt32()
                if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664) {
                    throw 'The executable is not Windows AMD64 (x64).'
                }
            } finally { $reader.Dispose(); $stream.Dispose() }
        }
        if (Test-Path -LiteralPath $destination) { throw 'Destination appeared during setup; nothing overwritten.' }
        Copy-Item -LiteralPath $runtime -Destination $destination -Recurse
        if (-not (Test-PackageFiles $destination $Package.Required)) { throw "Installation validation failed: $destination" }
        Write-Host "Installed: $destination" -ForegroundColor Green
    } finally {
        if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    }
}

Write-Host 'KebDee DevServer automatic runtime setup' -ForegroundColor Cyan
Write-Host "Target: $Root"
Write-Host "Download cache: $CacheDirectory"
Write-Host 'Apache, PHP, MySQL and phpMyAdmin will be downloaded from their publishers.'
Write-Host 'This script does not install services, change firewall rules, or overwrite existing runtime folders.'
Write-Host 'MySQL uses the publisher-supplied MD5 for transfer integrity. Independent PGP verification is not automated.'
foreach ($package in $packages) { Install-Package $package }

# A newer MSVC runtime is required by the selected Apache build.
$vc = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64' -ErrorAction SilentlyContinue
if (-not $vc -or -not $vc.PSObject.Properties['Installed'] -or $vc.Installed -ne 1) {
    Write-Warning 'Microsoft Visual C++ Redistributable x64 was not detected. If Apache fails to start, install the latest supported x64 redist from Microsoft.'
} else {
    $vp = $vc.PSObject.Properties['Version']
    if ($vp) {
        try { if ([version]($vp.Value -replace '^v','') -lt [version]'14.52.37029') {
            Write-Warning "MSVC runtime $($vp.Value) is older than the version recommended by this Apache distributor. Update the x64 redistributable if required."
        }} catch { Write-Warning 'Unable to compare the installed MSVC version.' }
    }
}
Write-Host 'Microsoft VC++ runtime reference: https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist'
Write-Host ''
Write-Host 'All runtime folders are ready. Close/reopen KebDeeDevServer.exe and press Start all.' -ForegroundColor Green

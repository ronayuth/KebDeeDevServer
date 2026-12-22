[CmdletBinding()]
param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path
$options = Get-Content -LiteralPath (Join-Path $Root 'etc\settings.json') -Raw | ConvertFrom-Json
$base = "http://127.0.0.1:$($options.HttpPort)"
$probeName = '.kd-smoke-' + [Guid]::NewGuid().ToString('N') + '.php'
$probe = Join-Path (Join-Path $Root 'www') $probeName
function Assert-True($Condition,[string]$Message) {
    if (-not $Condition) { throw $Message }
    Write-Host "[PASS] $Message" -ForegroundColor Green
}
# Run only after Start all. Does not create/alter database tables.
try {
    $php = '<?php header("Content-Type: application/json"); echo json_encode(["php"=>PHP_VERSION,"sapi"=>PHP_SAPI,"pdo"=>in_array("mysql",PDO::getAvailableDrivers(),true),"mysqli"=>extension_loaded("mysqli")]);'
    Set-Content -LiteralPath $probe -Value $php -Encoding Ascii
    $result = Invoke-RestMethod -Uri "$base/$probeName" -TimeoutSec 10
    Assert-True ($result.php -match '^8\.') 'PHP 8 is executing (rather than source being served).'
    Assert-True ($result.sapi -eq 'apache2handler') 'PHP Apache module is active.'
    Assert-True ($result.pdo -and $result.mysqli) 'PDO MySQL and mysqli are available.'
    $cred = (Resolve-Path -LiteralPath (Join-Path $Root 'etc\mysql-client.cnf')).Path
    $client = Join-Path $Root 'bin\mysql\bin\mysql.exe'
    $output = & $client "--defaults-file=$cred" "--port=$($options.DbPort)" '--batch' '--skip-column-names' '--execute=SELECT 1'
    Assert-True (($LASTEXITCODE -eq 0) -and ($output -contains '1')) 'Authenticated MySQL SELECT 1 succeeds.'
    $listeners = @(Get-NetTCPConnection -State Listen | Where-Object LocalPort -in @([int]$options.HttpPort,[int]$options.DbPort))
    Assert-True ($listeners.Count -ge 2 -and @($listeners | Where-Object LocalAddress -ne '127.0.0.1').Count -eq 0) 'HTTP and DB ports only listen on IPv4 loopback.'
    if (Test-Path -LiteralPath (Join-Path $Root 'tools\phpmyadmin\index.php')) {
        $page = Invoke-WebRequest -Uri "$base/phpmyadmin/" -UseBasicParsing -TimeoutSec 15
        Assert-True ($page.StatusCode -eq 200 -and $page.Content -match 'phpMyAdmin') 'phpMyAdmin renders.'
    }
    if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
        $code = & curl.exe --silent --output NUL --write-out '%{http_code}' --header 'Host: invalid.example' "$base/$probeName"
        Assert-True ($code -eq '403') 'Unexpected HTTP Host is rejected.'
    }
    Write-Host 'Smoke checks passed. Continue manual stop/restart and data persistence checks.'
} finally {
    if (Test-Path -LiteralPath $probe) { Remove-Item -LiteralPath $probe }
}

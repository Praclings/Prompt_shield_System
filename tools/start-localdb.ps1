# Starts the SQL Server LocalDB instance used by PromptShield and verifies it is reachable.
$ErrorActionPreference = 'Stop'
$instance = 'MSSQLLocalDB'

$localDb = Get-Command sqllocaldb -ErrorAction SilentlyContinue
if (-not $localDb) {
    throw "SQL Server LocalDB was not found. Install SQL Server Express LocalDB, or point ConnectionStrings:DefaultConnection in src/PromptShield.Web/appsettings.json at a SQL Server instance you can reach."
}

$startOutput = & $localDb.Source start $instance 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) {
    throw "Could not start LocalDB instance '$instance': $startOutput"
}

$info = & $localDb.Source info $instance 2>&1 | Out-String
if ($info -notmatch 'State:\s*Running') {
    throw "LocalDB instance '$instance' is not running: $info"
}

$sqlcmd = Get-Command sqlcmd -ErrorAction SilentlyContinue
if ($sqlcmd) {
    $probe = & $sqlcmd.Source -S "(localdb)\$instance" -Q "SET NOCOUNT ON; SELECT 1" -h -1 -W 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {
        throw "LocalDB started, but sqlcmd could not connect to (localdb)\$instance : $probe"
    }
}

Write-Host "SQL Server LocalDB '$instance' is running." -ForegroundColor Green

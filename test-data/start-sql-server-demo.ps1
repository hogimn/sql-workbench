$ErrorActionPreference = 'Stop'

$composeFile = Join-Path $PSScriptRoot 'compose.sql-server.yaml'
$seedFile = Join-Path $PSScriptRoot 'sql-server-demo.sql'
$sqlcmd = Get-Command sqlcmd -ErrorAction SilentlyContinue
$serverReady = $false

if ($sqlcmd) {
    & $sqlcmd.Source -S 'tcp:127.0.0.1,14339' -C -U sa -P 'WorkbenchDemo123!' -b -Q 'SELECT 1' | Out-Null
    $serverReady = $LASTEXITCODE -eq 0
}

if ($serverReady) {
    & $sqlcmd.Source -S 'tcp:127.0.0.1,14339' -C -U sa -P 'WorkbenchDemo123!' -b -i $seedFile
    if ($LASTEXITCODE -ne 0) {
        throw 'SQL Server is running, but the demo schema could not be seeded.'
    }
}
else {
    if ($env:SQL_WORKBENCH_SQLSERVER_ACCEPT_EULA -ne 'Y') {
        throw 'No local SQL Server was found. Review the Microsoft container license, then set SQL_WORKBENCH_SQLSERVER_ACCEPT_EULA=Y to start the Docker demo.'
    }
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
        throw 'Install Docker Desktop, or start SQL Server on 127.0.0.1:14339, then run this script again.'
    }

    docker compose -f $composeFile up -d --wait
    if ($LASTEXITCODE -ne 0) {
        throw 'SQL Server did not start successfully.'
    }

    docker compose -f $composeFile exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P 'WorkbenchDemo123!' -i /seed/sql-server-demo.sql
    if ($LASTEXITCODE -ne 0) {
        throw 'SQL Server started, but the demo schema could not be seeded.'
    }
}

$env:SQL_WORKBENCH_SQLSERVER_CONNECTION = 'Server=tcp:127.0.0.1,14339;Database=workbench_demo;User ID=sa;Password=WorkbenchDemo123!;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True'
$env:SQL_WORKBENCH_SQLSERVER_DEMO = '1'
Write-Host 'SQL Server demo is ready on 127.0.0.1:14339 (database: workbench_demo).'
Write-Host 'Add a SQL Server connection with user sa and password WorkbenchDemo123! in SQL Workbench.'

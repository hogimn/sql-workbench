$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fixture = Join-Path $PSScriptRoot 'ProviderFixture'
$scratch = [IO.Directory]::CreateTempSubdirectory('SqlWorkbench.ProviderFixture.')
Push-Location $root
try {
    $projects = @('SQL.Workbench.App', 'SQL.Workbench.DatabaseProviders', 'SQL.Workbench.QueryEditing',
        'SQL.Workbench.QueryContracts', 'SQL.Workbench.Workspace', 'SQL.Workbench.Test/App',
        'test-data/grid-performance-demo.oracle.sql')
    foreach ($file in (git ls-files --cached --others --exclude-standard -- $projects | Sort-Object -Unique)) {
        if (Test-Path -LiteralPath $file -PathType Leaf) {
            $destination = Join-Path $scratch.FullName $file
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
            Copy-Item -LiteralPath $file -Destination $destination
        }
    }
    Copy-Item -LiteralPath (Join-Path $fixture 'FixtureDatabaseProvider.cs') -Destination (Join-Path $scratch.FullName 'SQL.Workbench.DatabaseProviders')
    Copy-Item -LiteralPath (Join-Path $fixture 'FixtureProviderTests.cs') -Destination (Join-Path $scratch.FullName 'SQL.Workbench.Test/App')

    $dialect = Get-Content -LiteralPath 'SQL.Workbench.QueryEditing/SqlServer/SqlServerDialect.cs' -Raw
    $dialect.Replace('SqlServerDialect', 'FixtureDialect').Replace('BuiltInDatabaseIds.SqlServer', '"fixture"') |
        Set-Content -LiteralPath (Join-Path $scratch.FullName 'SQL.Workbench.QueryEditing/SqlServer/FixtureDialect.cs')

    dotnet test (Join-Path $scratch.FullName 'SQL.Workbench.Test/App') --filter 'FullyQualifiedName~ThirdProviderAppearsInThePickerAndRunsAfterWorkspaceReload|FullyQualifiedName~CancelingLargeFetchKeepsTheUiResponsiveAndReleasesTheCursor'
    if ($LASTEXITCODE -ne 0) { throw 'Provider extension smoke test failed.' }
}
finally {
    Pop-Location
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if ($scratch.Parent.FullName.TrimEnd([IO.Path]::DirectorySeparatorChar) -eq
        $tempRoot.TrimEnd([IO.Path]::DirectorySeparatorChar)) {
        $scratch.Delete($true)
    }
}

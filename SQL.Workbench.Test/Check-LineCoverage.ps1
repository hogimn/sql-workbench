param(
    [Parameter(Mandatory)] [string] $ResultsDirectory,
    [hashtable] $MinimumCoverage = @{
        'sql-workbench' = 0.55
        'SQL.Workbench.DatabaseProviders' = 0.40
        'SQL.Workbench.QueryEditing' = 0.73
        'SQL.Workbench.Workspace' = 0.93
    }
)

$ErrorActionPreference = 'Stop'
$packages = foreach ($report in (Get-ChildItem -LiteralPath $ResultsDirectory -Recurse -Filter coverage.cobertura.xml)) {
    ([xml](Get-Content -LiteralPath $report.FullName -Raw)).coverage.packages.package
}
$failed = $false
foreach ($assembly in ($minimumCoverage.Keys | Sort-Object)) {
    $coverage = $packages | Where-Object name -EQ $assembly | ForEach-Object {
        [double]::Parse($_.'line-rate', [Globalization.CultureInfo]::InvariantCulture)
    } | Measure-Object -Maximum
    $minimum = $minimumCoverage[$assembly]
    if ($coverage.Count -eq 0 -or $coverage.Maximum -lt $minimum) {
        $failed = $true
        Write-Warning ('{0}: {1:P1} line coverage, minimum {2:P0}' -f $assembly, $coverage.Maximum, $minimum)
    }
}
if ($failed) {
    throw 'Line coverage is below the baseline.'
}

param(
    [Parameter(Mandatory)] [string] $ResultsDirectory,
    [Parameter(Mandatory)] [ValidateSet('Oracle', 'SqlServer')] [string] $Database
)

$ErrorActionPreference = 'Stop'
$requiredTests = if ($Database -eq 'Oracle') {
    'WorkbenchSmokeTests.ScriptKeepsCompletedResultsAfterAnOracleErrorAndCanRunAgain'
    'WorkbenchSmokeTests.TabsKeepTheirProfilesAndResultsWhenReconnectingAndPaging'
} else {
    'WorkbenchSmokeTests.SqlServerShowsBothPlansAndKeepsQueryRowsInTheGrid'
}
$passedTests = foreach ($report in (Get-ChildItem -LiteralPath $ResultsDirectory -Recurse -Filter '*.trx')) {
    ([xml](Get-Content -LiteralPath $report.FullName -Raw)).TestRun.Results.UnitTestResult |
        Where-Object outcome -EQ 'Passed' | ForEach-Object testName
}
foreach ($required in $requiredTests) {
    if (-not ($passedTests | Where-Object { $_.EndsWith($required, [StringComparison]::Ordinal) })) {
        throw "The required WPF smoke test did not pass: $required"
    }
}

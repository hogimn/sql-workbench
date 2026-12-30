param(
    [Parameter(Mandatory)] [string] $ResultsDirectory,
    [Parameter(Mandatory)] [ValidateSet('Oracle', 'SqlServer')] [string] $Database
)

$ErrorActionPreference = 'Stop'
$requiredTests = @(
    "${Database}SessionTests.RecoversAfterClosingAConnectionWithPendingChanges"
    "${Database}SessionTests.CommitReplyCanBeLostAfterTheServerCommits"
    "${Database}SessionTests.ReadInterruptionReleasesTheSession"
    "${Database}SessionTests.PagingInterruptionClosesTheResultCursor"
)
$passedTests = foreach ($report in (Get-ChildItem -LiteralPath $ResultsDirectory -Recurse -Filter '*.trx')) {
    ([xml](Get-Content -LiteralPath $report.FullName -Raw)).TestRun.Results.UnitTestResult |
        Where-Object outcome -EQ 'Passed' | ForEach-Object testName
}
foreach ($required in $requiredTests) {
    if (-not ($passedTests | Where-Object { $_.EndsWith($required, [StringComparison]::Ordinal) })) {
        throw "The required database test did not pass: $required"
    }
}

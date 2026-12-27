# Run the signed-in workflow with an isolated vault and simulated account.
[CmdletBinding()]
param([switch]$Release)
$ErrorActionPreference = 'Stop'
$base = Split-Path -LiteralPath $PSScriptRoot
if ($Release) {
    $file = Join-Path $base 'PartTree-NAS-0.4.0.exe'
} else {
    $base = Join-Path $base 'outputs\desktop-check'
    $file = Join-Path $base 'PreviewNas.exe'
}
$start = Get-Date
$process = Start-Process -FilePath $file -ArgumentList '--self-test' -WindowStyle Hidden -WorkingDirectory $base -PassThru -Wait
$run = Get-ChildItem -LiteralPath (Join-Path $base 'outputs') -Directory -Filter 'desktop-20*' |
    Where-Object { $_.CreationTime -ge $start.AddSeconds(-1) } | Sort-Object Name -Descending | Select-Object -First 1
if (!$run) { throw "No test output generated, exit $($process.ExitCode)" }
Write-Output $run.FullName
$report = Join-Path $run.FullName 'report.json'
if (!(Test-Path -LiteralPath $report)) {
    foreach ($name in 'failure.txt','trace.txt') {
        $path = Join-Path $run.FullName $name
        if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Tail 10 }
    }
    throw 'Missing test report'
}
$result = Get-Content -LiteralPath $report -Encoding UTF8 -Raw | ConvertFrom-Json
Write-Output "Exit $($process.ExitCode), passed $($result.passed.Count), errors $($result.errors.Count)"
if ($process.ExitCode -ne 0 -or !$result.ok -or $result.error -or $result.errors.Count -or !$result.passed.Count) {
    $result.passed | Select-Object -Last 2
    $result.errors
    throw "Test failure $($result.error)"
}

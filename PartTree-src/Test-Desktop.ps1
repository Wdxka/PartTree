# Run the signed-in workflow with an isolated vault and simulated account.
[CmdletBinding()]
param([switch]$Release,[switch]$PreviewFixtures)
$ErrorActionPreference = 'Stop'
$base = Split-Path -LiteralPath $PSScriptRoot
if ($Release) {
    $identity = ([xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'app.manifest') -Raw)).assembly.assemblyIdentity
    $file = Join-Path $base ("PartTree-NAS-" + ([version]$identity.version).ToString(3) + '.exe')
} else {
    $base = Join-Path $base 'outputs\desktop-check'
    $file = Join-Path $base 'PreviewNas.exe'
}
$start = Get-Date
$arguments = @('--self-test')
if ($PreviewFixtures) { $arguments += '--preview-fixtures' }
$process = Start-Process -FilePath $file -ArgumentList $arguments -WindowStyle Hidden -WorkingDirectory $base -PassThru -Wait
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

# Verify deletion independently of the renderer. Use the same synthetic
# numeric identity as GitHubSession's test-only account provider.
$sha = [Security.Cryptography.SHA256]::Create()
try { $trashUser = 1L + [BitConverter]::ToUInt32($sha.ComputeHash([Text.Encoding]::ASCII.GetBytes('trash-member')),0) }
finally { $sha.Dispose() }
$trash = Join-Path $run.FullName "accounts\$trashUser"
$vault = Join-Path $trash 'vault'
$index = Get-Content -LiteralPath (Join-Path $vault 'projects.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($index.projects.Count -or $index.current -or $index.removedProjects.Count -or $index.trashRevision -lt 2) {
    throw 'Expected empty account after clearing trash'
}
foreach ($folder in 'manifests','objects','repos') {
    if (@(Get-ChildItem -LiteralPath (Join-Path $vault $folder) -File -Recurse -Force).Count) { throw "Remaining content in $folder" }
}
if (@(Get-ChildItem -LiteralPath $vault -Force | Where-Object { $_.Name -match '^(trash-|purge-)' }).Count) {
    throw 'Unexpected incomplete cleanup'
}
$queue = Get-Content -LiteralPath (Join-Path $trash 'nas-outbox.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($queue.items.Count -or $queue.rules.Count) { throw 'Deleted project still in upload queue' }
Write-Output 'Verified an empty project index, Git store, snapshot store and queue after deletion'
# Only the synthetic original belongs in the local pre-save directory.
$backupFiles = @(Get-ChildItem -LiteralPath (Join-Path $run.FullName 'sw-recovery') -Recurse -File)
if ($backupFiles.Count -ne 1 -or $backupFiles[0].Name -ne '上壳.SLDPRT' -or
    [IO.File]::ReadAllText($backupFiles[0].FullName) -cne 'test part') {
    throw 'SW pre-save copy is missing, changed or duplicated'
}
Write-Output 'Verified isolated SW pre-save copy'
$workingPart = Join-Path $run.FullName 'fixture\零件\上壳.SLDPRT'
if ([IO.File]::ReadAllText($workingPart) -cne 'modified part') {
    throw 'Project removal, re-import or restoration changed the working copy.'
}
Write-Output 'Verified original working copy after removal and re-import'
# Read the final archive independently of the writer, after the working copy changed.
$packages = @(Get-ChildItem -LiteralPath (Join-Path $run.FullName 'deliveries') -File)
if ($packages.Count -ne 1 -or $packages[0].Extension -ne '.zip') { throw 'Expected one complete delivery ZIP' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($packages[0].FullName)
try {
    function Read-DeliveryText([string]$EntryName) {
        $reader = [IO.StreamReader]::new($zip.GetEntry($EntryName).Open(),[Text.Encoding]::UTF8)
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    $body = Read-DeliveryText 'manifest.json'
    $meta = $body | ConvertFrom-Json
    $csv = Read-DeliveryText '文件清单.csv'
    $info = Read-DeliveryText '交付说明.txt'
    if ($meta.version -ne 'R02' -or $meta.count -ne 2 -or $zip.Entries.Count -ne 5 -or
        $meta.files.code -notcontains 'MECH-0042' -or $csv -notmatch 'MECH-0042' -or
        ($body+$csv+$info) -match 'MECH-0099|shared-test|feedback|\.git\\|[a-z]:\\') {
        throw 'Unexpected delivery metadata, file count or local information'
    }
    foreach ($row in $meta.files) {
        $entry = $zip.GetEntry($row.path)
        if (!$row.path.StartsWith('CAD/') -or $entry.Length -ne $row.bytes) { throw 'Invalid CAD entry' }
        $stream = $entry.Open()
        try {
            if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $row.sha256) {
                throw 'Unverified delivery contents'
            }
        } finally { $stream.Dispose() }
        Write-Output ("Verified " + $row.path + " " + $row.code)
    }
    if ((Read-DeliveryText 'CAD/零件/上壳.SLDPRT') -ne 'modified part') { throw 'Wrong CAD revision' }
} finally { $zip.Dispose() }

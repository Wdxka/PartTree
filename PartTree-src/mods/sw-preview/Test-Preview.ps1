<#
.SYNOPSIS
Run the release EXE with isolated project copies of the installed SW 2024 tutorials.
.DESCRIPTION
Requires a Windows desktop with the SW thumbnail provider and 64-bit eDrawings.
Build with PartTree-src\build.ps1 -Release first. No running SW session is needed.
#>
[CmdletBinding()]
param(
    [string]$TutorialRoot = (Join-Path $env:PUBLIC 'Documents\SOLIDWORKS\SOLIDWORKS 2024\samples\tutorial')
)
$ErrorActionPreference='Stop'
$src = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$repo = Split-Path -Parent $src
$identity = ([xml](Get-Content -LiteralPath (Join-Path $src 'app.manifest') -Raw)).assembly.assemblyIdentity
$exe = Get-Item -LiteralPath (Join-Path $repo ('PartTree-NAS-' + ([version]$identity.version).ToString(3) + '.exe'))
if ($exe.VersionInfo.FileVersion -ne $identity.version) { throw 'Build the matching release EXE first.' }
if (![type]::GetTypeFromProgID('EModelView.EModelViewControl',$false)) { throw 'Install 64-bit eDrawings to run this optional test.' }
$samples = [ordered]@{
    'assembly.sldasm' = 'EDraw\claw\claw-mechanism.sldasm'
    'part.sldprt' = 'introtosw\pressure_plate.sldprt'
    'revision.sldprt' = 'EDraw\claw\claw.sldprt'
    'sheets.slddrw' = 'advdrawings\foodprocessor.slddrw'
}
$exchange = [ordered]@{
    'gasket.igs' = 'importexport\gasket.igs'
    'housing.x_b' = 'featureworks\housing.x_b'
    'base.dwg' = 'fromautocad\7550-021.dwg'
    'rainbow.dxf' = 'importexport\rainbow.dxf'
}
if (!($exchange.Values | Where-Object { !(Test-Path -LiteralPath (Join-Path $TutorialRoot $_)) })) {
    foreach ($entry in $exchange.GetEnumerator()) { $samples.Add($entry.Key,$entry.Value) }
}
$work = New-Item -ItemType Directory -Path (Join-Path $repo ('outputs\preview-check-'+[guid]::NewGuid().ToString('N').Substring(0,8)))
$runner = New-Item -ItemType Directory -Path (Join-Path $work.FullName 'PartTree-src')
$fixtures = New-Item -ItemType Directory -Path (Join-Path $work.FullName 'preview-fixtures')
$hashes = @{}
foreach ($sample in $samples.GetEnumerator()) {
    $source = Join-Path $TutorialRoot $sample.Value
    $copy = Join-Path $fixtures.FullName $sample.Key
    $hashes[$source] = (Get-FileHash -LiteralPath $source).Hash
    Copy-Item -LiteralPath $source -Destination $copy
    (Get-Item -LiteralPath $copy).IsReadOnly = $false
    $hashes[$copy] = $hashes[$source]
}
foreach ($name in 'Test-Desktop.ps1','app.manifest') {
    Copy-Item -LiteralPath (Join-Path $src $name) -Destination $runner.FullName
}
$binary = Join-Path $work.FullName $exe.Name
Copy-Item -LiteralPath $exe.FullName -Destination $binary
if ((Get-FileHash -LiteralPath $binary).Hash -ne (Get-FileHash -LiteralPath $exe.FullName).Hash) { throw 'Release copy mismatch' }
try {
    # Verify binary branch exchange, including a modify/delete conflict, in
    # two local repositories before launching the viewer on the same inputs.
    $check = Join-Path $work.FullName 'SyncChecks.exe'
    $sources = 'Store','TransferProgress','GitRunner','GitVault','GitHubLink','Bootstrap','NasStore','SharedGraph','SharedFetch',
        'NasSettings','NasOutbox','NasProbe','LegacyImport','GitHubManifest','RemoteSources','LocationPreview',
        'ExplorerPicker','Resolution','SyncChecks' | ForEach-Object { Join-Path $src "$_.cs" }
    & "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /main:PartTree.SyncChecks "/out:$check" @sources
    if ($LASTEXITCODE) { throw 'Binary collaboration checks did not compile.' }
    & $check --tutorial
    if ($LASTEXITCODE) { throw 'Binary collaboration checks failed.' }
    $messages = & (Join-Path $runner.FullName 'Test-Desktop.ps1') -Release -PreviewFixtures
    $messages | Write-Output
    $run = [string]$messages[0]
    $report = Get-Content -LiteralPath (Join-Path $run 'report.json') -Encoding UTF8 -Raw | ConvertFrom-Json
    foreach ($check in 'eDrawings 真实零件','eDrawings 真实装配体','eDrawings 真实工程图','交互查看窗口保持打开','切回 R01','快速连续选文件','评审预览一键切换','远端 S01 预览','真实 SW 远端变更','真实 SW 教程副本重新导入') {
        if (!($report.passed -like "$check*")) { throw "Missing preview check: $check" }
    }
    foreach ($name in 'preview-part','preview-assembly','preview-drawing','preview-wide','preview-missing','preview-review','remote-preview','trash-tutorial') {
        $png = Get-Item -LiteralPath (Join-Path $run ($name + '.png'))
        if ($png.Length -lt 4096) { throw "Missing screenshot $name" }
    }
    if (@(Get-ChildItem -LiteralPath (Join-Path $run 'sw-preview-tmp') -Force).Count) { throw 'Staged CAD files remain after exit.' }
    if (Get-Process -Name $exe.BaseName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $binary }) { throw 'A preview worker is still running.' }
    & (Join-Path $src 'VerifyGit.ps1') -Root $run
    Write-Output 'PASS isolated release, thumbnails, 3D views, sheets, revision changes, close and cleanup'
} finally {
    foreach ($entry in $hashes.GetEnumerator()) {
        if ((Get-FileHash -LiteralPath $entry.Key).Hash -ne $entry.Value) { throw "Test input was modified: $($entry.Key)" }
    }
    Write-Output "Verified SHA-256 of $($samples.Count) original tutorials and all input copies"
}

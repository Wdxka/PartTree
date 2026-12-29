<#
.SYNOPSIS
Build and verify PartTree with synthetic local data. No live NAS or GitHub access.
.DESCRIPTION
Run with PowerShell 7, Node.js, Git for Windows, .NET Framework 4.8 and WebView2.
-Headless tests the native components and Node prototype only.
-Release builds the versioned desktop EXE for the full suite.
#>
[CmdletBinding()]
param([switch]$Headless, [switch]$Release)
$ErrorActionPreference = 'Stop'
$root = Split-Path -LiteralPath $PSScriptRoot
$out = New-Item -ItemType Directory -Path (Join-Path $root ('outputs\qa-' + [guid]::NewGuid().ToString('N').Substring(0,8)))
Write-Output $out.FullName
$report = [ordered]@{ status='running'; started=[DateTime]::UtcNow.ToString('o'); native=@(); desktop=0; prototype=0 }
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location -LiteralPath $PSScriptRoot
try {
    $mod = Join-Path $PSScriptRoot 'mods\sw-preview'
    foreach ($script in Get-ChildItem -LiteralPath $PSScriptRoot,$mod -File -Filter '*.js') {
        & node --check $script.FullName
        if ($LASTEXITCODE) { throw "Syntax check failed for $($script.Name)" }
    }
    $html = Get-Content -LiteralPath (Join-Path $mod 'index.html') -Encoding UTF8 -Raw
    $frame = [regex]::Match($html, '(?s)<script>(.+?)</script>')
    if (!$frame.Success) { throw 'Missing preview frame' }
    $frame.Groups[1].Value | & node --check
    if ($LASTEXITCODE) { throw 'Syntax check failed in the preview iframe' }
    $suites = @('StoreChecks','GitChecks','TrashChecks','NasChecks','NasListChecks','NasRaceChecks','RemoteChecks','SyncChecks','GitHubPushChecks','EngineeringChecks','SwChecks','PreviewChecks')
    if (!$Headless) { $suites += 'ExplorerChecks' }
    foreach ($name in $suites) {
        $exe = Join-Path $out.FullName "$name.exe"
        $options = @('/nologo','/codepage:65001','/r:System.Web.Extensions.dll',"/out:$exe")
        $files = @('Store.cs','TransferProgress.cs','GitRunner.cs','GitVault.cs','GitHubLink.cs',"$name.cs")
        if ($name -eq 'GitHubPushChecks') {
            $options += '/main:PartTree.Program'
        } else {
            $options += '/r:System.Windows.Forms.dll','/r:System.Drawing.dll',"/main:PartTree.$name"
            $files += 'Bootstrap.cs','NasStore.cs','SharedGraph.cs','NasProbe.cs','NasSettings.cs','LegacyImport.cs','NasOutbox.cs','Resolution.cs'
        }
        if ($name -eq 'TrashChecks') {
            $files += 'ProjectTrash.cs','TrashTransaction.cs'
            $options += '/define:TRASH_TEST'
        }
        if ($name -eq 'ExplorerChecks') { $files += 'ExplorerPicker.cs' }
        if ($name -in 'RemoteChecks','SyncChecks') { $files += 'GitHubManifest.cs','SharedFetch.cs','RemoteSources.cs','LocationPreview.cs','ExplorerPicker.cs' }
        if ($name -eq 'PreviewChecks') {
            $files = @($files | Where-Object { $_ -ne 'PreviewChecks.cs' })
            $files += 'ModuleStore.cs','mods\sw-preview\PreviewService.cs','mods\sw-preview\PreviewWorker.cs','mods\sw-preview\PreviewChecks.cs'
            foreach ($item in 'manifest.json','index.html') {
                $options += "/resource:mods\sw-preview\$item,sw-preview.$item"
            }
        }
        if ($name -eq 'StoreChecks') { $files += 'CadMonitor.cs','SwFiles.cs' }
        if ($name -eq 'SwChecks') {
            $files += 'SolidWorks2024.cs','SwWorker.cs','SwFiles.cs','SwProtection.cs','SwFixture.cs','NasCollab.cs'
        }
        if ($name -eq 'EngineeringChecks') {
            $options += '/r:System.IO.Compression.dll'
            $files += 'DeliveryPack.cs'
        }
        if ($name -eq 'NasRaceChecks') { $options += '/define:NAS_TEST' }
        & $compiler @options @files
        if ($LASTEXITCODE) { throw "$name did not compile" }
        & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out.FullName "$name.log")
        if ($LASTEXITCODE) { throw "$name failed" }
        $report.native += $name
    }
    $fixture = Get-ChildItem -LiteralPath $out.FullName -Directory -Filter 'nas-check-*' | Select-Object -First 1
    if (!$fixture) { throw 'Missing Git fixture' }
    & '.\VerifyGit.ps1' -Root $fixture.FullName
    $js = & node (Join-Path $root '本地测试-PartTree.mjs') $out.FullName
    if ($LASTEXITCODE) { throw 'Local prototype test failed' }
    $model = ($js -join [Environment]::NewLine) | ConvertFrom-Json
    if (!$model.tests.Count -or @($model.tests | Where-Object { !$_.pass }).Count) { throw 'Local prototype regression' }
    $report.prototype = $model.tests.Count
    Write-Output "PASS $($report.prototype) Node prototype checks"
    if (!$Headless) {
        & '.\build.ps1' -Release:$Release
        $messages = & '.\Test-Desktop.ps1' -Release:$Release
        $messages | Write-Output
        $dir = [string]$messages[0]
        $result = Get-Content -LiteralPath (Join-Path $dir 'report.json') -Encoding UTF8 -Raw | ConvertFrom-Json
        & '.\VerifyGit.ps1' -Root $dir
        $others = Get-ChildItem -LiteralPath (Join-Path $dir 'accounts') -Directory
        foreach ($account in $others) {
            $state = Get-Content -LiteralPath (Join-Path $account.FullName 'vault\projects.json') -Encoding UTF8 -Raw | ConvertFrom-Json
            if (@($state.projects | Where-Object { !$_.demo }).Count) {
                & '.\VerifyGit.ps1' -Root $account.FullName
            }
        }
        $report.desktop = $result.passed.Count
        $report.run = $dir
    }
    $report.status = 'passed'
    Write-Output "PASS $($report.native.Count) native suites and Git integrity"
} catch {
    $report.status='failed'
    $report.error=$_.Exception.Message
    throw
} finally {
    Pop-Location
    $report.finished=[DateTime]::UtcNow.ToString('o')
    $report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out.FullName 'summary.json') -Encoding utf8
}

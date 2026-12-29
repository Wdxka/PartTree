<#
.SYNOPSIS
Checks the Git metadata in an isolated test run. -Root is the directory containing vault.
.EXAMPLE
# Run from PartTree-src in PowerShell. No desktop, NAS or GitHub connection required.
$dir = New-Item -ItemType Directory -Path ("..\outputs\check-" + [guid]::NewGuid().ToString('N'))
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $dir.FullName 'NasChecks.exe'
& $csc /nologo /codepage:65001 /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /main:PartTree.NasChecks "/out:$exe" Bootstrap.cs Store.cs TransferProgress.cs GitRunner.cs GitHubLink.cs GitVault.cs LegacyImport.cs NasStore.cs SharedGraph.cs NasProbe.cs NasChecks.cs
if ($LASTEXITCODE) { throw 'Compilation failed' }
& $exe
if ($LASTEXITCODE) { throw 'Synthetic check failed' }
$run = Get-ChildItem -LiteralPath $dir.FullName -Directory -Filter 'nas-check-*'
.\VerifyGit.ps1 -Root $run.FullName
.NOTES
Compile each of GitChecks, StoreChecks, NasListChecks and NasRaceChecks separately
by replacing NasChecks in the compiler arguments. Add /define:NAS_TEST for NasRaceChecks.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $Root
)

$ErrorActionPreference = 'Stop'

function Assert-Check([bool] $Condition, [string] $Message) {
    if (-not $Condition) { throw $Message }
}

function Test-Under([string] $Path, [string] $Parent) {
    $Path = $Path.TrimEnd('\', '/')
    $Parent = $Parent.TrimEnd('\', '/')
    return $Path.Equals($Parent, [StringComparison]::OrdinalIgnoreCase) -or
        $Path.StartsWith($Parent + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
}

function Assert-LocalItem([string] $Path, [bool] $Directory) {
    $item = Get-Item -LiteralPath $Path -Force
    Assert-Check ($item.PSIsContainer -eq $Directory) "Unexpected filesystem entry: $Path"
    Assert-Check (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) "Linked path is not allowed: $Path"
}

function Invoke-ReadGit([string] $Repository, [string[]] $Arguments) {
    $result = & $git '--no-replace-objects' '--no-lazy-fetch' "--git-dir=$Repository" @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Git command failed in $Repository ($LASTEXITCODE): $($Arguments -join ' ')" }
    return $result
}

function Assert-SameKeys($Expected, $Actual, [string] $Context) {
    foreach ($key in $Expected.Keys) {
        Assert-Check ($Actual.ContainsKey($key)) "Missing entry in ${Context}: $key"
    }
    foreach ($key in $Actual.Keys) {
        Assert-Check ($Expected.ContainsKey($key)) "Unexpected entry in ${Context}: $key"
    }
}

$rootPath = (Resolve-Path -LiteralPath $Root).ProviderPath
foreach ($folder in @('ApplicationData', 'LocalApplicationData', 'CommonApplicationData')) {
    $applicationData = [Environment]::GetFolderPath($folder)
    if ($applicationData) {
        Assert-Check (-not (Test-Under $rootPath $applicationData)) 'Use an isolated --self-test output directory outside AppData.'
    }
}
for ($directory = [IO.DirectoryInfo]::new($rootPath); $null -ne $directory; $directory = $directory.Parent) {
    Assert-LocalItem $directory.FullName $true
}

$git = (Get-Command git -CommandType Application | Select-Object -First 1).Source
foreach ($name in @('GIT_DIR', 'GIT_COMMON_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_NAMESPACE', 'GIT_OBJECT_DIRECTORY', 'GIT_ALTERNATE_OBJECT_DIRECTORIES', 'GIT_GRAFT_FILE', 'GIT_REPLACE_REF_BASE')) {
    Assert-Check (-not [Environment]::GetEnvironmentVariable($name)) "Unset $name before inspecting an isolated repository."
}
$vault = Join-Path $rootPath 'vault'
$projectFile = Join-Path $vault 'projects.json'
$repoRoot = Join-Path $vault 'repos'
$manifestRoot = Join-Path $vault 'manifests'
Assert-LocalItem $vault $true
Assert-LocalItem $repoRoot $true
Assert-LocalItem $manifestRoot $true
Assert-LocalItem $projectFile $false
$state = Get-Content -LiteralPath $projectFile -Raw -Encoding UTF8 | ConvertFrom-Json
$projects = @($state.projects | Where-Object { $_ -and -not $_.demo })
Assert-Check ($projects.Count -gt 0) 'No non-demo projects were found in the self-test vault.'

$expectedRepos = @{}
foreach ($project in $projects) {
    $projectId = [string] $project.id
    Assert-Check ($projectId -cmatch '^[A-Za-z0-9_-]+$') "Invalid project ID: $projectId"
    $expectedRepos.Add("$projectId.git", $project)
}
$actualRepos = @{}
foreach ($entry in Get-ChildItem -LiteralPath $repoRoot -Force) {
    Assert-LocalItem $entry.FullName $true
    $actualRepos.Add($entry.Name, $entry.FullName)
}
Assert-SameKeys $expectedRepos $actualRepos 'vault repositories'

foreach ($name in $expectedRepos.Keys) {
    $project = $expectedRepos[$name]
    $repository = $actualRepos[$name]
    foreach ($entry in Get-ChildItem -LiteralPath $repository -Force -Recurse) {
        Assert-Check (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) "Linked repository entry: $($entry.FullName)"
    }
    foreach ($path in @('commondir', 'objects/info/alternates', 'objects/info/http-alternates', 'info/grafts')) {
        Assert-Check (-not (Test-Path -LiteralPath (Join-Path $repository $path))) "External object storage or substituted history in ${name}: $path"
    }
    Assert-Check ((Invoke-ReadGit $repository @('rev-parse', '--is-bare-repository')) -ceq 'true') "Expected a bare repository: $name"
    $null = Invoke-ReadGit $repository @('fsck', '--full', '--strict', '--no-reflogs')

    $versions = @{}
    foreach ($version in $project.commits) { $versions.Add($version.id, $version) }
    Assert-Check ($versions.Count -gt 0) "No versions in project: $name"
    $observed = @{}
    $seenObjects = @{}
    $parentsByVersion = @{}
    $objects = @{}
    foreach ($record in Invoke-ReadGit $repository @('cat-file', '--batch-all-objects', '--batch-check=%(objectname) %(objecttype)')) {
        $oid, $type = $record -split ' ', 2
        Assert-Check ($oid -cmatch '^(?:[a-f0-9]{40}|[a-f0-9]{64})$') "Invalid object ID in ${name}: $oid"
        $objects.Add($oid, $type)
    }

    foreach ($commit in @($objects.Keys | Where-Object { $objects[$_] -ceq 'commit' })) {
        $seenObjects[$commit] = $true
        $header = ((Invoke-ReadGit $repository @('cat-file', 'commit', $commit)) -join "`n") -split "`n`n", 2
        $treeLine = @($header[0] -split "`n" | Where-Object { $_ -cmatch '^tree ' })
        Assert-Check ($treeLine.Count -eq 1) "Invalid tree header in $commit"
        $seenObjects[$treeLine[0].Substring(5)] = $true

        $files = @{}
        foreach ($line in Invoke-ReadGit $repository @('ls-tree', $commit)) {
            Assert-Check ($line -cmatch '^100644 blob ([a-f0-9]+)\t(manifest\.json|version\.json)$') "Unexpected Git tree entry in ${commit}: $line"
            $blob, $file = $Matches[1], $Matches[2]
            $files.Add($file, $blob)
            $seenObjects[$blob] = $true
        }
        Assert-Check ($files.Count -eq 2) "Expected exactly two JSON files in $commit"
        $metadata = (Invoke-ReadGit $repository @('cat-file', 'blob', $files['version.json'])) -join "`n" | ConvertFrom-Json
        $versionId = [string] $metadata.id
        Assert-Check ($versionId -and $versions.ContainsKey($versionId)) "Unexpected version ID in ${commit}: $versionId"
        $version = $versions[$versionId]
        $key = [string] $metadata.key
        Assert-Check ($versionId -ceq $version.id -and $key -ceq $version.key -and $key -cmatch '^[a-f0-9]{64}$') "Version metadata mismatch in $commit"
        $manifest = Join-Path $manifestRoot "$key.json"
        Assert-LocalItem $manifest $false
        $manifestHash = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant()
        Assert-Check ($manifestHash -ceq $key) "Vault manifest SHA256 mismatch: $manifest"
        $blobHash = Invoke-ReadGit $repository @('hash-object', '--no-filters', '--', $manifest)
        Assert-Check ($files['manifest.json'] -ceq $blobHash) "Git manifest bytes differ from the vault for $name/$versionId"
        $observed.Add($versionId, $commit)
        $parentsByVersion[$versionId] = @($header[0] -split "`n" |
            Where-Object { $_ -cmatch '^parent ' } | ForEach-Object { $_.Substring(7) })
    }
    Assert-SameKeys $versions $observed "versions of $name"
    foreach ($versionId in $versions.Keys) {
        $expectedParents = @(
            foreach ($parent in $versions[$versionId].parents) {
                Assert-Check ($observed.ContainsKey($parent)) "Unknown parent $parent for $name/$versionId"
                $observed[$parent]
            }
        )
        Assert-Check (($parentsByVersion[$versionId] -join ' ') -ceq ($expectedParents -join ' ')) "Wrong parent order or ancestry for $name/$versionId"
    }

    $expectedRefs = @{}
    foreach ($branch in $project.branches) {
        Assert-Check ($branch.id -cmatch '^[A-Za-z0-9_-]+$') "Invalid branch ID: $($branch.id)"
        Assert-Check ($observed.ContainsKey($branch.head)) "Unknown head for branch $($branch.id)"
        if ($branch.PSObject.Properties['draft'] -and $branch.draft) {
            Assert-Check ($branch.id -cne 'main' -and @($project.commits | Where-Object { $_.b -ceq $branch.id }).Count -eq 0) "Draft has history: $($branch.id)"
            continue
        }
        $ref = if ($branch.id -ceq 'main') { 'refs/heads/main' } else { 'refs/heads/work/' + $branch.id }
        $expectedRefs.Add($ref, $observed[$branch.head])
    }
    Assert-Check ($expectedRefs.ContainsKey('refs/heads/main')) "Missing main branch for $name"
    $releaseNumber = 0
    foreach ($release in $project.releases) {
        ++$releaseNumber
        Assert-Check ($observed.ContainsKey($release.ref)) "Unknown version for release $releaseNumber"
        $expectedRefs.Add(('refs/tags/release/{0:D4}' -f $releaseNumber), $observed[$release.ref])
    }
    $actualRefs = @{}
    foreach ($line in Invoke-ReadGit $repository @('for-each-ref', '--format=%(refname) %(objectname)')) {
        $ref, $oid = $line -split ' ', 2
        Assert-Check ($expectedRefs.Keys -ccontains $ref) "Unexpected ref in ${name}: $ref"
        if ($ref.StartsWith('refs/tags/release/', [StringComparison]::Ordinal)) {
            $peeled = Invoke-ReadGit $repository @('rev-parse', '--verify', "$ref^{commit}")
            while ($objects[$oid] -ceq 'tag') {
                $seenObjects[$oid] = $true
                $tagHeader = @(Invoke-ReadGit $repository @('cat-file', 'tag', $oid))[0]
                Assert-Check ($tagHeader -cmatch '^object ([a-f0-9]+)$') "Invalid tag object in $ref"
                $oid = $Matches[1]
            }
            $oid = $peeled
        }
        Assert-Check ($oid -ceq $expectedRefs[$ref]) "Wrong target for $ref in $name"
        $actualRefs.Add($ref, $oid)
    }
    Assert-SameKeys $expectedRefs $actualRefs "refs of $name"
    $head = Invoke-ReadGit $repository @('symbolic-ref', 'HEAD')
    Assert-Check ($head -ceq 'refs/heads/main') "HEAD is not linked to main in $name"
    Assert-SameKeys $seenObjects $objects "Git objects of $name (only version metadata and release tags are permitted)"
    Write-Output ("PASS {0}: {1} commits, {2} branches, {3} releases, {4} metadata objects, fsck clean" -f $name, $versions.Count, ($expectedRefs.Count-$releaseNumber), $releaseNumber, $objects.Count)
}

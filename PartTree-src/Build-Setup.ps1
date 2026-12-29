param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$v=([xml](Get-Content -Raw -LiteralPath "$PSScriptRoot\app.manifest")).assembly.assemblyIdentity.version
$version=([version]$v).ToString(3)
$target="$root\PartTree-Setup-$version-x64.exe"
$packagePath=(Resolve-Path -LiteralPath $Package).Path
$exe="PartTree-NAS-$version.exe"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=[IO.Compression.ZipFile]::OpenRead($packagePath)
try{
    $stream=$zip.GetEntry($exe).Open()
    if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath "$root\$exe").Hash){throw 'Package mismatch'}
}finally{$zip.Dispose()}
$meta="$root\outputs\Setup-$version.cs"
"[assembly:System.Reflection.AssemblyVersion(""$v"")]`n[assembly:System.Reflection.AssemblyTitle(""PartTree Setup"")]" | Set-Content -LiteralPath $meta -Encoding utf8
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /r:System.IO.Compression.dll /r:Microsoft.CSharp.dll "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$PSScriptRoot\parttree.ico" "/resource:$packagePath,package.zip" "/out:$target" "$PSScriptRoot\Setup.cs" $meta
if($LASTEXITCODE){throw 'Setup build failed'}
Get-FileHash -LiteralPath $target

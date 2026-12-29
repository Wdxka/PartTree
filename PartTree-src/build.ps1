param([switch]$Release)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
  $sdk = 'packages\webview2'
  $source = 'packages\WebView2.nupkg'
  $hash = '911A472128C82AC8BAA0C486C23342CC9DD6E7DC50D754E676726642CA065C60'
  if (!(Test-Path -LiteralPath $source)) {
    New-Item -ItemType Directory -Path '.\packages' -Force | Out-Null
    Invoke-WebRequest -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.3650.58/microsoft.web.webview2.1.0.3650.58.nupkg' -OutFile $source
  }
  if ((Get-FileHash -LiteralPath $source).Hash -ne $hash) { throw 'Unexpected WebView2 package' }
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  if (!(Test-Path -LiteralPath $sdk)) { [IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path $source).Path,(Join-Path $PSScriptRoot $sdk)) }
  Add-Type -AssemblyName System.Drawing
  $buffers = foreach ($size in @(16,24,32,48,64,128,256)) {
    $image = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($image)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size/64.0,$size/64.0)
    $shape = [Drawing.Drawing2D.GraphicsPath]::new()
    $shape.AddArc(1,1,26,26,180,90)
    $shape.AddArc(37,1,26,26,270,90)
    $shape.AddArc(37,37,26,26,0,90)
    $shape.AddArc(1,37,26,26,90,90)
    $shape.CloseFigure()
    $ground = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(5,5),[Drawing.Point]::new(58,60),[Drawing.Color]::FromArgb(50,126,238),[Drawing.Color]::FromArgb(18,58,143))
    $g.FillPath($ground,$shape)
    foreach ($lv in 2,1,0) {
      $y = 10+11*$lv
      $br = [Drawing.SolidBrush]::new(@([Drawing.Color]::White,[Drawing.Color]::FromArgb(164,211,255),[Drawing.Color]::FromArgb(101,167,253))[$lv])
      $g.FillPolygon($br,[Drawing.Point[]]@([Drawing.Point]::new(32,$y),[Drawing.Point]::new(55,($y+11)),[Drawing.Point]::new(32,($y+22)),[Drawing.Point]::new(9,($y+11))))
      $br.Dispose()
    }
    $m=[IO.MemoryStream]::new()
    $image.Save($m,[Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{size=($size%256);data=$m.ToArray()}
    $m.Dispose()
    $g.Dispose()
    $shape.Dispose()
    $ground.Dispose()
    $image.Dispose()
  }
  $writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'parttree.ico')))
  try {
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]$buffers.Count)
    $offset=6+16*$buffers.Count
    foreach ($item in $buffers) {
      $writer.Write([byte]$item.size)
      $writer.Write([byte]$item.size)
      $writer.Write([int16]0)
      $writer.Write([int16]1)
      $writer.Write([int16]32)
      $writer.Write([int]$item.data.Length)
      $writer.Write([int]$offset)
      $offset+=$item.data.Length
    }
    foreach($item in $buffers){$writer.Write([byte[]]$item.data)}
  } finally { $writer.Dispose() }
  $identity = ([xml](Get-Content -LiteralPath 'app.manifest' -Raw)).assembly.assemblyIdentity
  $version = ([version]$identity.version).ToString(3)
  $target=if ($Release) { "..\PartTree-NAS-$version.exe" } else { '..\outputs\desktop-check\PreviewNas.exe' }
  if (!$Release) { New-Item -Path '..\outputs\desktop-check' -ItemType Directory -Force | Out-Null }
  $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
  $opts = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',"/out:$target",'/win32icon:parttree.ico','/win32manifest:app.manifest','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Web.Extensions.dll')
  $opts += '/reference:System.Security.dll','/reference:System.IO.Compression.dll'
  foreach ($dll in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll') {
    $opts += "/reference:$sdk\lib\net462\$dll"
    $opts += "/resource:$sdk\lib\net462\$dll,$dll"
  }
  $opts += "/resource:$sdk\runtimes\win-x64\native\WebView2Loader.dll,WebView2Loader.dll"
  foreach ($name in 'index.html','app.js','transfers.js','projects.js','remotes.js','community.js','nas.js','engineering.js','solidworks.js','checks.js','ui.css','Tasks.html','Demo.html','Workflow.svg') { $opts += "/resource:$name,$name" }
  foreach ($name in 'LICENSE.txt','NOTICE.txt') { $opts += "/resource:$sdk\$name,$name" }
  $opts += '/define:SW_PREVIEW', 'mods\sw-preview\PreviewService.cs', 'mods\sw-preview\PreviewWorker.cs'
  foreach ($name in 'manifest.json','index.html','bridge.js') { $opts += "/resource:mods\sw-preview\$name,sw-preview.$name" }
  & $csc @opts Bootstrap.cs Desktop.cs ExplorerPicker.cs LocationPreview.cs ProjectTrash.cs TrashTransaction.cs Store.cs TransferProgress.cs CadMonitor.cs GitRunner.cs GitVault.cs LegacyImport.cs NasSettings.cs GitHubLink.cs GitHubSession.cs ModuleStore.cs FeedbackStore.cs NasStore.cs SharedGraph.cs SharedFetch.cs RemoteSources.cs RemoteDesktop.cs RemoteFixture.cs GitHubManifest.cs NasCollab.cs NasProbe.cs NasOutbox.cs DeliveryPack.cs Resolution.cs SolidWorks2024.cs SwWorker.cs SwFiles.cs SwProtection.cs SwFixture.cs
  if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
  $binary = Get-Item -LiteralPath $target
  if ($binary.VersionInfo.FileVersion -ne $identity.version) { throw 'Assembly and manifest version mismatch' }
  $binary | Select-Object FullName, Length
} finally { Pop-Location }

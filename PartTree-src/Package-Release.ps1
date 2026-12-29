# Package the existing release EXE and explicit public documents only.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -LiteralPath $PSScriptRoot
$identity = ([xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'app.manifest') -Raw)).assembly.assemblyIdentity
$version = ([version]$identity.version).ToString(3)
$exe = "PartTree-NAS-$version.exe"
$build = Get-Item -LiteralPath (Join-Path $root $exe)
if ($build.VersionInfo.FileVersion -ne $identity.version) { throw 'Build the matching release EXE first.' }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$name = "PartTree-NAS-$version-试用包"
$target = Join-Path $root "$name.zip"
if (Test-Path -LiteralPath $target) {
    $target = Join-Path $root ($name + '-' + [guid]::NewGuid().ToString('N').Substring(0,8) + '.zip')
}
$stage = New-Item -ItemType Directory -Path (Join-Path $root ('outputs\distribution-' + [guid]::NewGuid().ToString('N').Substring(0,8)))
$files = [ordered]@{}
foreach ($item in @($exe, 'PartTree-NAS-试用说明.md', 'PartTree-20轮工程优化记录.md', 'PartTree-模块扩展说明.md',
        '皮肤方案/工程蓝.json', '皮肤方案/松石绿.json', '皮肤方案/石墨橙.json')) {
    $files[$item] = Join-Path $root $item
}
$files['PartTree-使用流程图.svg'] = Join-Path $PSScriptRoot 'Workflow.svg'
$files['SW 模型预览 MOD 使用说明.md'] = Join-Path $PSScriptRoot 'mods\sw-preview\README.md'
foreach ($item in 'LICENSE.txt','NOTICE.txt') {
    $files["WebView2/$item"] = Join-Path $PSScriptRoot "packages\webview2\$item"
}
$first = Join-Path $stage.FullName '开始使用.txt'
@"
PartTree $version  ·  Windows x64 测试版

请先将整个 ZIP 解压到本机，退出旧版并备份工作目录和 %LOCALAPPDATA%\PartTree\LocalPreview\v2。
运行 $exe，首次使用自己的 GitHub 账号登录。在空工作区或「切换项目」中点击「连接远端仓库」，选择 PartTree 共享项目或普通 CAD 文件夹。
按 F1 查看使用流程图，或用浏览器打开包内的 PartTree-使用流程图.svg。
可用「选 CAD 文件定位」选择总装文件，或在地址栏粘贴完整路径后按 Enter。请核对工程根目录，实际跟踪整个目录及其子目录。
已有项目不用重新导入。点「版本历史 → 打开目录」加入 STEP、STP、图纸或配套文件，可按 F5 检查。发现变化仅显示待上传，不自动创建版本。
点「上传变更」核对清单和说明，明确选择本机版本库或 NAS 共享。首次上传成功才建工作分支，后续更新沿用该分支。新建工作副本也要等上传才会建分支。
上传和下载时，上方进度条显示本批进度，下方细条显示当前文件的读写或校验进度。后台共享和自动拉取的进度在窗口顶部查看。
可填写机械项目自己的 GitHub 仓库并选择分支，读取版本清单。留空则只检查 NAS。图纸从 NAS 拉取。
默认每 30 秒检查并提醒。侧栏「远端仓库」可手动对比、拉取或开启自动拉取。更新只进入独立分支，需继续设计时选择「创建工作副本」。
两人协作时先共享同一个起点，再分别离线改图。同名分支分叉时自动拉取暂停，可在「远端仓库」选择跟随的路线。
「NAS 共享 → 收取分支」可一次收取多份已共享版本。点「合并到新副本」，按文件选择来源，在 SolidWorks 中整理同一零件、核对引用后再送审。
「切换项目」中右键、长按或点击「···」可从本机列表移除项目，保留原图和历史。要恢复，请点「已移除」→「恢复并打开」。
在「已移除」里可以逐个「彻底删除」，也可输入“清空”确认清空回收站。本机版本历史和待传数据清除后无法恢复，工作目录、SW 恢复副本和远端文件保留。
「项目文件」和「设计评审」中可预览原生 SW 文件。SW 模型预览 MOD 已内置，在「扩展模块」中可停用或重新启用。
预览图使用本机 SW 缩略图组件。交互查看需要 64 位 eDrawings。详见 SW 模型预览 MOD 使用说明.md。
需要 .NET Framework 4.8、Microsoft Edge WebView2 Runtime、Git for Windows 及 Git Credential Manager。
请只在有权限的共享目录中测试。NAS 默认比对 JSON 清单，仅上传新增或内容变化的文件。共享成员可取用完整版本，包括表格和文档，上传前核对目录范围及接收地址。
在 SolidWorks 2024 中完成模型重建与装配引用核对。需要时在「SW 保存保护」中按文件确认轻量自动保存。反馈将公开发布，请勿提交敏感资料。
双人协作、手动整理和交付流程见 PartTree-NAS-试用说明.md。

项目主页 https://github.com/Wdxka/PartTree
"@ | Set-Content -LiteralPath $first -Encoding utf8BOM
$files['开始使用.txt'] = $first
$sums = Join-Path $stage.FullName 'SHA256SUMS.txt'
$lines = foreach ($entry in $files.GetEnumerator()) {
    (Get-FileHash -LiteralPath $entry.Value -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $entry.Key
}
$lines | Set-Content -LiteralPath $sums -Encoding utf8
$files['SHA256SUMS.txt'] = $sums
$partial = Join-Path $stage.FullName 'release.partial'
$zip = [IO.Compression.ZipFile]::Open($partial, [IO.Compression.ZipArchiveMode]::Create, [Text.Encoding]::UTF8)
try {
    foreach ($entry in $files.GetEnumerator()) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$entry.Value,$entry.Key,[IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $zip.Dispose() }
$check = [IO.Compression.ZipFile]::OpenRead($partial)
try {
    if ($check.Entries.Count -ne $files.Count) { throw 'Wrong number of files in the package.' }
    foreach ($entry in $files.GetEnumerator()) {
        $stream = $check.GetEntry($entry.Key).Open()
        try {
            $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            if ($hash -ne (Get-FileHash -LiteralPath $entry.Value -Algorithm SHA256).Hash) { throw "Invalid file $($entry.Key)" }
        } finally { $stream.Dispose() }
    }
} finally { $check.Dispose() }
[IO.File]::Move($partial,$target)
Get-FileHash -LiteralPath $build.FullName,$target -Algorithm SHA256 | Select-Object Path,Hash

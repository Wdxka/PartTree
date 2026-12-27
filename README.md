# PartTree

面向小型机械设计团队的 Windows 版本管理工具。PartTree 为 SolidWorks 零件、装配体和工程图保存本地快照，用 Git 记录分支与版本关系，支持通过 Windows 文件共享交换经过校验的副本。

**当前版本为 0.4.0 测试版。** 首次登录需要 GitHub 账号。升级前请备份原有存档，第一个登录的账号将沿用旧版本机项目。

## 构建与运行

在 Windows x64 上安装 .NET Framework 4.8、Microsoft Edge WebView2 Runtime，以及带有 Git Credential Manager 的 Git for Windows。推荐使用 PowerShell 7。

```powershell
git clone https://github.com/Wdxka/PartTree.git
Set-Location PartTree
.\PartTree-src\build.ps1 -Release
.\PartTree-NAS-0.4.0.exe
```

首次构建会从 NuGet 下载固定版本的 WebView2 SDK，并验证包的 SHA-256。构建脚本会生成图标、嵌入界面和运行组件，程序根目录下的 EXE 可以单独分发。第三方组件许可请见「设置 → 组件许可」。

## 主要功能

- 本地记录 `.SLDPRT`、`.SLDASM` 和 `.SLDDRW` 文件。按内容去重，按项目和文件查看版本。
- 从历史版本创建独立工作副本，查看送审差异，驳回时生成待办。合入主线和发布正式版分开操作。
- 选择 NAS 地址并共享单个版本，另一台电脑可取出到新目录。外部引用需要在 SolidWorks 中核对。
- 将项目的 Git 分支、清单和发布标签手动推送至独立的 GitHub 仓库。CAD 文件本体不会随 Git 推送。
- 从「快速反馈」报告 Bug 或提交功能建议，使用当前账号在 [GitHub Issues](https://github.com/Wdxka/PartTree/issues) 公开发布。请勿包含内部资料。

阅读 [账号、反馈与协作说明](PartTree-NAS-试用说明.md) 或 [模块扩展说明](PartTree-模块扩展说明.md)。界面皮肤示例位于 [皮肤方案](皮肤方案/)。

## 隔离测试

```powershell
$run = Start-Process -FilePath .\PartTree-NAS-0.4.0.exe -ArgumentList '--self-test' -Wait -PassThru
$run.ExitCode
```

桌面自测在 `outputs/desktop-*` 生成合成数据、截图和 `report.json`。退出码为 0 表示通过。测试使用模拟登录和模拟 Issues，不会发布真实反馈。单独的存储与并发测试编译方法见 [VerifyGit.ps1](PartTree-src/VerifyGit.ps1)，本地推送测试见 [GitHubPushChecks.cs](PartTree-src/GitHubPushChecks.cs)。使用 Node.js 时，还可运行 `node .\本地测试-PartTree.mjs` 检查本地协作原型。

## 当前边界

本项目是桌面客户端。NAS 仅负责存储，版本共享需要手动确认。任务和审核状态仍保存在本机。软件不会自动合并 CAD 几何，也不会从远端自动覆盖本地版本。

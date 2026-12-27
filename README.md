# PartTree

面向小型机械设计团队的 Windows 桌面版本管理工具。PartTree 在本机保存 SolidWorks 零件、装配体和工程图的内容快照，用 Git 记录版本关系，通过普通 Windows 共享目录传递工程文件。NAS 只存储文件，无需常驻服务。

**0.5.0 测试版** · [使用说明](PartTree-NAS-试用说明.md) · [20 轮机械工程改进记录](PartTree-20轮工程优化记录.md) · [扩展模块](PartTree-模块扩展说明.md) · [皮肤方案](皮肤方案/)

## 从两个人同时改上壳开始

1. 两位工程师分别导入同一套设计的本地副本。在「版本历史」按分支、文件、提交人或编码查找版本。工作目录有内容变化才生成自动小版本。
2. 工程师甲修改卡扣，工程师乙修改开孔。两人分别保存设计，在提交时填写变更类型、影响范围和验证结果。可共享指定快照，或明确授权后续自动小版本共享。
3. 负责人在「NAS 共享」把同事的版本接为独立分支。只有源工作版本的基准清单与本机某个主线节点一致时才允许接入。其余版本仍能单独取出。
4. 在「设计评审」比较两个已保存版本，记录结论或创建待办。合入前核对共同版本、当前主线和送审版本。同一零件有冲突时，逐文件选定来源或在 SolidWorks 中手工整理。
5. 负责人确认合入后，单独选择打样、试产、量产等用途并完成发布检查。可导出保留 CAD 相对路径的 ZIP，内含发布时的编码、文件清单和 SHA-256 校验值。

首次登录需要 GitHub 账号。升级前请备份工作目录和整个本机存档，使用原项目持有人的账号。账号、任务、评审和负责人设置在本机隔离，NAS 读写由 Windows 文件权限决定。

## 构建与运行

Windows x64 需要 .NET Framework 4.8、Microsoft Edge WebView2 Runtime 和带 Git Credential Manager 的 Git for Windows。构建与测试推荐 PowerShell 7。

```powershell
git clone https://github.com/Wdxka/PartTree.git
Set-Location PartTree
.\PartTree-src\build.ps1 -Release
.\PartTree-NAS-0.5.0.exe
```

首次构建会从 NuGet 下载指定版本的 WebView2 SDK 并核对 SHA-256。EXE 已嵌入界面与 SDK 组件，目标电脑仍需上述运行环境。第三方许可见「设置 → 组件许可」。

## 隔离验证

需额外安装 Node.js 以检查界面脚本与协作原型。在仓库根目录运行以下任一命令。

```powershell
# 完整检查，包含构建发行版、隐藏窗口自测、ZIP 解包和各账号的 Git 核验
.\PartTree-src\Test-All.ps1 -Release

# 仅本机原生组件与 Node 协作原型
.\PartTree-src\Test-All.ps1 -Headless

# 复查已构建的发行版，不重新编译
.\PartTree-src\Test-Desktop.ps1 -Release
```

`outputs/qa-*/summary.json` 汇总原生测试、原型和桌面测试结果。发行版自测会在 `outputs/desktop-*` 生成截图和 `report.json`。测试使用合成文件、模拟 GitHub 账号及本地共享目录。推送测试的远端是独立的本机裸仓库。

## 本地打包

发行 EXE 构建完成后，可运行 `.\PartTree-src\Package-Release.ps1`。脚本只收录 EXE、公开说明、三套示例皮肤、WebView2 许可和校验清单，逐项回读后生成试用 ZIP。

## 数据边界

- 版本管理读取已保存的 `.SLDPRT`、`.SLDASM` 和 `.SLDDRW`。打开模型、检查配合和外部引用、合并几何特征需要在 SolidWorks 中完成。本版没有 SolidWorks 加载项。
- NAS 版本可包含完整 CAD 文件、相对路径、署名与版本说明。请使用权限合适的共享目录。客户端不会自动覆盖其他人的工作区。
- 机械项目可以手动推送 Git 清单和引用到各自的私有仓库。Git 记录不包含 CAD 文件本体，无法单独充当工程备份。
- [快速反馈](https://github.com/Wdxka/PartTree/issues) 会在确认后用当前账号公开提交 Issue。请勿写入内部资料。

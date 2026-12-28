# PartTree

面向小型机械设计团队的 Windows 桌面版本管理工具。PartTree 在本机保存 SolidWorks 零件、装配体和工程图的内容快照，用 Git 记录版本关系，通过普通 Windows 共享目录传递工程文件。NAS 只存储文件，无需常驻服务。

**0.8.0 测试版** · [使用说明](PartTree-NAS-试用说明.md) · [SW 模型预览 MOD](PartTree-src/mods/sw-preview/) · [20 轮机械工程改进记录](PartTree-20轮工程优化记录.md) · [扩展模块](PartTree-模块扩展说明.md) · [皮肤方案](皮肤方案/)

在「项目文件」点「预览」，或在版本详情点「模型预览」。通过窗口顶部菜单切换历史版本，可以直接查看同一个零件、装配体或工程图。「设计评审」的变更清单可一键切换基准版与评审版。切换预览不会改变工作分支。也可以从「扩展模块」选择本机文件。

SW 模型预览 MOD 默认启用，支持按账号停用。快速查看使用 Windows 的 SW 缩略图组件。点击「交互查看」时才会加载本机的 64 位 eDrawings，支持旋转、平移、切换标准视角和图纸页。预览只读取单文件副本，不启动 SolidWorks，不补齐装配引用。实际重建和干涉检查请在 SolidWorks 中进行。

在「切换项目」中右键、长按项目或点击行尾的「···」，确认后可从当前账号的本机列表移除项目。原图、Git 版本、任务和 NAS 文件都会保留。要继续工作，打开「已移除」并选择「恢复并打开」。

## 解决多人改同一零件的问题

1. 工程师分别在本机工作分支修改同一套设计。变化写入 Git 小版本，重复保存同一内容不会增版。
2. 版本页显示项目视角和零件视角。分支图标标出分叉、合入和共同基准。双方都改过的文件必须逐文件选择来源，或在 SolidWorks 中人工整理。
3. 负责人审核合入主线，再按打样、试产或量产需要单独发布正式版。驳回必须填写理由，并自动产生修改待办。
4. NAS 共享保存已确认的快照。断网时在本机排队，联网后按固定快照补传。客户端默认每 30 秒读一次共享目录，也可手动刷新。

## SolidWorks 2024 轻量集成

PartTree 通过桌面客户端读取当前 SolidWorks 2024 会话，不安装加载项，不常驻 SolidWorks 进程，也不订阅模型事件。功能默认关闭，只有登录后在「SW 保存保护」页明确确认的当前文件才会启用。

- 读取当前文件、活动编辑状态和 SolidWorks 自带自动恢复设置。支持零件、装配体和工程图。
- 默认 5 分钟检查一次，并要求连续空闲 45 秒。可选 3、5、10 或 15 分钟。没有变化就不写盘。
- 写回前再次核对当前文档、项目分支、文件身份和磁盘时间戳。只调用当前文档的静默保存，不保存引用文件、不重建装配体、不执行另存为。
- 写回前保留按账号隔离的恢复副本。手动 Ctrl+S、外部修改、切换项目、切换分支或 SolidWorks 重启后会解除保护，需要重新确认。
- SolidWorks 自带自动恢复设置可单独查看和修改，修改前会显示全局影响并回读结果。设置目录不可用时请到 SolidWorks「工具 → 选项 → 系统选项 → 备份/恢复」检查。

这是轻量桥接，不承诺替代 SolidWorks 的崩溃恢复，也没有模拟真实崩溃。小型零件、装配体和工程图的实际读写闭环已验证。大型装配体仍建议先在副本上试用并保留 SolidWorks 原生恢复设置。

首次登录需要 GitHub 账号。账号、任务、评审和负责人设置在本机隔离，NAS 读写由 Windows 文件权限决定。旧版升级前请完全退出旧版并备份工作目录和 `%LOCALAPPDATA%\PartTree\LocalPreview\v2`。

## 构建与运行

Windows x64 需要 .NET Framework 4.8、Microsoft Edge WebView2 Runtime 和带 Git Credential Manager 的 Git for Windows。构建与测试推荐 PowerShell 7。

```powershell
git clone https://github.com/Wdxka/PartTree.git
Set-Location PartTree
.\PartTree-src\build.ps1 -Release
.\PartTree-NAS-0.8.0.exe
```

首次构建会从 NuGet 下载指定版本的 WebView2 SDK 并核对 SHA-256。EXE 已嵌入界面与 SDK 组件，目标电脑仍需上述运行环境。第三方许可见「设置 → 组件许可」。

## 隔离验证

在仓库根目录运行以下命令。

```powershell
.\PartTree-src\Test-All.ps1 -Release
.\PartTree-src\Test-All.ps1 -Headless
.\PartTree-src\Test-Desktop.ps1 -Release
```

常规测试使用合成文件、模拟 GitHub 账号和本地共享目录。已安装 SW 2024 教程样例、缩略图组件及 64 位 eDrawings 的电脑还可运行 `.\PartTree-src\mods\sw-preview\Test-Preview.ps1`。此项可选测试会复制教程文件，验证视角、切页和历史版本，并回读源文件的校验值。

## 本地打包

发行 EXE 构建完成后运行 `.\PartTree-src\Package-Release.ps1`。脚本只收录 EXE、公开说明、示例皮肤、WebView2 许可和校验清单，逐项回读后生成试用 ZIP。

## 数据边界

- 版本管理读取已保存的 `.SLDPRT`、`.SLDASM` 和 `.SLDDRW`。编辑模型、检查配合和外部引用、合并几何特征仍在 SolidWorks 中完成。
- NAS 版本可包含完整 CAD 文件、相对路径、署名与版本说明。客户端不会自动覆盖其他人的工作区。
- Git 记录包含相对文件名、大小和校验值，不把 CAD 文件推送到软件源码仓库。请独立备份工作目录和完整本机存档。
- [快速反馈](https://github.com/Wdxka/PartTree/issues) 会在确认后用当前账号公开提交 Issue。请勿写入内部资料。

## 多人任务与审核同步

自 0.7.0 起，PartTree 在 NAS 的 `PartTree-v1/collaboration` 下保存任务和审核协作状态。客户端每 30 秒读取一次，也可手动刷新。任务、负责人、截止时间、审核状态和操作人都会绑定到项目及当前主线提交。断网时写入本机协作队列，联网后按修订号补传。多人同时修改时会提示先刷新，不会静默覆盖。

CAD 文件仍由版本对象和 NAS 共享目录管理，协作状态单独存放。负责人权限继续由项目负责人和当前 GitHub 登录账号控制。

# PartTree 模块扩展

PartTree 0.3.4 起提供只读沙箱模块入口。模块适合放置报表、工艺说明、检查清单和团队看板等非核心功能。

## 安装位置

首次安装时，在资源管理器中打开或创建 `%LOCALAPPDATA%\PartTree\LocalPreview\v2\modules`。每个模块放在一个独立子目录中，目录名与模块内部编码一致。重新启动客户端并登录后，识别到有效清单时会出现「扩展模块」。以后可在该页面点击「打开模块目录」。

目录至少包含两个文件。

```text
modules/
  quality-board/
    manifest.json
    index.html
```

`manifest.json` 示例

```json
{
  "id": "quality-board",
  "name": "质量看板",
  "version": "1.0.0",
  "entry": "index.html",
  "description": "显示团队质量检查记录"
}
```

模块入口为不超过 2 MiB 的独立 HTML 文件。可添加 `sha256` 字段，填写入口文件的 SHA-256 十六进制校验值。校验值只说明内容与清单一致，请自行核实模块来源。

模块页面运行在沙箱 iframe 中。主程序没有为外部模块提供文件、NAS、Git 或系统命令接口。修改模块文件后重新打开 PartTree 即可重新读取清单。

核心版本树、SolidWorks 文件、审核发布、NAS 共享和 GitHub 同步继续由主程序维护。这样扩展模块出现问题时，不会影响项目存档和版本合并。

<div align="center">

<img src="packaging/Assets/Logo/Square150x150Logo.png" width="96" alt="Print2Pic logo" />

# Print2Pic

**免驱 Windows 虚拟打印机：把任何打印内容保存为 PNG、JPEG 或 TIFF 图片。**

基于微软 Print Support App（PSA）v4 *虚拟打印机架构*实现——
无需第三方打印驱动、无内核组件，只是一个 MSIX 打包的应用。

[English](README.md) · [简体中文](README.zh-CN.md)

**[安装](#安装) · [使用](#使用) · [故障排除](docs/INSTALL.md)**

</div>

---

## 目录

- [它做什么](#它做什么)
- [安装](#安装)
- [使用](#使用)
- [功能特性](#功能特性)
- [工作原理](#工作原理)
- [系统要求](#系统要求)
- [构建](#构建)
- [项目结构](#项目结构)
- [已知坑](#已知坑)
- [致谢与参考](#致谢与参考)
- [许可证](#许可证)

## 它做什么

在**任何** Windows 应用里（记事本、Word、浏览器、IDE……）打印时选择
**Print2Pic** 队列，Windows 会弹出原生的"将打印输出另存为"对话框，选择保存
位置后，Print2Pic 把打印内容渲染成图片文件。

用户可见的反馈只有两处：标准的另存为对话框（选择位置、文件名和
**PNG / JPEG / TIFF** 格式——体验与"Microsoft Print to PDF"一致，只是输出
的是图片）和打印完成后的系统通知。

## 安装

**方式一：Release 下载（推荐）** —— 从 Releases 页下载 `Print2Pic.msix` 与
证书 `Print2Pic.cer`：

1. 安装证书：双击 `Print2Pic.cer` → 本地计算机 → 受信任的人
2. 双击 `Print2Pic.msix` 安装

**方式二：从源码（开发者模式）** —— 克隆仓库后执行：

```powershell
powershell -ExecutionPolicy Bypass -File packaging\deploy.ps1
```

随时可用 `packaging\remove.ps1` 卸载（打印队列随之删除）。

## 使用

1. 任意应用中打印（Ctrl+P），选择 **Print2Pic** 队列
2. 在另存为对话框中选择位置、文件名与格式（过滤器：**PNG / JPEG / TIFF**）
3. 完成后系统通知会告知写出的图片数量与所在文件夹

**多页文档**

| 所选格式 | 行为 |
| --- | --- |
| TIFF | 所有页合并为该单文件的多帧 |
| PNG / JPEG | 第 1 页用所选文件名，第 2 页起为同目录 `名字-2.png`、`名字-3.png`…… |

**打印选项**（打印对话框 → 更多设置）：分辨率 96 / 150 / 300 / 600 DPI
（默认 300），彩色 / 灰度 / 黑白。

## 功能特性

- **免驱** —— 队列由 MSIX 清单项
  （`windows.printSupportVirtualPrinterWorkflow`）安装；没有驱动包、没有内核
  代码、无需驱动签名，天然兼容第三方 v3/v4 打印驱动的淘汰进程。
- **PNG / JPEG / TIFF** 输出，在另存为对话框的过滤器中选择。
- **DPI 控制**（96 / 150 / 300 / 600）：打印对话框"高级"设置中的标准
  `PageResolution` 功能，默认 300。
- **灰度/黑白**输出：按 BT.601 亮度逐像素转换。
- **队列名 16 语言本地化**：如“Print2Pic 图片打印机”（简体中文）、
  “Print2Pic 画像プリンター”（日语）、“Print2Pic-Bilddrucker”（德语）等，
  按用户 UI 语言解析
  （`ms-resource:PrinterName`，`packaging/strings/<lang>/resources.resw`）。
- **完成/失败通知同样 16 语言本地化**。
- **健壮的任务模型** —— 按作业激活、支持取消、异常全程兜底（任务失败绝不
  拖垮打印宿主进程），诊断输出位于包的
  `LocalState\diagnostics\`。
- **内置自诊断** —— `print2pic.exe --selftest` 在包上下文一次性验证组件加载、
  PRI 字符串与 Toast 渲染并弹出结果摘要；详见 docs/INSTALL.md。

## 工作原理

```
应用 ──打印──▶ Windows 打印栈（v4 类驱动 + SoftwareAppMon 端口）
                   │  另存为对话框（原生，由 OutputFileTypes 声明触发）
                   ▼
        Print2Pic.Tasks（C#/WinRT 组件，经 WinRT.Host 以 in-process server 承载）
                   │  VirtualPrinterDataAvailable 事件
                   │  OXPS ──PrintWorkflowPdlConverter(XpsToPdf)──▶ PDF
                   │  PDF 直通（GetContentFileAsync，面向直出 PDF 的应用）
                   │  PdfDocument ──逐页渲染──▶ Bgra8 像素（DPI 来自打印票）
                   │  BitmapEncoder ──▶ PNG / JPEG / TIFF 文件
                   │  本地化完成/失败通知
                   ▼
             CompleteJob(Succeeded)
```

打印队列本身声明在 `packaging/AppxManifest.xml`
（`printsupport2:PrintSupportVirtualPrinter`）；部署包时 Windows 的部署扩展
处理程序（DEH）自动安装队列并注册 PSA。任务组件（`Print2Pic.Tasks`，
C#/WinRT 运行时组件）通过 `windows.activatableClass.inProcessServer` 由
`WinRT.Host.dll` 承载。渲染全部使用系统内置 API：`PrintWorkflowPdlConverter`、
`Windows.Data.Pdf` 与 `Windows.Graphics.Imaging`。

## 系统要求

| | |
| --- | --- |
| 操作系统 | Windows 11 24H2 及以上（PSA v4 API 要求 build 10.0.26100+） |
| 运行时 | .NET 8.0 Desktop Runtime |
| 部署 | 开发者模式（`Add-AppxPackage -Register` 侧载）或签名包 |

> **注意** —— 在 Windows 受保护打印模式（WPP）**关闭**的 Windows 11 Insider
> 构建（26300）上验证时，打印栈会旁路 PSA 任务激活，回落到内置 PDF 文件打印
> 管线（微软自己的参考样例同样复现）；很可能
> **开启 Windows 受保护打印模式** 即可解锁。完整诊断见
> [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)。所有已发现的修复均已就位，
> 组件激活链已由内置自诊断在包上下文验证（4/4 PASS）。

## 构建

```powershell
# 构建 + 单元测试
dotnet build Print2Pic.slnx -c Release
dotnet test  Print2Pic.slnx -c Release

# 一次性：生成用于本地 MSIX 签名的自签证书
powershell -ExecutionPolicy Bypass -File packaging\make-cert.ps1

# 构建签名的 MSIX（makepri + makeappx + signtool）
powershell -ExecutionPolicy Bypass -File packaging\make-package.ps1
# 产物：build\out\Print2Pic.msix
```

## 项目结构

```
src/Print2Pic.Core      纯逻辑：格式解析、页命名、DPI 策略、灰度转换
src/Print2Pic.Tasks     C#/WinRT 组件：PSA v4 后台任务
src/Print2Pic.Main      包入口应用——自诊断 / 启动时打开打印机设置页
tests/                  核心逻辑的 xUnit 测试
packaging/              AppxManifest、PDC/PRI 资产、构建与部署脚本
docs/INSTALL.md         用户指南（安装/使用/排错）
docs/DEVELOPMENT.md     构建/打包/架构与完整诊断记录
```

## 已知坑

详见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)；简要列出：

- 打印机显示名**必须**是 PRI 资源（`ms-resource:`）——写字面量时"安装成功"
  但静默不创建队列。
- PDC 的 `PageResolution` 选项必须放在模式关键字命名空间；厂商命名空间会
  破坏所有 GDI 应用的 DEVMODE 生成。
- 暂存脚本必须复制 `Assets\` 的**内容**而非文件夹本身（嵌套的
  `Assets\Assets\` 会以同样静默的方式破坏声明的 `PdcFile` 路径）。
- 必须把 `WinRT.Host.runtimeconfig.json` 与 `WinRT.Host.dll` 一起部署——
  缺失时 `DllGetActivationFactory` 返回 `0x80008093`，激活失败，打印系统
  回落为 PDF。（公开参考样例同样踩了此坑。）
- XML 注释里不能出现 `--`（例如在清单注释里写 `--selftest` 会让 makeappx
  报"invalid token"错误）。

## 致谢与参考

- [Print Support App v4 API design guide](https://learn.microsoft.com/en-us/windows-hardware/drivers/devapps/print-support-app-v4-design-guide) — Microsoft
- [MSIX manifest specification for Print Support Virtual Printer](https://learn.microsoft.com/en-us/windows-hardware/drivers/devapps/msix-manifest-specification-print-support-virtual-printer) — Microsoft
- [cube-soft/cube.psa.samples](https://github.com/cube-soft/cube.psa.samples) —
  唯一可用于对照验证的公开 PSA v4 样例；其 `Minimal` 样例在本机同样复现
  系统级旁路。

## 许可证

MIT —— 详见仓库许可文件。

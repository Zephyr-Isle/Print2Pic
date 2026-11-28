# Print2Pic 开发者文档（构建、打包、架构与诊断记录）

> 用户指南见 [INSTALL.md](INSTALL.md)。本文面向开发者：构建、打包、架构设计，
以及 PSA v4 排查过程中积累的全部技术结论。

技术路线：**Print Support App (PSA) v4 Virtual Printer 架构**
（`windows.printSupportVirtualPrinterWorkflow` 契约）。这是微软取代第三方
V3/V4 打印驱动的免驱方案——队列由 MSIX 清单声明自动安装，无需驱动签名。
实现为**非 UWP** 的 C#/WinRT（CsWinRT）+ 桌面 MSIX 包。

## 系统要求（开发）

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 11 24H2 (build 10.0.26100.0) 或更高（PSA v4 API 硬性要求） |
| 构建 | .NET SDK 8+（含 10.x 均可）、Windows SDK 10.0.26100（makepri/makeappx/signtool） |
| 运行 | .NET 8.0 Desktop Runtime（必须安装，包内不自带；CsWinRT 组件不支持 SelfContained） |
| 部署 | 开发者模式开启时可直接注册；否则需要签名证书加入 TrustedPeople |

## 构建

```powershell
# 构建 + 单元测试
dotnet build Print2Pic.slnx -c Release
dotnet test Print2Pic.slnx -c Release

# 发布主工程并打包签名 MSIX（需要先 packaging\make-cert.ps1 生成证书）
# 发布含 ReadyToRun 预编译：PSA 任务激活有短暂系统超时，R2R 加速冷启动 JIT
powershell -ExecutionPolicy Bypass -File packaging\make-cert.ps1
powershell -ExecutionPolicy Bypass -File packaging\make-package.ps1
# 产物：build\out\Print2Pic.msix；松散包目录：build\pkg（供 -Register）
```

`make-package.ps1` 内置四项打包护栏（任何一项失败即中断，杜绝历史上的
"打包成功但队列静默消失"类问题）：

1. **PDC 良构 XML 校验**（手改 PDC 引入语法错误时立即暴露）
2. **PRI 存在性/大小检查**（makepri 产物非空）
3. **禁止分包 PRI**（`resources.language-*.pri` 出现即报错——语言自动分包曾
   导致队列创建不可靠）
4. **宿主文件六件套校验**（WinRT.Host 三件套 + 组件 dll/winmd + runtimeconfig）

## 安装 / 卸载 / 自诊断

```powershell
powershell -ExecutionPolicy Bypass -File packaging\deploy.ps1    # 注册（开发者模式）
powershell -ExecutionPolicy Bypass -File packaging\remove.ps1    # 卸载
```

自诊断：`print2pic.exe --selftest`（经 AppExecutionAlias 别名启动，需包身份）
依次验证组件加载、PRI 打印机名/Toast 字符串、Toast 渲染，结果弹窗展示并写入
`diagnostics\selftest.txt`。增量落盘，卡住也能定位到具体检查项。
2026-11-28 实测 4/4 PASS。

诊断输出：包 `LocalState\diagnostics\`（激活标记 `*.txt`、运行日志
`print2pic.log`，超 512 KB 自动截断）；无包身份的调试进程回落
`%TEMP%\Print2Pic\`。

## 架构

```
应用打印 → Windows 打印系统（v4 class driver + SoftwareAppMon 端口）
  → 激活 Print2Pic.Tasks（CsWinRT 组件, WinRT.Host 承载, inProcessServer）
      → VirtualPrinterDataAvailable 事件
      → 输入分流：OXPS ──PrintWorkflowPdlConverter(XpsToPdf)──▶ PDF
                  PDF 直通（GetContentFileAsync 磁盘承载，免内存双拷贝）
      → PdfDocument 逐页渲染（DPI 来自打印票 PageResolution；DpiPolicy 归一化）
      → 渲染中间流：JPEG/TIFF 用 BMP（免 PNG deflate 往返，失败回退 PNG）
      → BitmapEncoder 写 PNG/JPEG/TIFF（JPEG 质量 90%；TIFF LZW 压缩）
      → ToastHelper 本地化完成/失败通知（16 语言）
  → CompleteJob(Succeeded)
```

| 文件 | 作用 |
| --- | --- |
| `src/Print2Pic.Tasks/VirtualPrinterWorkflowTask.cs` | 工作流后台任务入口（JobResult → Toast 反馈） |
| `src/Print2Pic.Tasks/JobProcessor.cs` | 编排：校验→转换/直通→渲染→写文件 |
| `src/Print2Pic.Tasks/PdfPageRenderer.cs` | 页面→Bgra8 像素（26100 无 RenderOptions.Dpi，用 DestinationWidth/Height 换算；BMP 中间流 + PNG 回退） |
| `src/Print2Pic.Tasks/ImageFileWriter.cs` | TIFF 多帧（失败截断目标文件）/ PNG·JPEG 多文件（JPEG 90%、TIFF LZW） |
| `src/Print2Pic.Tasks/PdfDocumentBridge.cs` | 文档+源生命周期管理（内存流/直通临时文件） |
| `src/Print2Pic.Tasks/ToastHelper.cs` | 16 语言完成/失败通知（包 AUMID、ResourceMap 查找、全兜底） |
| `src/Print2Pic.Tasks/Guard.cs` | 异常兜底 + 诊断目录解析（LocalState → %TEMP% 回落） |
| `src/Print2Pic.Core` | 纯逻辑：格式解析、页命名 `-N` 序号、BT.601 灰度、DpiPolicy |
| `src/Print2Pic.Main/Program.cs` | 包入口：`--selftest` 自诊断 / 常规启动开打印机设置 |
| `packaging/AppxManifest.xml` | 队列声明（printsupport2）+ ExecutionAlias + inProcessServer |
| `packaging/Assets/Config/Print2Pic.pdc` | 打印设备能力（纸张/方向/DPI 友好名/色彩） |
| `packaging/strings/<lang>/resources.resw` | 16 语言队列名与 Toast 字符串（PRI 单文件合并） |
| `packaging/make-package.ps1` | 暂存 → 护栏 → makepri → makeappx → signtool |
| `tools/ActProbe` | 宿主激活链自检工具（DllGetActivationFactory / ActivateInstance） |

## PSA v4 排错记录（完整诊断史）

以下为在 Windows 11 Insider build 26300（WPP 关闭）上排查"队列装上了但打印
不走任务"的过程结论，按因果关系组织。参考样例：
[cube-soft/cube.psa.samples](https://github.com/cube-soft/cube.psa.samples)（其
Minimal 样例在本机同样复现任务不被激活，佐证结论为系统层）。

### 队列创建层的静默失败模式

1. **打印机 DisplayName 必须是 PRI 资源**（`ms-resource:`）。写字面量时注册
   成功但队列不会被创建，且无任何错误——与 cube-soft 记录一致。
2. **PdcFile 路径落空 = 静默不建队列**。打包脚本曾因 `Copy-Item` 目录嵌套产生
   `Assets\Assets\`，PDC 声明路径落空（已修复，脚本内含说明）。
3. **缺 printSupportExtension 声明** → 安装成功但运行时报错。
4. **打印机名必须是合法 PRI 资源名**：16 语言版本用合并 PRI（createconfig 后
   剥离 `<autoResourcePackage qualifier="Language"/>`，不产生分包
   resources.language-*.pri）。早期"zh-CN 分包导致失败"的结论被当时其他损坏
   污染——合并 PRI + 完整修复后双语验证通过；脚本保留分包 throw 守卫防回归。

### DEVMODE/打印票层

5. **`PageResolution` 选项命名决定 DEVMODE 生成成败**。厂商自定义命名空间
   （如 `p2p:DPI300`）使虚拟打印类驱动无法生成 DEVMODE（DocumentProperties
   返回 -1），所有 GDI 应用报"对打印机的设置无效"。选项名放在
   `…/printschemakeywords/microsoftprinttopdf` 命名空间下可正常生成
   （V4Dirs 缓存中 GPD 的 Resolution/ColorMode/PaperSize 均正确生成）。
6. **DEVMODE"6 秒有效窗口"**（实测）：队列重建后 DocumentProperties 探针约
   6 秒内正常，之后永久 -1；`Get-PrintConfiguration`（打印票层）始终正常。
   已排除：V4Dirs 缓存损坏（GPD/PDC/BUD 内容与时戳正确）、per-user DEVMODE
   缓存（删除 `HKCU:\Printers\DevModes2` 条目无效）。
7. **现代打印对话框间歇报 0x80004005** 且打印按钮禁用；经典对话框不受影响。

### 任务激活层（当前未解，系统层）

8. **`inProcessServer` = 组件加载进系统宿主进程**（PrintWorkflowUserSvc 等），
   不是独立 backgroundTaskHost——监控后者无法判断激活是否发生，应使用任务内
   诊断标记。
9. **缺失 `WinRT.Host.runtimeconfig.json` 是本仓库修复的最重要 bug**：
   `WinRT.Host.dll` 经 `hostfxr_initialize_for_runtime_config` 引导 .NET，
   必须读取组件目录下的该文件；framework-dependent publish 不会复制它。
   缺失时 `DllGetActivationFactory` 返回 **0x80008093**（ActProbe 实测），
   拷入后激活成功（hr=0x0）。**cube-soft 样例同样缺此文件**（其暂存清单只含
   主应用输出），其打印 0 字节输出与此一致。`make-package.ps1` 已拷贝并校验。
10. **激活链已端到端验证**：`tools/ActProbe` 对部署包运行
    `ActivateInstance hr=0x0`；`Print2Pic.Main.exe --selftest`（经别名以包身份
    启动）4/4 PASS——组件加载、PRI 解析、Toast 渲染在包上下文中全部正常。
11. **最终 E2E 复核（全部修复就位后）**：完整打印流程输出仍为 PDF 内容
    （%PDF-1.7），任务未激活（无诊断标记）。旁路结论成立；`OutputFileTypes`
    只对平台认识的 PDL 扩展名生效（`png;jpg;tif` 被静默回退为内置 PDF
    文件打印机），文档未记载该限制。
12. **激活宿主是系统进程（inProcessServer）**，任务侧所有诊断（标记/日志）
    均已按此设计（`Print2Pic.Main.exe --selftest` 可在包身份下独立验证
    组件与资源层，绕开系统激活路径）。

### 结论与解锁路径

系统激活层的阻断在全部代码修复就位后依然成立——对照实验 + 三层排查闭环，
定位为环境确定性（WPP 未启用的 Insider 构建行为）。**解锁路径**：
设置 → 打印机和扫描仪 → Windows 受保护打印模式（需管理员）。开启后任务
代码零改动即产出图片。

诊断与验证工具：`Print2Pic.Main.exe --selftest`（包身份）、
`tools\ActProbe`（宿主链）、包 `LocalState\diagnostics\`（标记/日志）。

## 待验证增强

- **PDR（PrintDeviceResources）**：为 DPI 等自定义选项提供完整本地化显示名。
  官方文档未给出确切格式（仅有"XML format"描述），畸形 PDR 会静默破坏安装；
  当前以 PDC 选项内嵌 `psk:DisplayName` 属性部分覆盖（语言中立名）。
- **PrinterUri 清理**：`print2pic:imageprinter2` 为绕过卡死队列的临时产物，
  spooler 重启清掉旧队列后可改回 `imageprinter`（需重新部署，队列会重建）。

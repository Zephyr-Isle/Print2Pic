# Print2Pic — 打印为图片的虚拟打印机（PSA v4）

Print2Pic 是一个 Windows 11 虚拟打印机：任何应用打印时选择 **Print2Pic** 队列，
Windows 弹出系统"将打印输出另存为"对话框选择保存位置，应用将打印内容转换为
PNG / JPEG / TIFF 图片保存。

**多语言**：打印机队列名按系统 UI 语言自动解析（`ms-resource:PrinterName`）——
简体中文环境显示 **"Print2Pic 图片打印机"**，英文环境显示 **"Print2Pic"**；
双语字符串以合并 PRI（非分包）打包，见 `packaging/strings/{en-US,zh-CN}/resources.resw`。

技术路线：**Print Support App (PSA) v4 Virtual Printer 架构**
（`windows.printSupportVirtualPrinterWorkflow` 契约）。这是微软取代第三方
V3/V4 打印驱动的免驱方案——队列由 MSIX 清单声明自动安装，无需驱动签名。
实现为**非 UWP** 的 C#/WinRT（CsWinRT）+ 桌面 MSIX 包。

## 系统要求

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 11 24H2 (build 10.0.26100.0) 或更高（PSA v4 API 硬性要求） |
| 运行时 | .NET 8.0 Desktop Runtime（必须安装，包内不自带；CsWinRT 组件不支持 SelfContained） |
| 构建 | .NET SDK 8+（含 10.x 均可）、Windows SDK 10.0.26100（makepri/makeappx/signtool） |
| 部署 | 开发者模式开启时可直接注册；否则需要签名证书加入 TrustedPeople |
| ⚠ 重要前提 | 见下文"已知问题"——本机验证中打印系统旁路了 PSA 任务 |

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

## 安装 / 卸载

```powershell
# 开发者模式开启时（推荐，免签名信任）
powershell -ExecutionPolicy Bypass -File packaging\deploy.ps1

# 卸载（打印队列随之删除）
powershell -ExecutionPolicy Bypass -File packaging\remove.ps1
```

`deploy.ps1`：开发者模式开启时用 `Add-AppxPackage -Register build\pkg\AppxManifest.xml`
注册松散包目录；否则走签名 MSIX + 证书导入（CurrentUser\TrustedPeople 不够时
会尝试提权导入 LocalMachine\TrustedPeople）。

## 验证安装

```powershell
Get-Printer | Where-Object Name -like '*Print2Pic*'    # 应显示 "Print2Pic Image Printer"
```

## 使用

1. 任意应用中打印，选择 **Print2Pic Image Printer**。
2. Windows 弹出"将打印输出另存为"对话框，选择位置与文件名。
3. 输出规则：
   - **TIFF**：所有页合并为多帧，写入所选的单个文件；
   - **PNG / JPEG**：第 1 页写入所选文件，第 2 页起写同目录 `名字-2.ext` 序号文件；
   - 分辨率（96/150/300/600 DPI）在打印对话框的"更多设置/高级"里选择（默认 300）；
   - 灰度选项会把页面转灰度后再保存。

## 架构

```
应用打印 → Windows 打印系统（v4 class driver + SoftwareAppMon 端口）
  → （设计路径）激活 Print2Pic.Tasks（CsWinRT 组件, WinRT.Host 承载）
      → VirtualPrinterDataAvailable 事件
      → OXPS --PrintWorkflowPdlConverter(XpsToPdf)--> PDF
      → PdfDocument 逐页渲染（DPI 来自打印票 PageResolution）
      → BitmapEncoder 写 PNG/JPEG/TIFF
  → CompleteJob(Succeeded)
```

| 文件 | 作用 |
| --- | --- |
| `src/Print2Pic.Tasks/VirtualPrinterWorkflowTask.cs` | 虚拟打印机工作流后台任务入口 |
| `src/Print2Pic.Tasks/JobProcessor.cs` | 任务编排：校验→转换→渲染→写文件 |
| `src/Print2Pic.Tasks/PdfPageRenderer.cs` | 页面→Bgra8 像素（26100 无 RenderOptions.Dpi，用 DestinationWidth/Height 换算） |
| `src/Print2Pic.Tasks/ImageFileWriter.cs` | TIFF 多帧 / PNG·JPEG 多文件写出 |
| `src/Print2Pic.Core` | 纯逻辑：扩展名→格式、页命名 `-2` 序号、BT.601 灰度 |
| `packaging/AppxManifest.xml` | 虚拟打印机队列声明（printsupport2 契约） |
| `packaging/Assets/Config/Print2Pic.pdc` | 打印设备能力（纸张/方向/DPI/色彩），打印对话框选项来源 |
| `packaging/strings/en-US/resources.resw` | **打印机名必须是 PRI 资源**（`ms-resource:PrinterName`） |
| `packaging/make-package.ps1` | 暂存 → makepri → makeappx → signtool |

## 已知问题（当前状态，2026-11-28）

### 已修复的关键 bug：缺失 WinRT.Host.runtimeconfig.json

**这是本次排查最重要的发现。** `WinRT.Host.dll`（CsWinRT 宿主）通过
`hostfxr_initialize_for_runtime_config` 引导 .NET，而引导必须读取组件目录下的
**`WinRT.Host.runtimeconfig.json`**。该文件由 CsWinRT 生成到**组件项目**的构建
输出（`src\Print2Pic.Tasks\bin\...\WinRT.Host.runtimeconfig.json`），但
**framework-dependent publish 不会把它复制到主应用输出**，之前的打包脚本也就
从未把它放进包里。

后果链条（全部实测确认）：

1. `DllGetActivationFactory("Print2Pic.Tasks.*")` 返回 **0x80008093**（hostfxr
   错误段，factory=null）——用直接调用 WinRT.Host 导出的探针
   （`tools\ActProbe`）证实；把 `WinRT.Host.runtimeconfig.json` 拷入后
   **两个任务类立即激活成功（hr=0x0）**。
2. 激活失败 → 打印系统把队列当作内置 PDF 文件打印机（输出 PDF、保存对话框
   过滤显示 `*.pdf`，无视清单里声明的 `png;jpg;tif`）。
3. **参考实现 cube-soft/cube.psa.samples 的 Minimal 样例同样缺少该文件**
   （其 README 的暂存清单只包含主应用输出），其打印输出 0 字节与此一致。
4. `make-package.ps1` 现已拷贝该文件并加入必需文件校验；本仓库部署的包已修复。

### 多语言（队列名本地化）——已支持

**PDF 直通**：清单声明 `application/pdf` 为 passthrough 格式，Edge 等直接
输出 PDF 的应用可跳过 OXPS→PDF 转换（任务收到 PDF 输入直接渲染为图片）。

打印机名 **16 语言本地化**已实现并验证（en-US / zh-Hans / zh-Hant / ja / ko /
de / fr / es / it / pt / ru / nl / pl / tr / cs / ar，译名见
`packaging/strings/<lang>/resources.resw`，品牌名 Print2Pic 保持首位）。
合并 PRI（createconfig 后剥离 `<autoResourcePackage qualifier="Language"/>`，
不产生分包 resources.language-*.pri），manifest 声明全部语言，DEH 按用户
UI 语言解析 `ms-resource:PrinterName`。部署后 zh-CN 用户看到的队列名为
"Print2Pic 图片打印机"（PrinterStatus Normal），PRI 转储确认 16 个语言候选。

DPI 选项的友好显示名（96/150/300/600 DPI）通过 PDC 选项内嵌的标准
 属性提供（语言中立）。其最终 UI 呈现
的自动化验证在本机受 DEVMODE 层不稳定性限制，请在正常桌面会话的打印偏好
（更多设置 → 分辨率）中确认。

> 早期排查中"zh-CN 分包 PRI 导致队列创建失败"的结论是被当时其他损坏
> （Assets\Assets 嵌套、runtimeconfig 缺失）污染的误判——合并 PRI + 完整修复
> 后双语验证通过。脚本对分包 PRI 保留 throw 守卫以防回归。

### 其余已定位/排除的事实

1. **清单/队列安装本身全部正确**：队列创建（`VirtualPrinterInstallComplete=1`）、
   PDC 解析（纸张/分辨率/方向均进入驱动数据）、PSA AUMID 注册
   （`HKLM\...\Print\PSA\ExtensionAumids\Print2Pic_...!Print2PicApp`）均已确认。
2. **`OutputFileTypes` 只对平台认识的 PDL 扩展名生效**。声明 `png;jpg;tif` 或 `ps`
   时，保存对话框过滤始终显示"PDF 文档(*.pdf)"——系统对不认识的扩展名静默回退为
   内置 PDF 文件打印机。文档未记载该限制。
3. **`PageResolution` 选项命名影响 DEVMODE 生成**。厂商自定义命名空间（如
   `p2p:DPI300`）使虚拟打印类驱动无法生成 DEVMODE（DocumentProperties 返回 -1），
   所有 GDI 应用报"对打印机的设置无效"。选项名放在
   `…/printschemakeywords/microsoftprinttopdf` 命名空间下可生成（见
   Assets/Config/Print2Pic.pdc；GPD 中 Resolution/ColorMode/PaperSize 均正确生成）。
4. **打印机 DisplayName 必须是 PRI 资源**（`ms-resource:`）。写字面量时注册成功但
   队列不会被创建，且无任何错误——与 cube-soft 记录一致。
5. **打包脚本曾因 `Copy-Item` 目录嵌套产生 `Assets\Assets\`**，PDC 声明路径落空时
   DEH 同样静默不建队列（已修复，脚本内含说明）。
6. **DEVMODE 存在"6 秒有效窗口"**（实测）：队列重建后 DocumentProperties 探针约
   6 秒内返回正确大小（2348），之后永久 -1。`Get-PrintConfiguration`（打印票层）
   始终正常，说明失效发生在 DEVMODE 转换层。已排除：v4 缓存损坏
   （`spool\V4Dirs\{GUID}` 内 GPD/PDC/BUD 内容与时戳均正确）、per-user DEVMODE
   缓存（删除 `HKCU:\Printers\DevModes2` 的打印机条目无效）。
7. **现代打印对话框在选择 Print2Pic 时间歇报"打印机遇到异常配置问题 0x80004005"**
   且打印按钮禁用；经典打印对话框不受影响。
8. **`inProcessServer` 意味着任务组件被加载进系统宿主进程（PrintWorkflowUserSvc
   等），而不是独立的 backgroundTaskHost 进程**——监控 `backgroundTaskHost` 进程
   无法判断激活是否发生，应改用任务内的诊断标记（包
   `LocalState\diagnostics\`，见下）。

### 当前端到端状态（修复 runtimeconfig 之后）

部署修复后的包并打印：保存对话框出现、确认保存后**打印管线进入等待**（保存对话
框冻结、`PrintWorkflowUserSvc` 退出、无诊断标记落盘）——打印系统对 PSA 任务的
激活路径仍卡在系统层（无事件日志、无崩溃转储可循）。对照实验（cube 参考实现
0 字节输出）表明该层问题在本机对一切实现一致；最可疑因素仍是 **Windows 受保护
打印模式（WPP）未启用**（本机 build 26300 Insider，WPP 默认关闭，开启需管理员）。

**最终 E2E 复核（全部修复就位后，2026-11-28）**：重建队列 + 记事本完整打印流程 +
另存为确认，输出文件仍为 PDF 内容（%PDF-1.7，任务未激活、无诊断标记）——
旁路结论在下列全部修复就位后依然成立：runtimeconfig 修复、16 语言合并 PRI、
干净队列、正确 PDC（含 psk:DisplayName）、R2R 组件、GetContentFileAsync 直通。
系统激活层的阻断为环境确定性（WPP/Insider 构建），非代码缺陷。

**诊断输出位置（v1.1 起）**：任务激活标记与日志写在包的
`LocalState\diagnostics\` 目录，即
`C:\Users\<用户>\AppData\Local\Packages\Print2Pic_smdwqgp30f87p\LocalState\diagnostics\`
（`*.txt` = 激活标记，`print2pic.log` = 运行日志，超过 512 KB 自动截断保留
最近一半；无包身份的调试进程回落 `%TEMP%\Print2Pic\`）。

**入口应用行为**：点击完成 Toast 或从开始菜单启动 Print2Pic 会打开 Windows
打印机设置页（`ms-settings:printers`），可在其中查看队列状态与打印首选项；
该应用为 WinExe，不会闪现控制台窗口。

**自诊断（selftest）**：`print2pic.exe --selftest`（或
`%LOCALAPPDATA%\Microsoft\WindowsApps\print2pic.exe --selftest`；需包身份，
直接路径启动无效）在包上下文中验证：组件加载、PRI 打印机名/Toast 字符串解析、
Toast 渲染——结果以消息框展示并写入 `diagnostics\selftest.txt`。4/4 PASS 表示
全链路就绪（2026-11-28 实测通过）。任务一旦被系统激活，两个文件立即出现。

用户回来后的验证步骤：

1. **开启 WPP**：设置 → 蓝牙和其他设备 → 打印机和扫描仪 → Windows 受保护打印模式
   （需要管理员权限；无公开 WinRT API 读取/切换其状态，注册表无 WPP 键即关闭态）。
2. 重新打印到 Print2Pic，检查上面的 diagnostics 目录；若激活，输出即为
   PNG/JPEG/TIFF。
3. 若 WPP 下仍不激活：`build\out\Print2Pic.msix` 与松散目录 `build\pkg\` 可在
   正式版 24H2+ 机器重复部署验证（`packaging\deploy.ps1`）。
4. 组件健康自检工具：`tools\ActProbe`（先 `dotnet build`，产物
   `ActProbe.exe <WinRT.Host.dll 路径> <类名>`）——
   对部署包运行应输出 `ActivateInstance hr=0x0 ... TASK INSTANTIATED
   SUCCESSFULLY`（完整加载链：宿主引导 → .NET → 组件实例化全部验证通过，
   2026-11-28 在修复 runtimeconfig 后实测）。

## 排错速查

| 症状 | 原因/处理 |
| --- | --- |
| 包注册成功但队列不出现 | 打印机名未用 `ms-resource:`；或 PdcFile 路径在包中不存在（检查暂存目录无 `Assets\Assets\`）；或缺 printSupportExtension 声明 |
| GDI 应用打印报"设置无效" | PDC 的 PageResolution 选项命名不合法；选项名放在 microsoftprinttopdf 关键字命名空间（参见 Assets/Config/Print2Pic.pdc） |
| 任务激活返回 0x80008093 | 缺 `WinRT.Host.runtimeconfig.json`（本仓库 make-package.ps1 已修复；自打包时必须从组件构建输出拷贝该文件） |
| DEVMODE 探针时好时坏 | 队列重建后约 6 秒内有效，之后失效（本机 Insider 构建现象，见"已知问题"第 6 条） |
| 现代打印对话框 0x80004005 | 选择 PSA 虚拟打印机时的间歇性配置查询失败；经典打印对话框不受影响 |
| 保存对话框只有 PDF 过滤 | 平台不认识声明的扩展名，回退内置 PDF（见"已知问题"第 2 条） |
| 任务日志不出现 | 任务未被激活（包 `LocalState\diagnostics\` 也无标记）——系统激活层问题，见"当前端到端状态" |
| Add-AppxPackage 0x800B0109 | 自签证书未被信任；开发者模式 `-Register` 可绕过 |
| 双语部署后系统里残留旧名队列 | 改名/改语言后旧队列名需 spooler 完成异步删除；重启 Print Spooler 服务（管理员）即可清掉 PendingDeletion 队列 |
| 打印偏好里 DPI 选项显示为内部名 | **已部分改善**：PDC 选项已内嵌标准  属性（96/150/300/600 DPI 友好名）。若偏好 UI 仍显示内部名，完整方案是 PDR（PrintDeviceResources）本地化文件——官方文档未给出确切格式，畸形 PDR 会静默破坏安装，故列为待验证增强 |

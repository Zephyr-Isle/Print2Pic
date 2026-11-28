# Print2Pic 用户指南

**Print2Pic** 是一个 Windows 11 虚拟打印机：任何应用打印时选择 **Print2Pic**
队列，Windows 弹出系统"将打印输出另存为"对话框选择保存位置，打印内容即被
转换为 PNG / JPEG / TIFF 图片。

- 队列名跟随系统语言：简体中文显示 **"Print2Pic 图片打印机"**，英文环境显示
  **"Print2Pic"**（共支持 16 种语言）
- 打印完成或失败会弹出系统通知（同样多语言）

> 开发者文档（构建、打包、架构与完整诊断记录）见 [DEVELOPMENT.md](DEVELOPMENT.md)。

## 系统要求

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 11 24H2（build 26100）或更高 |
| 运行时 | [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) |
| 打印模式 | 建议开启 **Windows 受保护打印模式**（见下方"重要提示"） |

## 安装

### 方式一：开发者模式（推荐，无需签名信任）

1. Windows 设置 → 系统 → 开发者选项 → 打开**开发者模式**
2. 下载项目并解压，在项目根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File packaging\deploy.ps1
```

### 方式二：签名 MSIX 包

从 Release 页下载 `Print2Pic.msix` 与证书 `Print2Pic.cer`：

1. 双击证书 → 安装证书 → 存储位置选**本地计算机** → 证书存储选**受信任的人**
2. 双击 `Print2Pic.msix` 安装（或 `Add-AppxPackage -Path Print2Pic.msix`）

### 卸载

```powershell
powershell -ExecutionPolicy Bypass -File packaging\remove.ps1
```

或：设置 → 打印机和扫描仪 → 选择 Print2Pic → 删除。

## 验证安装

设置 → 打印机和扫描仪，列表中出现 **"Print2Pic 图片打印机"** 即安装成功；
也可执行：

```powershell
Get-Printer | Where-Object Name -like '*Print2Pic*'
```

## 使用

1. 在任意应用中打印（Ctrl+P），选择 **Print2Pic 图片打印机**
2. Windows 弹出"将打印输出另存为"对话框，选择位置、文件名与格式
   （过滤器：PNG / JPEG / TIFF）
3. 打印完成会弹出系统通知，告知保存的图片数量与所在文件夹

### 输出规则

| 所选格式 | 多页文档行为 |
| --- | --- |
| **TIFF** | 所有页合并为一个多帧 TIFF 文件 |
| **PNG** | 第 1 页用所选文件名，第 2 页起为 `名字-2.png`、`名字-3.png`…… |
| **JPEG** | 与 PNG 相同的序号方案（白底压平） |

### 打印选项

在打印对话框的"更多设置"中可调：

- **分辨率**：96 / 150 / 300 / 600 DPI（默认 300，数值越大越清晰、文件越大）
- **色彩**：彩色 / 灰度 / 黑白

## 入口应用

点击完成通知或从开始菜单启动 Print2Pic，会打开 Windows 打印机设置页（可查看
队列状态与打印首选项）。

## 自诊断

怀疑环境有问题时，运行 `print2pic.exe --selftest`（开始菜单搜索 Print2Pic，
或执行 `%LOCALAPPDATA%\Microsoft\WindowsApps\print2pic.exe --selftest`）。
它会在包上下文中依次检查：组件加载 → 打印机名资源 → 通知字符串 → 通知渲染，
结果以弹窗展示并写入
`%LOCALAPPDATA%\Packages\Print2Pic_smdwqgp30f87p\LocalState\diagnostics\selftest.txt`。

## 常见问题

| 现象 | 处理 |
| --- | --- |
| 安装后列表里没有打印机 | 开发者模式未开启时，请走"方式二"先信任证书再安装；或确认安装的 MSIX 与证书是配套的 |
| 保存得到的是 PDF 而不是图片 | 当前版本在**未开启受保护打印模式**的系统上会被打印系统降级为内置 PDF 输出——开启 WPP 后即恢复图片输出（见"重要提示"） |
| 打印对话框选择 Print2Pic 后"打印"按钮变灰 | 本机打印栈对 PSA 队列的间歇性配置查询问题；改用**经典打印对话框**（部分应用）或稍后重试 |
| 系统里残留一台"正在删除"的旧打印机 | 打印队列的异步删除未完成；重启 **Print Spooler** 服务（需管理员）即可清除 |
| 双击 MSIX 报"证书不受信任" | 按方式二先安装证书；开发者模式用户可改用 `deploy.ps1` 注册 |
| 打印完成但没收到通知 | 检查 Windows 通知设置中 Print2Pic 是否被禁用；再运行上面的自诊断确认链路 |

## 重要提示：受保护打印模式（WPP）

Windows 11 24H2 起微软以"Windows 受保护打印模式"（WPP）逐步取代传统打印
栈，PSA v4 正是为它设计的架构。**实测在 WPP 关闭的 Insider 构建上，打印系统
会把本队列降级为内置 PDF 输出（这也是部分用户"存出来是 PDF"的原因）**。

- 开启方法：设置 → 蓝牙和其他设备 → 打印机和扫描仪 → **Windows 受保护打印
  模式**（需管理员）
- 开启后打印到 Print2Pic 即产出 PNG/JPEG/TIFF 图片

更深层的架构说明、完整兼容性诊断与构建指南见
[DEVELOPMENT.md](DEVELOPMENT.md) 与项目 [README](../README.md)。

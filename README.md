<div align="center">

<img src="packaging/Assets/Logo/Square150x150Logo.png" width="96" alt="Print2Pic logo" />

# Print2Pic

**A driver-less Windows virtual printer that saves any print output as PNG, JPEG or TIFF images.**

Built on Microsoft's Print Support App (PSA) v4 *Virtual Printer Architecture* —
no third-party print drivers, no kernel components, just an MSIX-packaged app.

[English](README.md) · [简体中文](README.zh-CN.md)

**[Install](#install) · [Usage](#usage) · [Troubleshooting](docs/INSTALL.md)**

</div>

---

## Contents

- [What it does](#what-it-does)
- [Install](#install)
- [Usage](#usage)
- [Features](#features)
- [How it works](#how-it-works)
- [Requirements](#requirements)
- [Build](#build)
- [Project layout](#project-layout)
- [Known pitfalls](#known-pitfalls)
- [Credits & references](#credits--references)
- [License](#license)

## What it does

Print from **any** Windows application — Notepad, Word, browsers, IDEs — and pick
the **Print2Pic** queue. Windows shows its native *Save Print Output As* dialog,
you choose where to save, and Print2Pic renders the print job into image files.

The only user-facing feedback is the standard *Save Print Output As* dialog
(pick location, file name and one of the **PNG / JPEG / TIFF** filters — exactly
like *Microsoft Print to PDF*, but for images) and a completion notification
afterwards.

## Install

**From a Release (recommended)** — download `Print2Pic.msix` and
`Print2Pic.cer` from the Releases page, then:

1. Install the certificate: double-click `Print2Pic.cer` → *Local Machine* →
   *Trusted People*
2. Double-click `Print2Pic.msix`

**From source (Developer Mode)** — clone the repo and run:

```powershell
powershell -ExecutionPolicy Bypass -File packaging\deploy.ps1
```

Uninstall at any time with `packaging\remove.ps1` (the printer queue is removed
with it).

## Usage

1. Print from any application (Ctrl+P) and pick **Print2Pic**
2. Choose location, file name and format in the Save dialog
   (filter: **PNG / JPEG / TIFF**)
3. A notification tells you how many images were written and where

**Multi-page documents**

| Format picked | Behavior |
| --- | --- |
| TIFF | all pages become frames of that single file |
| PNG / JPEG | page 1 keeps the picked name, pages 2…N become `name-2.png`, `name-3.png`, … in the same folder |

**Print options** (print dialog → *More settings*): resolution
96 / 150 / 300 / 600 DPI (default 300), color / grayscale / monochrome.

## Features

- **Driver-less** — the queue is installed by an MSIX manifest entry
  (`windows.printSupportVirtualPrinterWorkflow`); no print driver package, no
  kernel code, no driver signing. Works alongside the deprecation of
  third-party v3/v4 print drivers.
- **PNG / JPEG / TIFF** output, selectable in the Save dialog filter.
- **DPI control** (96 / 150 / 300 / 600) via the print dialog's advanced
  settings (standard `PageResolution` feature, default 300).
- **Grayscale / Monochrome** honoring, rendered with BT.601 luminance.
- **Localized queue name in 16 languages** — e.g. "Print2Pic 图片打印机"
  (zh-Hans), "Print2Pic 画像プリンター" (ja), "Print2Pic-Bilddrucker" (de),
  "Print2Pic (imprimante d'images)" (fr); resolved per user UI language via
  `ms-resource:PrinterName` (`packaging/strings/<lang>/resources.resw`).
- **Localized completion/failure notifications** (same 16 languages).
- **Robust task model** — per-job activation, deferral + cancellation-safe,
  crash-guarded (a task failure can never take the print host down), full
  diagnostics at the package's `LocalState\diagnostics\`.
- **Built-in selftest** — `print2pic.exe --selftest` verifies the whole chain
  in-package (component load, PRI strings, toast rendering) and shows a result
  summary; details in docs/INSTALL.md.

## How it works

```
Application ──print──▶ Windows print stack (v4 class driver, SoftwareAppMon port)
                           │  Save Print Output As dialog  (native, per OutputFileTypes)
                           ▼
                Print2Pic.Tasks  (C#/WinRT component, in-process server via WinRT.Host)
                           │  VirtualPrinterDataAvailable event
                           │  OXPS ──PrintWorkflowPdlConverter(XpsToPdf)──▶ PDF
                           │  PDF passthrough (GetContentFileAsync) for PDF-emitting apps
                           │  PdfDocument ──render──▶ Bgra8 pixels (DPI from ticket)
                           │  BitmapEncoder ──▶ PNG / JPEG / TIFF files
                           │  localized completion/failure toast
                           ▼
                     CompleteJob(Succeeded)
```

The printer queue itself is declared in `packaging/AppxManifest.xml`
(`printsupport2:PrintSupportVirtualPrinter`); Windows' deployment extension
handler installs the queue and registers the PSA at package deployment time.
The task component (`Print2Pic.Tasks`, a C#/WinRT runtime component) is hosted
by `WinRT.Host.dll` through an `windows.activatableClass.inProcessServer`
entry. Rendering uses only in-box APIs: `PrintWorkflowPdlConverter`,
`Windows.Data.Pdf` and `Windows.Graphics.Imaging`.

## Requirements

| | |
| --- | --- |
| OS | Windows 11 24H2 or newer (PSA v4 APIs require build 10.0.26100+) |
| Runtime | .NET 8.0 Desktop Runtime |
| Deployment | Developer Mode (sideload via `Add-AppxPackage -Register`) or a signed package |

> **Note** — during validation on a Windows 11 Insider build (26300) with
> Windows Protected Print **off**, the print stack bypasses PSA task
> activation and falls back to its built-in PDF file-printer pipeline (this
> also reproduces with Microsoft's own reference samples); enabling
> **Windows Protected Print mode** is the likely switch. See
> [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for the full diagnosis. All
> shipped fixes are already in place, and the component activation chain is
> verified in-package by the built-in selftest (4/4 PASS).

## Build

```powershell
# build + tests
dotnet build Print2Pic.slnx -c Release
dotnet test  Print2Pic.slnx -c Release

# one-time: self-signed certificate for local MSIX signing
powershell -ExecutionPolicy Bypass -File packaging\make-cert.ps1

# build the signed MSIX (makepri + makeappx + signtool)
powershell -ExecutionPolicy Bypass -File packaging\make-package.ps1
# artifact: build\out\Print2Pic.msix
```

## Project layout

```
src/Print2Pic.Core      pure logic: format resolution, page naming, DPI policy, grayscale
src/Print2Pic.Tasks     C#/WinRT component: PSA v4 background tasks
src/Print2Pic.Main      package entry app - selftest / opens printer settings
tests/                  xUnit tests for the core logic
packaging/              AppxManifest, PDC/PRI assets, build & deploy scripts
docs/INSTALL.md         user guide (install/use/troubleshooting)
docs/DEVELOPMENT.md     build, packaging, architecture, diagnosis history
```

## Known pitfalls

Learned the hard way while building this; the short list (details in
[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)):

- The printer display name **must** be a PRI resource (`ms-resource:`) — a
  literal string installs "successfully" but silently creates no queue.
- The PDC `PageResolution` options must live in a schema-keyword namespace;
  vendor names break DEVMODE generation for every GDI application.
- The staging script must copy `Assets\` **contents**, not the folder (nested
  `Assets\Assets\` breaks the declared `PdcFile` path the same silent way).
- `WinRT.Host.runtimeconfig.json` must be shipped next to `WinRT.Host.dll` —
  without it `DllGetActivationFactory` fails with `0x80008093`, activation is
  broken and the print system falls back to PDF. (This also affects the
  public reference samples.)
- XML comments must not contain `--` (e.g. writing `--selftest` inside a
  manifest comment fails makeappx with an "invalid token" error).

## Credits & references

- [Print Support App v4 API design guide](https://learn.microsoft.com/en-us/windows-hardware/drivers/devapps/print-support-app-v4-design-guide) — Microsoft
- [MSIX manifest specification for Print Support Virtual Printer](https://learn.microsoft.com/en-us/windows-hardware/drivers/devapps/msix-manifest-specification-print-support-virtual-printer) — Microsoft
- [cube-soft/cube.psa.samples](https://github.com/cube-soft/cube.psa.samples) —
  the only public PSA v4 sample set we could validate against; its
  `Minimal` sample reproduces the same system-level bypass on our machine.

## License

MIT — see the repository for details.

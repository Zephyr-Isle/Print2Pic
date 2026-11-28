<div align="center">

<img src="packaging/Assets/Logo/Square150x150Logo.png" width="96" alt="Print2Pic logo" />

# Print2Pic

**A driver-less Windows virtual printer that saves any print output as PNG, JPEG or TIFF images.**

Built on Microsoft's Print Support App (PSA) v4 *Virtual Printer Architecture* —
no third-party print drivers, no kernel components, just an MSIX-packaged app.

[English](README.md) · [简体中文](README.zh-CN.md)

</div>

---

## What it does

Print from **any** Windows application — Notepad, Word, browsers, IDEs — and pick
the **Print2Pic** queue. Windows shows its native *Save Print Output As* dialog,
you choose where to save, and Print2Pic renders the print job into image files.

| Printers & scanners | Rendered output (sample) |
| --- | --- |
| ![Print2Pic queue installed in the Printers folder](docs/images/printers-folder.png) | ![A sample page rendered by Print2Pic](docs/images/sample-output.png) |

Every print job pops the standard *Save Print Output As* dialog — pick the
location, the file name and one of the **PNG / JPEG / TIFF** filters, exactly
like *Microsoft Print to PDF*, but for images.

## Features

- **Driver-less** — the queue is installed by an MSIX manifest entry
  (`windows.printSupportVirtualPrinterWorkflow`); no print driver package, no
  kernel code, no driver signing. Works alongside the deprecation of
  third-party v3/v4 print drivers.
- **PNG / JPEG / TIFF** output, selectable in the Save dialog filter.
- **Multi-page aware**
  - TIFF: all pages become frames of the single file you pick;
  - PNG/JPEG: page 1 keeps the picked file name, pages 2…N become
    `name-2.png`, `name-3.png`, … siblings in the same folder.
- **DPI control** (96 / 150 / 300 / 600) via the print dialog's advanced
  settings (standard `PageResolution` feature, default 300).
- **Grayscale / Monochrome** honoring, rendered with BT.601 luminance.
- **Localized queue name in 16 languages** - e.g. "Print2Pic 图片打印机"
  (zh-Hans), "Print2Pic 画像プリンター" (ja), "Print2Pic-Bilddrucker" (de),
  "Print2Pic (imprimante d'images)" (fr); English, Simplified Chinese, Traditional Chinese, Japanese, Korean, German, French, Spanish, Italian, Portuguese, Russian, Dutch, Polish, Turkish, Czech and Arabic (16 languages, merged multilingual PRI).
  Resolved per user UI language via `ms-resource:PrinterName`
  (`packaging/strings/<lang>/resources.resw`).
- **Robust task model** — per-job activation, deferral + cancellation-safe,
  crash-guarded (a task failure can never take the print host down), full
  diagnostics at `%TEMP%\Print2Pic\print2pic.log` and the package's
  `LocalState\diagnostics\`.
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
                           │  PdfDocument ──render──▶ Bgra8 pixels (DPI from ticket)
                           │  BitmapEncoder ──▶ PNG / JPEG / TIFF files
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
> also reproduces with Microsoft's own reference samples). See
> [docs/INSTALL.md](docs/INSTALL.md#) for the full
> diagnosis; enabling **Windows Protected Print mode** is the likely switch.
> All shipped fixes (including the missing
> `WinRT.Host.runtimeconfig.json`, see below) are already in place, and the
> component activation chain is verified end-to-end (`ActivateInstance` →
> `hr=0x0`).

## Build & install

```powershell
# build + tests
dotnet build Print2Pic.slnx -c Release
dotnet test  Print2Pic.slnx -c Release

# one-time: self-signed certificate for local MSIX signing
powershell -ExecutionPolicy Bypass -File packaging\make-cert.ps1

# build the signed MSIX (makepri + makeappx + signtool)
powershell -ExecutionPolicy Bypass -File packaging\make-package.ps1

# deploy (Developer Mode) — creates the printer queue
powershell -ExecutionPolicy Bypass -File packaging\deploy.ps1

# uninstall (removes the queue)
powershell -ExecutionPolicy Bypass -File packaging\remove.ps1
```

## Project layout

```
src/Print2Pic.Core      pure logic: format resolution, page naming, grayscale
src/Print2Pic.Tasks     C#/WinRT component: PSA v4 background tasks
src/Print2Pic.Main      package entry app - opens printer settings when launched
tests/                  xUnit tests for the core logic
packaging/              AppxManifest, PDC/PRI assets, build & deploy scripts
docs/INSTALL.md         full build/deploy/troubleshooting documentation
```

## Known pitfalls (learned the hard way)

These are documented in detail in
[docs/INSTALL.md](docs/INSTALL.md); the short list:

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

## Credits & references

- [Print Support App v4 API design guide](https://learn.microsoft.com/en-us/windows-hardware/drivers/devapps/print-support-app-v4-design-guide) — Microsoft
- [MSIX manifest specification for Print Support Virtual Printer](https://learn.microsoft.com/en-us/windows-hardware/drivers/devapps/msix-manifest-specification-print-support-virtual-printer) — Microsoft
- [cube-soft/cube.psa.samples](https://github.com/cube-soft/cube.psa.samples) —
  the only public PSA v4 sample set we could validate against; its
  `Minimal` sample reproduces the same system-level bypass on our machine.

## License

MIT — see the repository for details.

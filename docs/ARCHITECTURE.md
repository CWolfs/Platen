# Platen: architecture

Platen is a standalone Windows desktop scanning application targeting `.NET 10` (`net10.0-windows10.0.19041.0`) with an embedded Microsoft Edge WebView2 studio UI and a local HTTP loopback backend.

## Solution layout

```
D:\dev\platen\
  Platen.slnx
  src\
    Platen.Core\          Domain engine (UI-free, testable)
      Scanner\            Discovery, eSCL client, EWS ink/status telemetry, models
      Imaging\            Non-destructive cleanup pipeline (crop, deskew, whitening, B&W, photo)
      Ocr\                Windows WinRT OCR engine wrapper and word geometry model
      Export\             Compact PDF 1.4 writer (DeviceGray/DeviceRGB + invisible OCR text layer) and image export
      Presets\            Built-in and custom scan presets, filename template resolver
      Session\            Multi-page document session store (immutable raw scans + edit states)
      Settings\           JSON settings persistence under %APPDATA%\Platen\
    Platen.App\           Native Windows desktop host
      Host\               WinForms dark/light titlebar window, WebView2 host, native dialogs
      Api\                Local 127.0.0.1 HTTP server serving UI assets, images and JSON endpoints
      wwwroot\            Night and Day studio UI (index.html, styles/, app/)
      Assets\             Application icon (Platen.ico)
  tests\
    Platen.Tests\         xUnit tests for eSCL XML, imaging, PDF, OCR geometry, presets and naming
  rules\                  Writing style, UI design, tenets, code safety and Codex Astra workflow
  docs\                   Architecture, roadmap, verified KB (docs/kb/) and research (docs/research/)
```

## Subsystems

### 1. Scanner discovery and eSCL engine (`Platen.Core/Scanner/`)
- **Discovery (`ScannerDiscovery`)**: locates the scanner without relying on Windows WSD scan drivers. Checks the configured IP/hostname first, then resolves `HP1F1DF2` and `HP1F1DF2.local` over DNS/mDNS, then inspects Windows WIA read-only for `Presentation URL` (`http://<ip>`), and supports manual host entry.
- **eSCL protocol (`EsclScannerClient`)**: speaks HTTP eSCL 2.5 directly to `/eSCL/ScannerCapabilities`, `/eSCL/ScannerStatus` and `/eSCL/ScanJobs`.
  - Requests clean `image/jpeg` at hardware resolution (75 to 1200 DPI on flatbed, 75 to 600 DPI on ADF).
  - Supports `Auto` input source: checks `/eSCL/ScannerStatus` and chooses `Feeder` when `AdfState == ScannerAdfLoaded`, otherwise `Platen`.
  - Runs a streaming multi-page ADF loop (`GET <JobUri>/NextDocument` until `404 Not Found`), emitting each page into the session as soon as it arrives.
  - Wraps every job in `try / finally` to send `DELETE <JobUri>` after completion, cancellation or error.
  - Surfaces active device jobs as busy and requires explicit user confirmation (`Clear job`) before cancelling an existing job on the scanner.
  - Retries cleanly when the ENVY 7640 wakes from Wi-Fi power-saving mode.
- **EWS telemetry (`HpEwsClient`)**: reads `/DevMgmt/ConsumableConfigDyn.xml` for Black (K) and Tri-colour (CMY) ink percentages and `/DevMgmt/ProductStatusDyn.xml` for printer alerts.

### 2. Multi-page session store (`Platen.Core/Session/`)
- Stores each scanned or imported page's raw image once under `%LOCALAPPDATA%\Platen\Sessions\<sessionId>\raw\`.
- Never mutates raw files. Each page holds a `PageEditState` (cleanup mode, rotation, fine deskew angle, auto-deskew flag, normalised crop rectangle, brightness, contrast, sharpness) and a rendered cache version number.
- Supports reordering, rotating, duplicating, reversing page order (for manual duplex workflows), deleting, applying one page's cleanup settings to all pages, and importing existing JPG/PNG/BMP files alongside scanned pages.

### 3. Non-destructive image cleanup (`Platen.Core/Imaging/`)
Uses MIT-licensed `SkiaSharp` (`SKBitmap` BGRA8888 / Gray8 and `libjpeg-turbo`) with direct pixel buffers:
- **Auto-crop (`AutoCropDetector`)**: detects dark scanner lid edges or paper boundaries on a downsampled pass and produces a normalised crop rectangle the user can adjust interactively.
- **Auto-deskew (`DeskewEstimator`)**: computes horizontal projection-profile variance across `-10.0°` to `+10.0°` (coarse then fine `0.25°` steps) to straighten crooked flatbed or feeder scans.
- **Multi-item and spread split (`MultiItemSplitter`)**: connected-component foreground detection separates multiple receipts or photos placed on one flatbed scan, plus a two-page book spread split.
- **Blank-page detection (`BlankPageDetector`)**: margin-safe luminance variance and ink-ratio check flags blank feeder sheets for one-click removal.
- **Cleanup profiles (`DocumentCleanupProcessor`)**:
  - `Original`: raw scan, optional rotation, deskew and crop only.
  - `MagicDocument`: estimates the smooth local paper background via separable morphological dilation (rolling-ball envelope) and Gaussian smoothing (`MorphologicalBackground`), dividing out uneven shadows and grey cast without dark halos while preserving coloured ink and stamps.
  - `CrispGreyscale`: morphological background whitening combined with luminance contrast stretch for compact greyscale documents.
  - `HighContrastBw`: exact 2D integral-image Sauvola adaptive thresholding (`SauvolaBinariser`) with a soft anti-aliased edge ramp for receipts and faint text.
  - `PhotoVivid`: gentle contrast, natural saturation and unsharp-mask clarity for photographs.
- **Adjustments**: rotation (`0`, `90`, `180`, `270`), fine deskew angle, manual crop, brightness, contrast and unsharp-mask sharpness.

### 4. Built-in offline OCR (`Platen.Core/Ocr/`)
- Uses `Windows.Media.Ocr.OcrEngine` from the Windows 10/11 SDK (`net10.0-windows10.0.19041.0`), running locally with zero external binaries.
- Produces lines and word bounding boxes in image pixel coordinates for both invisible PDF text layers and one-click `Copy text` in the UI.
- Caches OCR results per `(pageId, renderVersion)` so saving a PDF or copying text does not re-run OCR unnecessarily.

### 5. Compact PDF 1.4 and image export (`Platen.Core/Export/`)
- **PDF writer (`CompactPdfWriter`)**: builds valid PDF 1.4 documents directly in C# with exact byte-offset cross-reference tables.
  - Encodes greyscale and B&W pages as true single-channel `/DeviceGray` JPEG streams (no RGB inflation) and colour pages as `/DeviceRGB` JPEG streams.
  - Supports quality tiers (`Compact`, `Balanced`, `High`, `Maximum`) and optional target DPI cap.
  - Converts each page's physical dimensions to PDF points (`72 pt/in`) from the page's effective DPI.
  - Embeds OCR words in PDF invisible text mode (`3 Tr`) scaled horizontally (`Tz`) and positioned over the image so standard PDF viewers support Ctrl+F search, text selection and copy.
- **Image export**: saves single or multi-page PNG or JPEG files (`_01`, `_02` suffixes for multi-page documents).
- **Quick Save collision safety**: never silently overwrites an existing file. Appends `_2`, `_3`, and so on when a target filename already exists.

### 6. Desktop host and studio UI (`Platen.App/`)
- **WinForms + WebView2 host (`MainForm`)**: native `WinExe` with zero console window, per-monitor DPI awareness, custom `Platen.ico`, and DWM dark/light titlebar synchronised with the active Night/Day theme.
- **Loopback API (`LocalApiServer`, `ScannerApiRoutes`, `SessionApiRoutes`, `ExportAndSettingsRoutes`)**: binds strictly to `http://127.0.0.1:<ephemeral-port>/` with host/origin verification and a per-launch `X-Platen-Token` required on all `/api/*` requests. The token is delivered exclusively from `MainForm` via `PostWebMessageAsJson` after verified navigation, never from an unauthenticated HTTP endpoint. File open/reveal actions accept opaque export IDs mapped in native code.
- **Native Windows dialogs**: folder picker, Save As dialog, Open File dialog (import images), Open saved file, Reveal in Explorer (`explorer.exe /select`) and Copy bitmap to Windows clipboard.
- **Studio UI (`wwwroot/`)**: three-pane Night and Day desktop workspace adhering to [rules/ui-design.md](../rules/ui-design.md) and [rules/writing-style.md](../rules/writing-style.md).

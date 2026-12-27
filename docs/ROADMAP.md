# Platen: roadmap

## Milestone 1: Foundation and protocol verification
- [x] Probe live HP ENVY 7640 eSCL 2.5 capabilities, status and EWS ink endpoints (`192.168.1.118`)
- [x] Diagnose installed HP Smart / myHP failure modes (`docs/research/hp-smart-findings.md`)
- [x] Establish repository at `D:\dev\platen` with `AGENTS.md`, `rules/`, `docs/kb/` and `docs/research/`
- [x] Complete Codex Astra architecture review (round 1)

## Milestone 2: Core engine (`Platen.Core` and `Platen.Tests`)
- [x] Scanner discovery (saved host, hostname/mDNS `HP1F1DF2`, WIA presentation URL fallback)
- [x] eSCL 2.5 client: capabilities, live status, confirmed job cancellation, flatbed scan, streaming ADF loop, preview scan
- [x] HP EWS client: Black (K) and Tri-colour (CMY) ink telemetry
- [x] Non-destructive session store (immutable raw scans + per-page `PageEditState` + unsaved tracking)
- [x] Fast SkiaSharp image cleanup pipeline (auto-crop, auto-deskew, rolling-ball Magic Document and Crisp Greyscale, integral-image Sauvola High-Contrast B&W, Photo Vivid, blank-page detection, multi-item and book-spread splitting, brightness/contrast/sharpness)
- [x] Windows WinRT OCR wrapper with `MaxImageDimension` downsampling, `TextAngle`, auto-orient and smart title suggestion
- [x] Compact PDF 1.4 writer (verified single-channel `/DeviceGray` and `/DeviceRGB` JPEG streams + invisible searchable OCR text layer) and PNG/JPEG export
- [x] Presets and configurable filename templates with collision-safe Quick Save and safe multi-page Save As
- [x] Unit and regression tests covering eSCL XML, URI validation, imaging, deskew, crop rotation, PDF structure, safe export and naming

## Milestone 3: Desktop studio (`Platen.App`)
- [x] Native WinForms + Edge WebView2 host with synchronised Night/Day titlebar, unsaved-work close confirmation and native Windows dialogs
- [x] Domain-split loopback HTTP API with native WebView2 token delivery, authenticated image loading and opaque export IDs
- [x] Three-pane Night and Day studio UI: presets and scan settings, interactive zoom/crop/before-after canvas, drag-to-reorder multi-page rail, guided manual duplex and export panel
- [x] Keyboard shortcuts (`Ctrl+Enter`, `Ctrl+S`, `Ctrl+Shift+S`, `R`, `L`, `Delete`, arrow keys, modal-aware)

## Milestone 4: Review, verification and installation
- [x] Codex Astra round 2 code and Night/Day UI review and fixes
- [x] Full `dotnet test -c Release` green (20/20 tests)
- [x] Live read-only hardware check against HP ENVY 7640 (`192.168.1.118`)
- [x] Night and Day screenshot capture and visual review
- [x] Release build (`D:\dev\platen\publish\Platen.exe`), custom `Platen.ico` and Desktop + Start Menu shortcuts

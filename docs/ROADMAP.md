# Platen: roadmap

## Milestone 1: Foundation and protocol verification
- [x] Probe live HP ENVY 7640 eSCL 2.5 capabilities, status and EWS ink endpoints (`192.168.1.118`)
- [x] Diagnose installed HP Smart / myHP failure modes (`docs/research/hp-smart-findings.md`)
- [x] Establish repository at `D:\dev\platen` with `AGENTS.md`, `rules/`, `docs/kb/` and `docs/research/`
- [ ] Complete Codex Astra architecture review

## Milestone 2: Core engine (`Platen.Core` and `Platen.Tests`)
- [ ] Scanner discovery (saved host, hostname/mDNS `HP1F1DF2`, WIA presentation URL fallback)
- [ ] eSCL 2.5 client: capabilities, live status, stuck-job cleanup, flatbed scan, streaming ADF loop, preview scan
- [ ] HP EWS client: Black (K) and Tri-colour (CMY) ink telemetry
- [ ] Non-destructive session store (immutable raw scans + per-page `PageEditState`)
- [ ] Fast image cleanup pipeline (auto-crop, auto-deskew, Magic Document, Crisp Greyscale, High-Contrast B&W, Photo Vivid, brightness/contrast/sharpness)
- [ ] Windows WinRT OCR wrapper with word bounding boxes and per-version cache
- [ ] Compact PDF 1.4 writer (`/DeviceGray` and `/DeviceRGB` JPEG streams + invisible searchable OCR text layer) and PNG/JPEG export
- [ ] Presets and configurable filename templates with collision-safe Quick Save
- [ ] Unit tests covering eSCL XML, imaging, PDF structure, OCR placement and naming

## Milestone 3: Desktop studio (`Platen.App`)
- [ ] Native WinForms + Edge WebView2 host with synchronised Night/Day titlebar and native Windows dialogs
- [ ] Local loopback HTTP API with session token guard and image streaming
- [ ] Three-pane Night and Day studio UI: presets and scan settings, interactive zoom/crop/before-after canvas, drag-to-reorder multi-page rail and export footer
- [ ] Keyboard shortcuts (`Ctrl+Enter`, `Ctrl+S`, `Ctrl+Shift+S`, `R`, `L`, `Delete`, arrow keys)

## Milestone 4: Review, verification and installation
- [ ] Codex Astra code review and fixes
- [ ] Full `dotnet build` and `dotnet test` green
- [ ] Live read-only hardware check against HP ENVY 7640 (`192.168.1.118`)
- [ ] Night and Day screenshot capture and visual review (including Codex Astra `-i` check)
- [ ] Release build, custom `Platen.ico` and Desktop + Start Menu shortcuts

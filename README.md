# Platen

Standalone Windows desktop scanning studio for the HP ENVY 7640 and eSCL (AirScan) network scanners.

Platen connects directly to the scanner over local HTTP using eSCL and HP EWS, without HP accounts, cloud services or Windows WSD.

## Capabilities
- Auto-discovers the scanner by hostname, mDNS, saved IP or Windows WIA presentation URL, and clears orphaned scan jobs that lock the hardware.
- Shows live scanner state, ADF paper-loaded status and cartridge ink levels.
- Scans from flatbed (75 to 1200 DPI) and 50-sheet ADF (75 to 600 DPI), or chooses ADF automatically when paper is loaded.
- Keeps raw scans untouched while applying non-destructive auto-crop, auto-deskew, background whitening, crisp greyscale, high-contrast B&W, photo mode, manual crop and rotation.
- Combines flatbed, ADF and imported images into one multi-page document with drag-to-reorder thumbnails.
- Exports compact PDFs with an embedded invisible OCR text layer using Windows built-in WinRT OCR, plus PNG and JPEG output.
- Saves with one click using reusable scan presets and configurable filename templates.
- Runs in both Night and Day themes.

## Layout
- `src/Platen.Core`: scanner discovery, eSCL client, EWS telemetry, image cleanup, WinRT OCR, PDF writer, presets and settings.
- `src/Platen.App`: native Windows desktop host (WinForms + Edge WebView2), local loopback API and studio UI (`wwwroot/`).
- `tests/Platen.Tests`: unit and integration tests for eSCL XML parsing, imaging, PDF output, presets and naming.
- `rules/`: writing style, UI design, engineering rules, tenets and Codex Astra workflow.
- `docs/`: architecture, roadmap, verified hardware knowledge base (`docs/kb/`) and dated investigations (`docs/research/`).

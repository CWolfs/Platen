# Platen

Standalone Windows desktop scanning studio for eSCL (Apple AirScan / Mopria) network scanners, built and tested with the HP ENVY 7640.

Platen connects directly to your scanner over local HTTP using standard eSCL (and optional HP EWS telemetry for ink levels and Wi-Fi signal), with no vendor accounts, cloud services or Windows WSD scan drivers.

![Platen desktop scanning studio](docs/images/platen-studio.jpg)

## Works with
- Any network scanner supporting **eSCL / AirScan** over local HTTP (most modern Wi-Fi and Ethernet scanners from HP, Canon, Epson, Brother, Xerox and Ricoh).
- Auto-discovers installed Windows network scanners via WIA presentation URL, or connects directly to any IP address or hostname entered in Settings.
- Optional HP EWS telemetry (`/DevMgmt/ConsumableConfigDyn.xml` and `/IoMgmt/Adapters`) adds live ink bars and Wi-Fi signal diagnostics on compatible HP devices and fails soft on other brands.

## Capabilities
- Shows live scanner state, document feeder paper-loaded detection, cartridge ink levels and Wi-Fi signal strength.
- Streams image transfers with live progress, per-read stall detection, marker-aware JPEG completion recovery and guaranteed job cleanup (`DELETE /eSCL/ScanJobs/<id>`).
- Scans from flatbed (up to 1200 DPI) and document feeder (up to 600 DPI), or chooses the feeder automatically when paper is loaded.
- Keeps raw scans untouched while applying non-destructive rolling-ball background whitening (`Magic document` and `Crisp greyscale`), integral-image Sauvola binarisation (`High-contrast B&W`), `Photo vivid`, auto-crop, manual visual crop, projection-profile auto-deskew, multi-item flatbed splitting, two-page book-spread splitting and blank-page removal.
- Combines flatbed, feeder and imported images into one multi-page document with drag-to-reorder thumbnails and guided manual duplex (`Scan duplex backs`).
- Exports compact PDFs with true single-channel `/DeviceGray` or `/DeviceRGB` JPEG streams and an embedded invisible searchable text layer using Windows built-in WinRT OCR, plus PNG and JPEG output.
- Saves in one click using reusable scan presets, offline OCR title suggestions and collision-safe filename templates.
- Runs in both Night and Day themes.

## Build and run
Requires Windows 10/11, the `.NET 10` SDK and Microsoft Edge WebView2 Runtime (pre-installed on Windows 11).

```powershell
dotnet test Platen.slnx -c Release
dotnet publish src/Platen.App/Platen.App.csproj -c Release -r win-x64 --no-self-contained -o publish
.\publish\Platen.exe
```

## Layout
- `src/Platen.Core`: scanner discovery, eSCL client, streaming reader, JPEG completion tracker, SkiaSharp image cleanup, WinRT OCR, PDF writer, presets and settings.
- `src/Platen.App`: native Windows desktop host (WinForms + Edge WebView2), local loopback API and studio UI (`wwwroot/`).
- `tests/Platen.Tests`: unit and regression tests for eSCL XML, streaming recovery, imaging, PDF output, presets and naming.
- `rules/`: writing style, UI design, engineering rules, tenets and Codex Astra workflow.
- `docs/`: architecture, roadmap, verified hardware knowledge base (`docs/kb/`) and dated investigations (`docs/research/`).

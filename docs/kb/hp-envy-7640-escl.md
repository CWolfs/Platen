# HP ENVY 7640: eSCL, EWS and platform facts

Verified against the local HP ENVY 7640 series network device (`HP1F1DF2`).

## Device identity `[SRC]`
- Model name: `HP ENVY 7640 series`
- Model number: `E4W47A`
- Firmware version: `NSM2CN2022AR`
- Hostname: `HP1F1DF2` (`HP1F1DF2.local` resolves over local DNS/mDNS)
- Observed IPv4 address: `192.168.1.118`
- WIA Presentation URL property (`38919`): `http://192.168.1.118`

## eSCL 2.5 endpoints (`http://<host>/eSCL/...`) `[SRC]`
- `GET /eSCL/ScannerCapabilities`: returns XML (`xmlns:scan="http://schemas.hp.com/imaging/escl/2011/05/03"`, `xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm"`, `<pwg:Version>2.5</pwg:Version>`).
- `GET /eSCL/ScannerStatus`: returns scanner state (`Idle`, `Processing`), `<scan:AdfState>` (`ScannerAdfEmpty` or `ScannerAdfLoaded`) and recent `<scan:JobInfo>` records including `<pwg:JobUri>`, `<scan:Age>`, `<pwg:JobState>` and `<pwg:JobStateReasons>`.
- `POST /eSCL/ScanJobs`: starts a scan job using a `<scan:ScanSettings>` XML body and returns `201 Created` with the job URL in the `Location` header.
- `GET <JobUri>/NextDocument`: streams the next scanned page. Returns `404 Not Found` when all pages (single flatbed sheet or all ADF sheets) have been transferred.
- `DELETE <JobUri>`: cancels or cleans up an active or orphaned scan job.

### Platen (flatbed) capabilities `[SRC]`
- Coordinate units: three-hundredths of an inch (`1/300 in`).
- Bounds: `MinWidth = 8`, `MaxWidth = 2550` (8.50 in), `MinHeight = 8`, `MaxHeight = 3508` (11.693 in, covers Letter and A4).
- Risky margins (300ths of an inch): Left `34`, Right `34`, Top `42`, Bottom `45`.
- Colour modes: `Grayscale8`, `RGB24`.
- Formats: `image/jpeg`, `application/pdf`, `application/octet-stream`.
- Discrete resolutions (DPI): `75`, `100`, `200`, `300`, `600`, `1200`.
- Supported intents: `Document`, `Photo`, `Preview`, `TextAndGraphic`.

### ADF (feeder) capabilities `[SRC]`
- Simplex only (`AdfSimplexInputCaps`). No hardware duplex unit.
- Feeder capacity: `50` sheets.
- ADF options: `DetectPaperLoaded` (reflected in `/eSCL/ScannerStatus` `<scan:AdfState>`).
- Bounds (300ths of an inch): `MinWidth = 8`, `MaxWidth = 2550` (8.50 in), `MinHeight = 8`, `MaxHeight = 4200` (14.00 in, covers US Legal).
- Risky margins (300ths of an inch): Left `16`, Right `0`, Top `35`, Bottom `35`.
- Colour modes: `Grayscale8`, `RGB24`.
- Formats: `image/jpeg`, `application/pdf`, `application/octet-stream`.
- Discrete resolutions (DPI): `75`, `100`, `200`, `300`, `600` (1200 DPI is flatbed only).
- Supported intents: `Document`, `Photo`, `Preview`, `TextAndGraphic`.

### Hardware image adjustment ranges `[SRC]`
- Brightness: `0` to `2000`, normal `1000`, step `1`.
- Contrast: `0` to `2000`, normal `1000`, step `1`.
- Threshold: `0` to `255`, normal `128`, step `1`.

### Observed firmware quirks `[SRC]`
- `<pwg:MakeAndModel>` in `/eSCL/ScannerCapabilities` reports `psc1600` and `<pwg:SerialNumber>` reports `8` (placeholder firmware values). Use WIA/EWS or hostname for display names rather than those two eSCL fields.
- `<scan:Age>` in `/eSCL/ScannerStatus` increments at approximately 60 ticks per second on firmware `NSM2CN2022AR` (measured +140 in 2.362 seconds), not whole seconds. Do not display `<scan:Age>` as seconds.
- Orphaned jobs left in `Processing` (`JobScanning`) remain listed in `/eSCL/ScannerStatus` with climbing `<scan:Age>`. During the 2026-12-27 probe a subsequent `/eSCL/ScannerStatus` request timed out at 5 seconds while `/DevMgmt/ConsumableConfigDyn.xml` still returned `200 OK` (whether the stuck job caused the timeout is inferred, not proven).

## HP EWS / LEDM endpoints (`http://<host>/DevMgmt/...` and `/IoMgmt/...`) `[SRC]`
- `GET /DevMgmt/ProductStatusDyn.xml`: returns live printer status XML (`200 OK`).
- `GET /DevMgmt/ConsumableConfigDyn.xml`: returns `<ConsumableInfo>` entries with `ConsumableLabelCode` (`CMY` at station `0`, `K` at station `1`) and `ConsumablePercentageLevelRemaining`.
- `GET /DevMgmt/ProductConfigDyn.xml`: returns hardware memory (`64542` KB RAM), sleep settings (`PowerSaveTimeout`) and firmware download metadata.
- `GET /IoMgmt/Adapters`: returns active network interface (`Eth0`, `Wifi0`, `usb0`), Wi-Fi channel, `SignalStrength` (1–5) and `dBm`.
- `GET /Scan/Status`: returns HP ScanStatus XML (`200 OK`). `GET /Scan/Capabilities` returns `404 Not Found` on this firmware.

## Local platform facts `[SRC]`
- Windows WinRT OCR (`Windows.Media.Ocr.OcrEngine`) is installed locally with language `en-GB` (English (United Kingdom)).
- Microsoft Edge WebView2 Runtime is installed system-wide.
- `.NET 10` SDK (`10.0.405`) is installed locally.

# HP Smart / myHP diagnostic findings (2026-12-27)

Investigation of the installed HP Smart / myHP app (`AD2F1837.myHP` version `64.52650.17152.0`) alongside live probes of the HP ENVY 7640 (`192.168.1.118`).

## Findings

### 1. Application footprint and telemetry crash `[SRC]`
- Installed package location: `C:\Program Files\WindowsApps\AD2F1837.myHP_64.52650.17152.0_x64__v10z8vjag6ke6`.
- Bundles a 217.8 MB core library (`HP.HPX.dll`), 23.6 MB `HPScan.dll`, 9.0 MB `HPPageLift.UWP.dll`, embedded WebView2 and unrelated PC modules (wallpaper, audio, proximity sensor, telemetry SDKs).
- `LocalState\xfiles.log` recorded an unhandled `System.NullReferenceException` inside `HP.Jarvis.DataCollection.Queue.QueueManager.ExecuteNextAction()`, caught by `HP.HPX.App.HookCrashHandlers`.

### 2. Orphaned eSCL jobs and timeouts `[SRC]`
- Initial `GET http://192.168.1.118/eSCL/ScannerStatus` returned `<pwg:State>Processing</pwg:State>` with job `/eSCL/ScanJobs/24c54099-eb92-1f2b-9cbe-3c52821f1df2` at `<scan:Age>1920</scan:Age>` (later measured to be ~60 Hz device ticks rather than seconds, so roughly 32 seconds) in `JobScanning` with `ImagesCompleted = 0`, `ImagesToTransfer = 1`.
- Live `/IoMgmt/Adapters` inspection later on 2026-12-27 showed `Wifi0` at `SignalStrength = 1`, `dBm = -87` on 2.4 GHz channel 5, matching the observed `ImageTransferError` stalls over Wi-Fi.
- Minutes later, `GET /eSCL/ScannerStatus` timed out at 5 seconds while `/DevMgmt/ConsumableConfigDyn.xml` responded immediately.
- A subsequent check showed `<pwg:State>Idle</pwg:State>` with recent jobs marked `Aborted` (`JobCanceledAtDevice`, `ImageTransferError`), confirming interrupted HTTP image transfers on the device.
- Implication for Platen `[INF]`: always wrap eSCL scan sessions in `try / finally` with `DELETE <JobUri>`, inspect `/eSCL/ScannerStatus` before creating a new job, clear stale `Processing` jobs, and use generous read timeouts with retry on wake.

### 3. Greyscale-to-RGB double compression `[SRC]`
- `LocalState\scanSettings.json` contained:
  `{"PaperSource":"Flatbed","DetectEdges":false,"Duplex":false,"ScanColorMode":"Gray","Content":"Document","Resolution":300,"PageSize":"EntireAvailable","IsOrientationEnabled":false,"IsEnhancementEnabled":true,"IsAutoHealEnabled":false,"IsIDCardScan":false,"IsBookScan":false,"IsMultiPageScan":false,"ScanAdfFace":"Simplex","Compression":"Medium","ScannerAvailabe":true}`
- Inspection of `LocalState\.hpscan\` showed raw scanner outputs (`scan19430325.jpg`: `2550x3508`, mode `L`, 300 DPI, 1354.4 KB) re-encoded into RGB JPEGs (`7_05_11_BxK7ggiGf-kvXNAapQry4g.jpg`: `2544x3504`, mode `RGB`, 300 DPI, 1302.6 KB) after hidden enhancement.
- Implication for Platen `[INF]`: preserve single-channel greyscale through cleanup and embed `/DeviceGray` JPEG streams directly into PDFs to keep files compact and sharp.

### 4. Windows WSD port fragility `[SRC]`
- Windows has `HP1F1DF2 (HP ENVY 7640 series)` bound to a generic WSD print/scan port (`WSD-5caa35ae-f654-4dc4-8514-ca8c52a076ad`) using Microsoft's generic `WSD Scan Device` WIA driver.
- Direct HTTP eSCL bypasses WSD completely and exposes live ADF paper detection (`ScannerAdfLoaded`) and exact discrete capabilities without driver abstraction loss.

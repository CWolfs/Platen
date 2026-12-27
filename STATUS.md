# Platen: status

## Current state
- Platen v0.1.0 is built, tested, published (`D:\dev\platen\publish\Platen.exe`) and installed with Desktop and Start Menu shortcuts.
- All 20 unit and regression tests pass in Release mode (`dotnet test Platen.slnx -c Release`).
- Live read-only verification against the HP ENVY 7640 (`HP1F1DF2`, `192.168.1.118`) confirmed connected status and live Black (50%) and Colour (30%) cartridge ink levels in the published app.
- Night and Day desktop screenshots captured and visually verified.

## Codex Astra reviews completed
- **Round 1 (architecture and protocol review, `gpt-6.3-astra`, `high`)**:
  - Evidence: `.platen-work/evidence/architecture/astra/architecture-answer-1.md`.
  - Fixed: removed age-based auto-deletion of active scanner jobs, pinned acquisition host, disabled HTTP redirects, validated relative/same-host job `Location` URIs, distinguished `409`/`503`/`410`/`404`, validated full Skia JPEG decode, migrated from ImageSharp to MIT-licensed SkiaSharp 3.119.4, moved `CodePagesEncodingProvider` registration before cp1252 lookup, wrote raw binary PDF header bytes, verified 1-component SOF0 `/DeviceGray` JPEG output, added Helvetica metrics and WinRT `TextAngle` support, clamped OCR images to `OcrEngine.MaxImageDimension`, fixed deskew sign and row sampling, handled all 8 EXIF orientations, used unique `FileMode.CreateNew` temp files with non-overwriting Quick Save, split `LocalApiServer` by domain, moved session token delivery to native `PostWebMessageAsJson` with auth on all `/api/*` routes, and mapped file open/reveal via opaque export IDs.
- **Round 2 (implementation and Night/Day UI review, `gpt-6.3-astra`, `xhigh` with `-i` screenshots)**:
  - Evidence: `.platen-work/evidence/code-review/astra/code-review-answer-2.md`.
  - Fixed: restricted Save As overwrite strictly to exact user-confirmed single-file paths (multi-page JPEG/PNG never overwrites unapproved numbered files), added `FormClosing` unsaved-pages and active-scan confirmation, reconciled `/api/pages` on partial/cancelled scans and imports, required explicit confirmation bound to exact `host` and `jobUri` for manual job cancellation, switched job creation to `HttpCompletionOption.ResponseHeadersRead`, transformed normalised crop rectangles across manual rotation and auto-orient, serialised UI edits with `viewerRequestSeq` guard, updated Quick draft preset to 200 DPI, fixed `.ink-fill` block rendering and CSP-safe DOM width assignment, improved contrast on primary buttons and save folder summary, styled `Clear all` as a confirmed danger action, made Settings Test and Choose folder provisional until Save settings, and made the centre toolbar wrap cleanly on narrow windows.

- **Round 3 (scan-hang investigation, `gpt-6.3-astra`, `high`)**:
  - Evidence: `.platen-work/evidence/scan-hang/astra/scan-hang-answer-3.md`.
  - Fixed: replaced full-body buffering with streaming `EsclDocumentReader` (separate first-byte, 15s inactivity, 3s post-EOI grace and overall sheet deadlines, plus live KB progress), added marker-aware `JpegCompletionTracker` (ignores EXIF thumbnail `FF D9`, handles split reads and restart markers), added rotating `ScannerDiagnosticLog` (`%LOCALAPPDATA%\Platen\scanner.log`), added live `/IoMgmt/Adapters` Wi-Fi signal telemetry and weak-signal badge (`<= -80 dBm`), renamed `AgeSeconds` to `RawAge` after confirming ~60 Hz ticks on ENVY 7640, and updated KB/research docs.

## What is next
- Live physical scan test with the user (flatbed, ADF multi-page, guided manual duplex, multi-item split, and searchable PDF text selection in Edge/Adobe Reader).
- Optional future work: Type0/Identity-H subset font embedding with `/ToUnicode` CMap for non-WinAnsi Unicode OCR scripts.

## Handover notes
- Keep raw scans untouched on disk in `%LOCALAPPDATA%\Platen\Sessions\`.
- Persistent settings and custom presets live in `%APPDATA%\Platen\settings.json`.
- Do not trigger a physical scan during automated verification without asking the user first.

# Platen: status

## Current state
- Repository created at `D:\dev\platen`.
- Hardware probe of the HP ENVY 7640 (`HP1F1DF2`, `192.168.1.118`, model `E4W47A`, firmware `NSM2CN2022AR`) confirmed eSCL 2.5 over local HTTP, 50-sheet simplex ADF with paper-loaded detection, flatbed up to 1200 DPI, EWS ink telemetry and Windows WinRT OCR (`en-GB`).
- Investigation of the installed HP Smart / myHP package (`AD2F1837.myHP` 64.52650.17152.0) recorded in [docs/research/hp-smart-findings.md](docs/research/hp-smart-findings.md).

## In flight
- Architecture review with Codex Astra (`gpt-6.3-astra`, `high`).
- Initial implementation of Platen: eSCL scanner client, non-destructive image cleanup pipeline, WinRT OCR searchable PDF export, preset and naming manager, and Night/Day desktop UI.

## What is next
1. Complete Codex Astra design review and incorporate findings.
2. Implement `src/Platen.Core` (scanner discovery, eSCL client, image pipeline, OCR, PDF writer, presets, settings) and `tests/Platen.Tests`.
3. Implement `src/Platen.App` (native WinForms + Edge WebView2 host, loopback API, Night and Day studio UI).
4. Run Codex Astra code review, fix findings and verify builds, unit tests, live printer status and Night/Day screenshots.
5. Publish release binary and create Desktop and Start Menu shortcuts.

## Handover notes
- Keep raw scans untouched on disk in the session folder so all edits stay non-destructive.
- Do not trigger a physical flatbed or ADF scan during automated verification without asking the user first (the user may have nothing or sensitive paper on the glass). Read-only probes (`/eSCL/ScannerCapabilities`, `/eSCL/ScannerStatus`, `/DevMgmt/ConsumableConfigDyn.xml`) are safe.

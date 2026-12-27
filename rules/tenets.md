# Tenets

How Platen is built and how knowledge is recorded.

## Direct hardware protocol first
- Talk to the HP ENVY 7640 (and other eSCL scanners) over local HTTP using standard eSCL (`/eSCL/ScannerCapabilities`, `/eSCL/ScannerStatus`, `/eSCL/ScanJobs`) and HP EWS (`/DevMgmt/ConsumableConfigDyn.xml`, `/DevMgmt/ProductStatusDyn.xml`).
- Do not depend on HP Smart, HP accounts, cloud APIs or Windows WSD scan drivers. Windows WIA is used read-only at most as one fallback source for discovering the printer's presentation URL (`http://<ip>`).
- Request clean JPEG output from the scanner and perform all cropping, deskewing, background whitening, thresholding and PDF compression locally and non-destructively. Never double-compress grayscale scans into bloated RGB JPEGs.

## Non-destructive editing and data safety
- Every scanned or imported page stores its untouched source image plus a serialisable `PageEditState`.
- Users can toggle any cleanup preset, adjust brightness/contrast/sharpness, re-crop, rotate or revert to original at any time before saving.
- Exporting a PDF embeds true `/DeviceGray` JPEG streams for greyscale/B&W pages and `/DeviceRGB` JPEG streams for colour pages, keeping files compact without washing out text.

## Knowledge base (`docs/kb/`) vs research (`docs/research/`)
- **`docs/kb/` holds verified truth only.** Record confirmed eSCL capabilities, EWS endpoints, firmware quirks, Windows OCR facts and PDF format invariants. Tag claims `[SRC]`, with no dates or speculation. Update the owning KB page in the same session whenever you confirm a new fact.
- **`docs/research/` holds work in progress.** Record dated observations, HP Smart log investigations, hypotheses, dead ends and Codex Astra findings. Tag claims `[SRC]` (verified directly from code, logs or live hardware), `[WEB]` (external documentation), `[INF]` (inferred or second-investigator claim not yet independently verified) or `[UNK]` (unknown). List every new page in `docs/research/README.md`.

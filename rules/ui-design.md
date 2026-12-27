# UI design and anti-slop guidelines

Visual design rules for Platen's desktop window. This is the visual companion to [writing-style.md](writing-style.md) (which governs all text). The aim is a calm, cohesive desktop scanning studio that looks like one hand-crafted Windows tool, not generated web cards.

## Core rules

- **Night and Day, always.** Take every colour from the shared CSS custom property palette (`:root` Night and `[data-theme="day"]` Day), never hard-code hex values in component styles or inline HTML. Every changed screen must be checked with screenshots in both Night and Day themes before finishing.
- **Contain sections visibly, with contrast.** Group related controls in panels (`--raised` on `--surface`, a crisp `1px` `--line` border, consistent padding, clear space between panels). Never dump a flat column of ungrouped labels.
- **One accent, shape tells sections apart, not rainbow colours.** Do not paint sibling panels, preset cards or left borders in different colours. Keep panel chrome neutral (`--surface` header bar over a `--raised` body) with plain `--text` titles. Use Platen's single accent (`--accent`: calm cyan in Night, deeper blue in Day) for active selection and the single primary action. Reserve semantic colours (`--green`, `--amber`, `--red`) strictly for real state (feeder paper loaded, ink low or stuck job, scanner error or destructive delete).
- **Consistent stroke icons.** Use one clean inline SVG stroke icon set (`stroke-width="1.6"`, matching geometry). Omit icons where a plain heading or label is clearer. Never mix outside icon packs.
- **Clear surface depth, never card-in-card nesting.** Build hierarchy from three flat ground levels: `--surface` canvas, `--raised` tool panels (with a `--surface` header bar) and `--base` recessed input wells (inputs, dropdowns, segmented strips). Never wrap individual setting rows inside another rounded card inside a panel.

## Visual slop to avoid

| Tell | Why it looks wrong | What to do instead |
|---|---|---|
| **Coloured left border stripes or pastel tinted card headers** | Generated dashboard cliché that fights rounded corners. | Uniform `1px` `--line` borders all round with a neutral `--surface` header bar over a `--raised` body. |
| **Nested cards inside cards** | Three competing border layers (panel, row box, input box). | Place rows directly inside the panel body so the panel frame and recessed `--base` inputs carry the hierarchy. |
| **Dropdowns blending into their panel** | Same fill as `--raised` makes pickers look flat beside recessed inputs. | Style every select, text input and number input as a `--base` well with a `1px` `--line` border. |
| **Mixed corner radii in one toolbar** | `99px` pills beside `6px` buttons and inputs look assembled from mismatched kits. | Keep sibling controls in a bar on `6px` radius and matching heights. Reserve `99px` strictly for compact status pills (`Feeder loaded`). |
| **Repeated information across panes** | Showing the same summary or settings in two panes wastes space. | Give each pane one job: left = presets and scan/cleanup controls, centre = interactive page canvas, right = multi-page strip and export. |
| **Competing primary buttons** | Multiple filled accent buttons in one bar dilute the main action. | At most one primary accent button per bar, panel or modal. Keep secondary actions neutral or ghost. |
| **Decorative glow, gradients or heavy shadows** | Breaks the calm matte desktop feel and looks muddy in Day theme. | Flat surfaces from the palette, crisp `1px` borders, subtle elevation only on popups, modals and the floating paper sheet on the canvas. |
| **Empty filler cards** | Static "No edits applied" or "None yet" boxes add noise. | Hide empty optional sections. In the empty canvas state, offer working Scan and Import buttons directly. |
| **Modals floating bare over busy screens** | Dialogs compete visually with page thumbnails underneath. | Place modals over a dimmed full-window backdrop (`rgba(0, 0, 0, 0.48)`) that closes on outside click or `Esc`. |
| **Layout shift on hover or toggle** | Changing borders or padding on hover jitters sibling controls. | Keep border widths and padding identical across rest, hover, active and disabled states. |

## Button and control hierarchy

All action buttons share `6px` radius and matching heights per size tier:

- **Primary**: filled `--accent-fill`, `--accent` border, `--on-accent` semibold text. At most one per bar, modal or panel (`Scan` in the scan rail, `Save PDF` in the top bar).
- **Secondary**: `--raised` fill, `1px` `--line` border, `--text`. Standard bordered actions (`Preview`, `Save as`, `Import`, `Apply to all`).
- **Ghost**: transparent at rest, `--hover` fill with `1px` `--line` border on hover. Quiet toolbar and icon-bar actions (`Rotate left`, `Crop`, `Night / Day`, `Settings`).
- **Danger**: `--red` text and subtle `--red-border`, stronger tint on hover. Destructive actions (`Delete page`, `Clear all`, `Delete preset`).
- **Segmented strip**: mode switches (`Scan | Cleanup`, `Auto | Flatbed | Feeder`, `Night | Day`) sit inside one recessed `--base` container with a `1px` `--line` border. The active segment uses `--selection` fill and `--accent` text/border, never Primary fill.

## Layout and spacing

- **Three-pane studio layout**:
  - Top bar (`48px` height): Platen wordmark, live scanner status pill with ink level bars and Reset/Reconnect trigger, quick filename input, `Save PDF` primary button, `Save as`, theme toggle (`Night | Day`), Settings button.
  - Left panel (`284px`): segmented `Scan | Cleanup` switch, visible panels with `--surface` headers and `--raised` bodies.
  - Centre canvas (`1fr`): neutral matte `--canvas` desk surface showing the active page with crisp paper shadow, interactive visual crop box overlay, hold-to-compare original button, and a compact floating bottom action bar (zoom, rotate, crop, deskew, copy text, delete).
  - Right panel (`236px`): vertical drag-to-reorder page thumbnail rail (`Pages`) with page numbers, source tags (`Feeder`, `Flatbed`, `File`), reverse-order action (for manual duplex), `+ Scan page` tile, and docked Export panel (format, quality, Searchable text toggle, save folder summary).
- **Spacing**: `8px` between sibling controls, `4px` inside tightly coupled pairs, `12px` panel body padding, `10px` gap between panels.

## Verification before landing

1. Capture full-window screenshots in both Night and Day themes for empty state, populated multi-page state, Cleanup/Crop active state and Settings modal.
2. Inspect every PNG (and pass them to Codex Astra with `-i`) for contrast, padding balance, truncation, alignment and compliance with [writing-style.md](writing-style.md).

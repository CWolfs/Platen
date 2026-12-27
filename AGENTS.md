# Platen: agent guide

Platen is a standalone Windows desktop scanning tool built for the HP ENVY 7640 and other eSCL (AirScan) network scanners. **Start with [STATUS.md](STATUS.md)**: the current state, what is in flight, what is next and the handover notes. Update it at the end of every work session, or when context runs low. Then read [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/ROADMAP.md](docs/ROADMAP.md) and [docs/kb/README.md](docs/kb/README.md) before starting substantial work.

This root guide stays short (well under agent-harness truncation limits). Detailed rules live in **`rules/*.md`** below. Read the relevant file before working in its area.

## Writing: read the style guide first
**Before you write or edit any text a user or an agent reads, read [rules/writing-style.md](rules/writing-style.md), and check what you wrote against it before the change lands.** That covers UI text (labels, tooltips, modals, empty states), status lines, errors, presets and docs. In short:
- **UK English everywhere** we write (code comments, identifiers and commit messages too). External API and protocol names stay as spelt (`Color`, `Grayscale8`, `Initialize`).
- **A scanner app is a tool, not a document.** Words for labels, one sentence at most on screen, detail behind a reveal.
- **Cut subtitles, plumbing notes and narration.** No second line under a heading, tab or preset card that restates it. No footer listing internal files Platen writes. No narrating controls, no empty filler cards ("None yet"), no always-on badges, no design notes in brackets, no semicolons, no em dashes, no exclamation marks.
- **Never point a user at `docs/` in the UI.** Say the fact in plain words.

## Non-negotiable rules (every session)
- **Talk directly to the hardware over eSCL and EWS.** Never rely on HP Smart, cloud accounts or Windows WSD when local eSCL HTTP is available. Clean up scan jobs in every exit path (`DELETE /eSCL/ScanJobs/<id>`) so the scanner never stays locked ([rules/tenets.md](rules/tenets.md)).
- **Raw scans are never overwritten.** Every scanned page keeps its original image untouched in the session store. Cleanup filters, rotation, deskew and crop are non-destructive and reversible until export ([rules/tenets.md](rules/tenets.md)).
- **Update the KB whenever you verify new hardware or protocol facts.** Any time an investigation, fix or feature confirms an eSCL capability, EWS endpoint, firmware quirk or Windows OCR behaviour, record it in [docs/kb/](docs/kb/README.md) in the same session, tagged `[SRC]`, with no dates or guesses ([rules/tenets.md](rules/tenets.md)).
- **Update research docs as you investigate.** Record hypotheses, dated observations, HP Smart log findings, dead ends and second investigators' claims in [docs/research/](docs/research/README.md) in the same session, tagged `[SRC]`, `[WEB]`, `[INF]` or `[UNK]`, and list any new page in its index ([rules/tenets.md](rules/tenets.md)).
- **Night and Day, visible containment, no UI slop.** Every colour comes from the shared theme palette, never hard-coded hex values in views. Follow [rules/ui-design.md](rules/ui-design.md) for panels, buttons and layout. Verify every changed screen in both Night and Day themes before finishing ([rules/ui-design.md](rules/ui-design.md)).
- **Code style and safety.** K&R braces always, file-scoped namespaces, plain camelCase private fields (no `_`/`m_`) with PascalCase for `const` and `static readonly` fields, cyclomatic complexity max 20, file length soft 700 / hard 800 (split by composition, never partial files for length), CRLF in working copy and LF in git ([rules/code-and-safety.md](rules/code-and-safety.md)).
- **Name and group by domain, never by wave or batch.** Group files, classes, functions and tests by what they own (e.g. `Scanner/`, `Imaging/`, `Export/`, `Presets/`), never by delivery order (`phase1`, `wave2`, `batch3`) ([rules/code-and-safety.md](rules/code-and-safety.md)).
- **Stay on `main` or use a worktree, and commit only your own changes.** Check `git status`, stage files by name (never `git add -A`), and run `dotnet build` plus targeted `dotnet test` before finishing ([rules/code-and-safety.md](rules/code-and-safety.md)).
- **Codex Astra 6.3 (`gpt-6.3-astra`, `high`) is required** as second investigator and reviewer on non-trivial changes. Say what it ran and found in every report ([rules/codex-astra.md](rules/codex-astra.md)).

## Rule files (`rules/`)

| File | Read before… |
|---|---|
| [rules/writing-style.md](rules/writing-style.md) | Writing or editing any UI text, labels, modals, errors, presets or documentation |
| [rules/ui-design.md](rules/ui-design.md) | Designing or changing any screen, panel, toolbar, button, layout or theme token |
| [rules/tenets.md](rules/tenets.md) | Designing features, touching scanner protocol or imaging code, or updating `docs/kb/` or `docs/research/` |
| [rules/codex-astra.md](rules/codex-astra.md) | Invoking Codex Astra for investigation, review or screenshot comparisons |
| [rules/code-and-safety.md](rules/code-and-safety.md) | Writing C#, HTML/CSS/JS, scripts, tests or git commits |

## For Codex itself
When started with a brief (`"Read <brief>.md and answer it."`), that brief is your whole task, including after compaction. Never pick up tasks from `STATUS.md`, never edit, stage, commit or push repository files unless the brief explicitly asks, and keep a running draft. Full Codex rules: [rules/codex-astra.md](rules/codex-astra.md).

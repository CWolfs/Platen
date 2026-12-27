# Code style, lint, tests and engineering rules

## Code style, lint and tests
- **Line endings: CRLF in the working copy, LF in git** (`.gitattributes`, `.editorconfig`). Run `dotnet format` after editing C# files with tools that write LF.
- **Braces on the same line** (K&R), always used, even for one-line bodies. File-scoped namespaces.
- **No prefixes on field names** (`_field`, `s_field`, `m_field`). Private and protected fields are plain camelCase (`httpClient`, `sessionPages`). `const` and `static readonly` fields are PascalCase (`DefaultPort`, `EsclNamespace`). Use `this.` only where a parameter or local shadows a field. Enforced by `.editorconfig` (`IDE1006`, `IDE0003`).
- **Cyclomatic complexity max 20** per method (`CA1502`, configured in `CodeMetricsConfig.txt`). Refactor with dispatch tables, small helpers or early returns. Do not suppress it.
- **File length:** soft limit 700 lines, hard limit 800 lines. Split by responsibility using composition, never by splitting one oversized class into partial files.
- **Organise with domain folders.** Group files by what they own (`Scanner/`, `Imaging/`, `Ocr/`, `Export/`, `Presets/`, `Session/`, `Settings/`, `Host/`), matching namespaces to folders. Never group or name files, classes or tests by delivery order (`phase1`, `wave2`, `batch3`).
- **Write for a human reader: give code room to breathe.** Separate logical steps inside a method with a blank line: after guard clauses or early returns, before and after loops or multi-line `if` blocks, between declarations and the code that uses them, and before a final `return` in longer methods. Applies to C#, JavaScript, CSS and PowerShell scripts alike.
- **Run targeted tests plus full build before finishing.** Run `dotnet build` with zero warnings/errors on code style rules and `dotnet test` covering everything your change touches.

## Engineering and hardware safety rules
- **Stay on `main` or use a git worktree.** Commit only your own changes, staging files by name (never `git add -A`).
- **Never trigger a physical scan during automated tests or background checks.** Read-only probes (`/eSCL/ScannerCapabilities`, `/eSCL/ScannerStatus`, `/DevMgmt/ConsumableConfigDyn.xml`) are safe. Physical scan jobs (`POST /eSCL/ScanJobs`) run only when the user clicks Scan or explicitly asks for a live scan test.
- **Always release scanner jobs.** Wrap every eSCL scan job in `try / finally` so cancellation, timeout or read failure always issues `DELETE <JobUri>` and never leaves the ENVY 7640 locked in `Processing`.
- **Keep raw scans immutable.** Store each scanned page's raw image once in the session folder and never overwrite it. All cleanup filters, crops and rotations render from the raw file plus an edit state object.
- **Never overwrite an existing exported file without asking.** Quick Save appends an incrementing suffix (`_2`, `_3`) on collision. Only an explicit Save As confirmation overwrites an existing path.
- **Keep user settings and session scratch separate.** Persistent preferences and custom presets live in `%APPDATA%\Platen\`. Disposable session images and cached thumbnails live in `%LOCALAPPDATA%\Platen\Sessions\` and clean up cleanly.
- **Keep the roadmap and status current.** Update [docs/ROADMAP.md](../docs/ROADMAP.md) checkboxes and [STATUS.md](../STATUS.md) when milestones complete.

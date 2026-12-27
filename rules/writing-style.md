# Writing style

How Platen's text reads, in every place a user or an agent reads it: the desktop window, status lines, errors, presets, tooltips and documentation. The aim is text that sounds like a person who knows the hardware, not like a generated page. This page holds every writing rule, and AGENTS.md only points here.

Some of these patterns come from [unslop-ui](https://github.com/felipebasurto/unslop-ui) (MIT) and the writing rules it takes from Lauren Tan's unslop skill in [pstack](https://github.com/cursor/plugins/tree/main/pstack) (MIT). The rest are our house rules.

## Every text

**UK (British) English only**, in everything we write: docs, KB and research pages, code comments, identifiers we name, UI text, error messages, log messages and commit messages. Colour, behaviour, centre, grey, greyscale, licence (noun), analyse, initialise, normalise, serialise, optimise, customise, organise, recognise, cancelled. Names from elsewhere stay exactly as they are: eSCL XML tags and values (`ColorMode`, `Grayscale8`, `Platen`, `Feeder`), .NET and WinRT APIs (`Color`, `Initialize`), file formats and quoted hardware strings. When editing a file, fix any US spelling you touch in our own text.

**Never point a user at `docs/` in the UI.** `docs/` is the developers' notebook. Nothing in the desktop UI names KB or research files. Say the fact itself in plain user words. KB citations belong in code comments, tests and `docs/` only.

**Cut first, write little.** The usual fix is to delete. A rewrite may only say what is true and checked: a value the code or hardware shows, a name Platen uses, a fact the KB holds. Never add a number, a speed or a benefit that nothing backs.

**Plain words.** These read as generated. Use the plain word or cut:

| Don't write | Write |
|---|---|
| crucial, pivotal, vital, key (as an adjective) | important, or cut |
| seamless, seamlessly, effortless, robust, powerful, comprehensive | cut, or say what it does |
| enhance, elevate, empower, unlock, streamline, supercharge | improve, let, open, or the real verb |
| leverage, utilise, harness (as verbs) | use |
| delve, dive into, explore (for "read" or "look at") | read, look at |
| showcase, boast, feature (as verbs), serve as, stand as | show, has, is |
| landscape, ecosystem, paradigm, substrate, primitive, flywheel, north star, tapestry | the concrete thing |
| in order to, it's worth noting that, note that, simply, just, actually, really | cut |

**Sentence patterns to drop:**
- **"Not just X, but Y"** and **"X isn't A, it's B"**: say the point.
- **Forced threes**: "fast, simple and reliable" when only one is true and checked.
- **False ranges**: "from quick receipts to whole archives". Name what it covers.
- **-ing tails**: "…, ensuring the file stays small", "…, making it easy to…". Cut the tail, or make it its own sentence with a subject.
- **Adverbs doing a number's job**: "much faster", "significantly smaller". Give the number or cut the adverb.
- **Generic conclusions and aphorisms**: "And that changes everything.", "Small change, big difference." State the fact or stop.
- **Dramatic or punchy taglines**: staccato fragments and copywriter sign-offs ("In one click.", "Cleanly.", "Done."). State a concrete fact the reader acts on, or cut it.
- **Figurative verbs and metaphors**: "under the hood", "the heart of the app", "breathes life into". Say the literal thing.
- **Bold lead-ins that repeat their line**: "**Crop:** Crop trims the edges…". Keep a lead-in only when it adds something.
- **Synonym cycling**: one name per thing, repeated. Use `flatbed` (not "glass" and "platen" and "bed" in one paragraph in the UI), `feeder` (for ADF in the UI), `page` (for one scanned sheet), `document` (for the active set of pages) and `preset` (for a saved scan profile).

**Punctuation:**
- **No semicolons.** End the sentence with a full stop, or use a comma or colon where it fits.
- **No em dashes, and no spaced hyphens used as dashes.** End the sentence or use a comma. An en dash in a range ("75–1200 DPI") and a lone "—" for an empty value are fine.
- **A colon introduces a list, an example or a label and its value**, not a second clause. "Off: original scan" is a label and its value. Two clauses belong in two sentences.
- **Parentheses hold a value, a unit or a name**, not an explanation. An aside worth saying is a sentence of its own. One that isn't is cut.
- **No exclamation marks.**

**Shape:** one idea per sentence, active voice ("Platen saves the PDF", not "the PDF is saved by Platen"), sentence case for headings and labels.

## UI text

Text in the desktop window (labels, buttons, tooltips, empty states, status lines, errors) says what is true and what to do, in as few words as it takes. A scanner app is a tool, not a document: users scan it, they don't read it.
- **Words, not sentences**, for labels, buttons, headings and column names. Drop articles (*a*, *an*, *the*, *this*) in short commands and labels ("Delete page", "Clear stuck job", not "Delete this page").
- **Front-load the keyword** in narrow panels and lists so truncation keeps the word that matters.
- **One sentence at most for text always on screen** (a hint, an empty state, a description, a status line). A problem or error may take two short ones: what is wrong, then the fix ("Scanner did not respond at 192.168.1.118. Check power and Wi-Fi, then try Reconnect.").
- **More detail goes behind a reveal, on demand**: a tooltip or an expandable section. Even there keep it to a few sentences.
- **Show, don't describe**: a value, a count, a preview or a status icon beats a sentence about it.
- **Say it once**: no secondary labels or descriptions the layout already gives, and no tooltip that repeats its control's name.
- **Match modal titles to their confirm button**: state the exact action in the title ("Delete preset?", never "Are you sure?" or "Warning") and echo that verb on the confirm button ("Delete preset", never "Yes" or "Confirm").
- **Shortcuts stay bare**: write `Ctrl+S`, never "Press Ctrl+S" or "Esc to cancel".
- **Empty states name the next step**: offer the working scan or import action directly. Hide empty optional sections rather than showing "None yet".
- **Quiet confirmations**: after saving or copying, show one short line naming the result plus at most one or two next-step buttons (`Open file`, `Show in folder`). Never dump internal XML, GUIDs or job URIs into a toast.
- **No drama, no hype**: not "Oops! Scanner busy!".

Cut these:

| Tell | Example | Fix |
|---|---|---|
| **Narrating what is visible (botsplaining)** | "Click Scan to start scanning from your printer", "Drag pages below to reorder them" | Cut. The control says it. |
| **Design notes** | "(takes about 3 seconds)", "(updates live)" | Cut, or state the one actionable fact plainly in a tooltip. |
| **Subtitle reflex** | A second line under a heading, tab or preset card ("Document PDF" / "Best for everyday multi-page documents") | Delete it. Keep a second line only for concrete facts the title does not give (`300 DPI · Greyscale · Magic`). |
| **Eyebrow labels and fake numbers** | Uppercase category tags over ordinary headings, or `01 / 02` on unordered preset cards | Cut. Number only real page order. |
| **Internal plumbing** | "Stored in `%APPDATA%\Platen\settings.json`", "Sends HTTP POST to `/eSCL/ScanJobs`" | Cut. Users act on the result, not the plumbing. |
| **Raw URIs and IDs** | "Cleared `/eSCL/ScanJobs/24c54099-...`" | Use plain words ("Cleared stuck scan job."). Put URIs in logs only. |
| **Empty filler and shortcuts** | "Esc to cancel" beside Cancel, "No pages yet", "No edits applied" | Cut. Show a note only when there is a real change or problem. |
| **Saying it three times** | Label, placeholder and tooltip all saying "Filename" | One cue: the label. A placeholder may show a format (`2026-12-27_Scan`). |
| **Badges and dots from nothing** | A "READY" or "PRO" pill that always shows | Show badges only from real hardware or document state (e.g. `Feeder loaded`, `Stuck job`). |
| **Decorative icons** | An icon beside every row or heading | An icon is the control, or carries meaning the text does not. |
| **Arrows on buttons** | "Save →" | Cut the arrow. |
| **Vague buttons** | "OK", "Submit", "Go", "Click here" | The result: "Save PDF", "Scan", "Clear job", "Reconnect". |
| **Long titles** | A section heading or card title of six words or more | Five words at most. |
| **Apologies and drama** | "Oops!", "Sorry, something went wrong" | What happened, then what to do. |

Before you add a sentence to a screen, ask what the user does differently after reading it. If nothing, cut it.

## Checking a text

Before a change with new text lands:
1. Read every string visible on the screen aloud, including dynamic status strings, toasts and error messages. Where you stumble, shorten. Where it says nothing new, cut.
2. Check it against the word list, sentence patterns, punctuation rules and UI tells table above.
3. Verify every fact in it against the code or hardware. A rewrite that needs a fact you do not have is a cut instead.
4. Inspect screenshots in both Night and Day themes across empty, populated, editing and saved states.

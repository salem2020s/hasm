# RM-6a journal editor reflow

Base production commit `df477980f7bce005ba334fc32d8e94fe4282c876`. Candidate source and tests `97b685be`, before this evidence was committed. The candidate screenshots and geometry use the production Web bundle with deterministic, synthetic Playwright fixtures in Chromium. They cover Arabic RTL and English LTR. Windows/Tauri rendering, native screen-reader behavior, and real-backend acceptance remain open.

| Requirement | Implementation | Evidence |
| --- | --- | --- |
| RG-5, REQ-JRN-3, DF-06 | The lines card queries its available inline width. It uses a regular table above 1020 px, a compact table through 1020 px, and labelled line cards at 850 px or below. The same fields and row keys stay mounted, with smaller layouts using fewer columns. | [960 Arabic comparison](side-by-side/ar-960x600.png), [960 English comparison](side-by-side/en-960x600.png), [line geometry](measurements/candidate-line-overflow.json) |
| R4-1, REQ-JRN-1, REQ-FIELD-2 | Date, branch and description keep their semantic roles. The redundant gap below the header inputs was removed. The description can use a 144 px minimum in the journal header, so it remains on the same row when a dock narrows the editor. | At 1366×768 with tools closed, 168 px date, 256 px branch, 612 px description, one row. [Arabic](measurements/ar-1366x768-closed.json), [English](measurements/en-1366x768-closed.json). At 1920×1080 with tools closed the description reaches its 1024 px role cap. |
| DF-07, G5 | The journal uses the surrounding workspace scroll for long documents. The shared DataTable still supplies the semantic table, compact density and focusable group. | [Base](measurements/base-line-overflow.json) and [candidate](measurements/candidate-line-overflow.json) two- and 50-line measurements. At 960×600 the base table overflowed horizontally by 200 px in Arabic and 362 px in English. Its 50-line wrapper had 1519 and 1516 px of internal vertical overflow respectively. |
| G6, G7 | Localized card labels come from the same translation keys as the column headings. The browser test checks headings and row headers, keeps draft text, selection and totals through resizing, tabs from Debit to Credit and activates Add Line with Enter. | `src/frontend/e2e-qa/journalEditor.spec.ts`. Native assistive technology still requires manual verification. |

[Reference images](reference/) use Revision 3 Final from `a2e4d157cc8b9685617b376d9f9a917178d88151` (`screenshots/<width>-<locale>-journal-0-closed.png`) at 1920×1080 and 960×600, and the Revision 4 archive (`evidence/<locale>-1366-closed-after.png`) on the base commit at 1366×768. [Comparisons](side-by-side/) show the approved reference, [production base](before/) and [candidate production bundle](production/) for each locale and size. Shell geometry and sample documents differ between the prototypes and the Web fixture. The two-line captures use a new draft with the tools closed. The separate [combined Arabic](production/ar-960x600-combined.png) and [combined English](production/en-960x600-combined.png) captures use the existing Revision 4 field-sizing journey with calculator and Learning Mode enabled. [Measurements](measurements/) include its four tool states for each locale and size.

Accounting, validation, posting and calculation code are outside this slice. Combined-tool first-paint acceptance with the new calculator placements remains tracked in RM-6b (#557).

## Protected geometry gate

The journal subset of the existing geometry gate reports four passes and two failures. The failures are the pinned old measurements at 960×600. DF-06 expects an 832 px minimum and wrapper overflow. The browser now measures 0 px and no overflow in both directions. DF-04 pins English to zero full lines above Save with Calculator and combined tools. The browser now measures one full line in both cases. The suite's hard geometry assertions passed. The protected expectations and integrity hashes require the existing change-control process. This draft carries the results for independent review and leaves those files untouched.

## Executed checks

- 56 focused Playwright QA cases passed, including the journal axe cases, four header tool states, two- and 50-line geometry, keyboard navigation and dynamic resize.
- Eight focused Playwright smoke cases passed at 1366×768 and at phone widths 320, 360 and 390 CSS px with wider font metrics.
- 34 targeted Web unit tests passed. Frontend typecheck, production build and `check-qa.js` passed.

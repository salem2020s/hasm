# PR 744 design review evidence

[Claude's findings](https://github.com/salem2020s/hasm/pull/744#issuecomment-7624666811). The right frames use the production bundle at `797da1a6` in Chromium on Linux, with synthetic records. All three size labels describe the production viewport in CSS pixels. Images are scaled for display.

## Approved references and production

The left frames are design-package material. Shell and journal have matching viewport references. The only approved commercial workbook frames in the R4 package are 1366×768. For cash movement, the R5 Trial balance lab is the shared reporting pattern. For stocktake, the R4 workbook example illustrates the shared structure and the R4 specification defines saved stocktake behavior. The two latter references do not depict the exact production screen or its records.

| Production screen and reference | Arabic RTL | English LTR |
|---|---|---|
| Shell · R5 Hybrid | [1920×1080](shell-ar-1920x1080.jpg) · [1366×768](shell-ar-1366x768.jpg) · [960×600](shell-ar-960x600.jpg) | [1920×1080](shell-en-1920x1080.jpg) · [1366×768](shell-en-1366x768.jpg) · [960×600](shell-en-960x600.jpg) |
| Journal · R3 combined tools | [1920×1080](journal-ar-1920x1080.jpg) · [1366×768](journal-ar-1366x768.jpg) · [960×600](journal-ar-960x600.jpg) | [1920×1080](journal-en-1920x1080.jpg) · [1366×768](journal-en-1366x768.jpg) · [960×600](journal-en-960x600.jpg) |
| Commercial · R4 commercial workbook | [1920×1080](commercial-ar-1920x1080.jpg) · [1366×768](commercial-ar-1366x768.jpg) · [960×600](commercial-ar-960x600.jpg) | [1920×1080](commercial-en-1920x1080.jpg) · [1366×768](commercial-en-1366x768.jpg) · [960×600](commercial-en-960x600.jpg) |
| Cash movement · R5 shared report pattern | [1920×1080](cash-movement-ar-1920x1080.jpg) · [1366×768](cash-movement-ar-1366x768.jpg) · [960×600](cash-movement-ar-960x600.jpg) | [1920×1080](cash-movement-en-1920x1080.jpg) · [1366×768](cash-movement-en-1366x768.jpg) · [960×600](cash-movement-en-960x600.jpg) |
| Stocktake · R4 shared workbook pattern | [1920×1080](stocktake-ar-1920x1080.jpg) · [1366×768](stocktake-ar-1366x768.jpg) · [960×600](stocktake-ar-960x600.jpg) | [1920×1080](stocktake-en-1920x1080.jpg) · [1366×768](stocktake-en-1366x768.jpg) · [960×600](stocktake-en-960x600.jpg) |

Sources include [R5 Hybrid and reporting lab](../../../../design-enhancement/revision-5/HASM-Revision-5.zip), [R3 journal reference frames](../../ui-rec-1/reference/), [R4 commercial workbook frames](../../../../design-enhancement/revision-4/HASM-Workspace-Enhancement.zip) under `evidence/current-{ar,en}-commercial-after.png`, and the [R4 stocktake behavior and workbook layout](../../../../design-enhancement/revision-4/specification/tabs-and-guidance.md). The R3 images predate D-497, which supersedes the older calculator placement. The production workbook screenshots show the Calculator, Learning Mode and Information panel enabled.

## Review findings

| Finding | Change and verification |
|---|---|
| M1 | The commercial line reflows inside the docked workspace, retaining semantic widths and visible field labels. With all tools open at 960×600, Item measures 233 px and Unit 208 px in both languages. The first row ends at y=525 AR and y=534 EN, above Save at y=545. The workbook asserts each control's width and viewport coverage, the table's fit, and the original first-row and sticky-action checks. |
| M2 | Thirty side-by-sides above compare the design packages with current production. Exact cash movement and stocktake design frames are absent from the source packages, so their left frames identify the approved shared patterns. |
| M3 | [Arabic](../comparisons/import-mapping-ar-1366x768.jpg) and [English](../comparisons/import-mapping-en-1366x768.jpg) now compare Routine Import step 3 of 7 with the current mapping screen. The lab has a source-column-first table, a transformation preview and a sequential dialog. The product has a target-field-first table with defaults and opt-in samples inside a resumable batch. The remaining layout is tracked as **R5-B4/B7 follow-up**, with production retaining its existing authorized import flow. [R5 tracker](../../../../design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md) |
| L1 and L6 | Tests assert the Arabic mixed-unit and legacy missing-unit text and the presence of both English translations. The client declares Claude's existing `totalsUnitCode` and `groups[].unitCode` fields as required and nullable. The older-server fallback remains exercised. |
| L2 | Reports opt into a named table focus stop through `scrollLabel`. Cash movement retains its named region and keyboard scroll checks. Other report tables use their native table semantics and the overflow rail when present. |
| L3 | The width slider has a visible bilingual label and retains its Home and End range checks. |
| L4 | The [English cash movement after-frame](../comparisons/cash-movement-en-960x600.jpg) uses a viewport screenshot at 960×600. |
| L5 | The short Information panel fits the complete Date row and lets keyboard users scroll to the rest while the calculator remains docked. The regression checks the date bounds and keyboard End/Home. [Arabic](information-ar-960x600.jpg) · [English](information-en-960x600.jpg) |

## Local verification

- Frontend and E2E typecheck, production build, QA and documentation checks passed.
- Focused Vitest passed 395 cases across the affected Web, shared UI and API-client suites.
- Playwright passed 231 cases across the commercial and stocktake workbooks, sealed summaries, calculator and tool column, shell, cash movement and imports, including 104 axe cases. Separate focused reruns passed both compact commercial grid accessibility cases and all eight cash movement cases for the refreshed viewport evidence.
- The geometry suite and its executed-run checker passed all 24 cases without skips or retries.

These checks use Chromium and a synthetic API. This review delta has no backend, accounting, security, Academy or AI changes. Real-backend integration and native Windows, Tauri and screen-reader testing were outside the local delta run. Claude owns the independent delta review and final hosted checks.

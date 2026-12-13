# UI modernization Wave 1 verification

Claude confirmed main `9c9b876dea0bdb1d5526d0c8fbc41c7511b5bb6b` as the base. The approved D-497/D-498 calculator decisions supersede the bottom placement depicted in Revision 4. PR #744 provides the previous design, ownership and measurement reconciliation. PR #753 records the later routine import, notification and mobile work. [Prior reconciliation and reference comparisons](../ui-modernization/README.md) · [Wave assignment](https://github.com/salem2020s/hasm/issues/741#issuecomment-7659113321)

| Requirement | Source and verification |
|---|---|
| A1 | Compared the R4 combined references, D-497/D-498 evidence, R5 checklist and existing UI modernization evidence with the confirmed main. The first group already met the calculator, combined journal and pinned-command criteria. The remaining production gaps were the duplicated Chart of Accounts scroll wrapper, the unnamed low-stock widget scroll region, saved Cash Voucher clipping, and the Web hosting policy. |
| A2 | Existing unified calculator. The rendered check covers side dock, tool combinations, floating placement and automatic fallback, with retained calculator state in RTL and LTR. [D-497/D-498 evidence](../rm-8h-unified/README.md) |
| A3 | The 960×600 combined state on the base has one complete editable row in both locales with the Save bar ending at y=600. Header heights are 134.48 px AR and 130 px EN against limits of 138 and 134 px. The date field is 168 px in both. [Journal reference and prior measurements](../rm-6b/README.md) |
| A11 | Chart of Accounts and the low-stock widget now use the shared named TableViewport. The widget keeps its native table scrolling. Tab from Refresh reaches the named scroll target in both locales and mock transports. The existing commercial and stock scroll checks exercise keyboard, both axes, RTL/LTR end positions, and keeping focus when a resize removes the rail. Chart of Accounts passed at seven window sizes in each locale. At 960×600 with all tools open the first row ends at y=559.1 AR and y=562.2 EN. The named horizontal rail reaches both ends of a 134 px AR and 116 px EN table scroll range. The comparisons pair the reviewed layout with the current reduced window. [Arabic](chart-accounts-ar-960x600.jpg) · [English](chart-accounts-en-960x600.jpg) · [Original R3 and R5 comparison](../rm-8b-chart/README.md) |
| A12 | Existing pinned-command customization remains reachable. The rendered checks cover Cancel, Save and reduced-height dialog geometry at 1366×768 and 960×600. |
| A4–A6 | Re-verified the sealed commercial summary, semantic field widths, cash report columns and workbook headers with the existing rendered fixtures. On the base at 960×600 the sealed summaries measure 58 px AR and 53 px EN, with actions ending at y=600. The Arabic saved Cash Voucher first row ended at y=549 against the action bar at y=545. Document activity now opens from the existing History tab to free the Lines space. |
| A14 | The production Web HTML carries a CSP with an exact configured API origin. Chromium verifies inline scripts are blocked and the authorized API path still works. The development guide specifies the HTTP framing headers. The `frame-ancestors` and `X-Frame-Options` headers are DEFERRED: tracker row E4-SEC-3 in `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` (owner slice E4 installer/hosting, condition: delivered and verified on the installed host); until then clickjacking protection of the hosted Web client is not in place. |
| B1/B2 | Read all 17 bilingual Learning Mode openings. The openings describe the page purpose and the shared presentation omits generic intro headings. Academy and AI stay disabled. The editorial and accounting acceptance process remains separate. |
| C1–C4 | Stock and stocktake tracking remain outside the Lines scrollports. Passed all 12 gate-on/off profiles with fresh synthetic renders. With the gate enabled, the settings input, balance and trace views are reachable. With the gate disabled, the tracking tab is absent. [Prior S5 render evidence](../s5-tracking-ui/README.md) |
| Deferred | D1 awaits Claude's contract confirmation. D2–D8/D10 and owner-controlled decisions remain in the batch tracker. Cheque register, open items and ageing remain design-only. Geometry pins require the existing protected-file process. |

## Combined journal tools at all three window sizes

The comparisons pair the reviewed D-497 implementation with the Wave 1 production bundle. The journal action bar stays in the viewport and an editable line remains visible at 960×600 in Arabic and English.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Comparison](journal-combined-ar-1920x1080.jpg) | [Comparison](journal-combined-en-1920x1080.jpg) |
| 1366×768 | [Comparison](journal-combined-ar-1366x768.jpg) | [Comparison](journal-combined-en-1366x768.jpg) |
| 960×600 | [Comparison](journal-combined-ar-960x600.jpg) | [Comparison](journal-combined-en-960x600.jpg) |

The [raw measurements](journal-tool-geometry.jsonl) cover the unmodified workspace, docked calculator, combined tools, floating calculator and automatic fallback.

## Cash voucher geometry and reference comparisons

In the candidate the entire first row fits with no tools, Calculator, or Calculator plus Learning Mode and Information Panel. The row ends at y=486 in Arabic and y=474 in English. The Save bar starts at y=545 in both locales. That leaves 59 px and 71 px respectively. All 30 Cash Voucher cases passed, including the ten at 960×600.

Reference status (corrected after review): no approved standalone Revision 3/4/5 cash voucher editor artwork exists in the repository (see the Review clarification in [RM-8a-4](../rm-8a-4/README.md)), so the 1920×1080 and 1366×768 images show the Wave 1 production capture only and are labelled "Reference: NOT AVAILABLE"; they give no reference parity (G1 stays open for this screen). The 960×600 images pair the true BEFORE state (main base `9c9b876d`, old calculator Bottom button and Activity disclosure above the editor) with AFTER (`f1855936`), both captured with the same `workbookCash.spec.ts` saved-voucher all-tools state. Measured at the base, the Arabic first row ends at y=549 under the action bar starting at y=545 (English y=534, bar y=545); after the change AR 486 and EN 474. Captures regenerated 2026-12-12 with synthetic mock data; the earlier left panes (a commercial document and the RM-8a-4 state) were wrong and are replaced.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Comparison](cash-voucher-ar-1920x1080.jpg) | [Comparison](cash-voucher-en-1920x1080.jpg) |
| 1366×768 | [Comparison](cash-voucher-ar-1366x768.jpg) | [Comparison](cash-voucher-en-1366x768.jpg) |
| 960×600 | [Comparison](cash-voucher-ar-960x600.jpg) | [Comparison](cash-voucher-en-960x600.jpg) |

## Stock tracking at all three window sizes

The six sheets show the stock document and stock count with the gate enabled and disabled, plus the enabled balance, settings and trace panels. The page has zero horizontal overflow across all 48 measured full-screen views. The 960×600 stock count panel is 688 px wide and entirely within the viewport in both locales. Wide table columns remain inside their scroll regions. [Geometry and scroll regions](tracking-geometry.json)

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Renders](tracking-ar-1920x1080.jpg) | [Renders](tracking-en-1920x1080.jpg) |
| 1366×768 | [Renders](tracking-ar-1366x768.jpg) | [Renders](tracking-en-1366x768.jpg) |
| 960×600 | [Renders](tracking-ar-960x600.jpg) | [Renders](tracking-en-960x600.jpg) |

Source, Chromium mock, HTTPS/PostgreSQL and native evidence are separate. Tauri: the exact-head `npx tauri build --debug --no-bundle` passed at `f1855936` in 2m51s on a validated local run (validator run, not a hosted check); the hosted `desktop-build` on the exact candidate remains mandatory, and no Tauri runtime was exercised. Native Windows and manual screen-reader acceptance require their own evidence.

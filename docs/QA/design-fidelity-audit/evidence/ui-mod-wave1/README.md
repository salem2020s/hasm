# UI modernization Wave 1 verification

Claude confirmed main `9c9b876dea0bdb1d5526d0c8fbc41c7511b5bb6b` as the base. The approved D-497/D-498 calculator decisions supersede the bottom placement depicted in Revision 4. PR #744 provides the previous design, ownership and measurement reconciliation. PR #753 records the later routine import, notification and mobile work. [Prior reconciliation and reference comparisons](../ui-modernization/README.md) · [Wave assignment](https://github.com/salem2020s/hasm/issues/741#issuecomment-7659113321)

| Requirement | Source and verification |
|---|---|
| A1 | Compared the R4 combined references, D-497/D-498 evidence, R5 checklist and existing UI modernization evidence with the confirmed main. Production changes start with the remaining shared scroll integration and Web hosting policy. |
| A2 | Existing unified calculator. The rendered check covers side dock, tool combinations, floating placement and automatic fallback, with retained calculator state in RTL and LTR. [D-497/D-498 evidence](../rm-8h-unified/README.md) |
| A3 | The 960×600 combined state on the base has one complete editable row in both locales with the Save bar ending at y=600. Header heights are 134.48 px AR and 130 px EN against limits of 138 and 134 px. The date field is 168 px in both. [Journal reference and prior measurements](../rm-6b/README.md) |
| A11 | Chart of Accounts now uses the shared named TableViewport. The existing commercial and stock scroll checks exercise keyboard, both axes, RTL/LTR end positions, and keeping focus when a resize removes the rail. |
| A12 | Existing pinned-command customization remains reachable. The rendered checks cover Cancel, Save and reduced-height dialog geometry at 1366×768 and 960×600. |
| A4–A6 | Reverify the sealed commercial summary, semantic field widths, cash report columns and workbook headers with the existing rendered fixtures. On the base at 960×600 the sealed summaries measure 58 px AR and 53 px EN, with actions ending at y=600. The Arabic saved Cash Voucher first row ended at y=549 against the action bar at y=545. Document activity now opens from the existing History tab to free the Lines space. |
| A14 | The production Web HTML carries a CSP with an exact configured API origin. Chromium verifies inline scripts are blocked and the authorized API path still works. The development guide specifies the HTTP framing headers. Installer application belongs to E4. |
| B1/B2 | Read all 17 bilingual Learning Mode openings. The openings describe the page purpose and the shared presentation omits generic intro headings. Academy and AI stay disabled. The editorial and accounting acceptance process remains separate. |
| C1–C4 | Stock and stocktake tracking remain outside the Lines scrollports. Reverify the gate-on/off fixtures and the authorized tracking UI with synthetic data. [Prior S5 render evidence](../s5-tracking-ui/README.md) |
| Deferred | D1 awaits Claude's contract confirmation. D2–D8/D10 and owner-controlled decisions remain in the batch tracker. Cheque register, open items and ageing remain design-only. Geometry pins require the existing protected-file process. |

## Combined journal tools at all three window sizes

The comparisons pair the reviewed D-497 implementation with the Wave 1 production bundle. The journal action bar stays in the viewport and an editable line remains visible at 960×600 in Arabic and English.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Comparison](journal-combined-ar-1920x1080.jpg) | [Comparison](journal-combined-en-1920x1080.jpg) |
| 1366×768 | [Comparison](journal-combined-ar-1366x768.jpg) | [Comparison](journal-combined-en-1366x768.jpg) |
| 960×600 | [Comparison](journal-combined-ar-960x600.jpg) | [Comparison](journal-combined-en-960x600.jpg) |

The [raw measurements](journal-tool-geometry.jsonl) cover the unmodified workspace, docked calculator, combined tools, floating calculator and automatic fallback.

## Cash voucher geometry at 960×600

In the candidate the entire first row fits with no tools, Calculator, or Calculator plus Learning Mode and Information Panel. The row ends at y=486 in Arabic and y=474 in English. The Save bar starts at y=545 in both locales. That leaves 59 px and 71 px respectively. All ten reduced-layout cases passed. [Arabic comparison](cash-voucher-ar-960x600.jpg) · [English comparison](cash-voucher-en-960x600.jpg)

Source, Chromium mock, HTTPS/PostgreSQL and native evidence are separate. Local Tauri build status is NOT RUN because this Linux executor has no Cargo/Rust toolchain or root provisioning for GTK 3 and WebKitGTK 4.1 development libraries. The hosted `desktop-build` on the exact candidate remains mandatory. Native Windows and manual screen-reader acceptance require their own evidence.

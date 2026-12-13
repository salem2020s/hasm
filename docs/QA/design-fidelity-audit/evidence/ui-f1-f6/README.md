# Owner UI directions F-1 through F-6

The continuation uses the frozen Wave 3 review commit as its base. Independent design acceptance and protected geometry decisions remain with the owner and technical lead. [Assignment](https://github.com/salem2020s/hasm/issues/741#issuecomment-7671598808)

## F-2 · Document History

| Editor | History change |
|---|---|
| Journal | Added Editor and History tabs for saved entries. History contains Document Activity, the recorded approvals, and the original event list. The header, messages and action bar remain available. |
| Cash transfer | Added Editor and History tabs for saved transfers. History contains Activity and the source event table. Draft data and the action controls remain in the editor form. |
| Cash voucher | Retained the existing History tab and its source events. |
| Commercial documents, stock documents, and stocktake | Moved the existing Activity disclosure above the source History content inside the tab. |

The tab flags a newer authorized revision observed while the editor is open. Visiting History clears the indicator for that revision. Activity retains its existing disclosure, read endpoint, and refusal behavior. Closing the disclosure or leaving History cancels pending reads. The browser cases open a journal from the inbox, reach History by keyboard, exercise the lazy read, and check the same unavailable state for the missing link in both languages and all three windows.

## F-3 · Responsive Information Panel height

The proposed replacement for R3 RG-4 uses the visible workspace height below the top bar and above the footer. The shared frame observes the column header and intrinsic tool-bay heights. The Information Panel takes the remaining height up to 24 rem. A compact 8 rem scroll area remains where space allows. If the panel and Calculator cannot fit together, the containing column scrolls instead of obscuring controls. The desktop editor keeps its own width, action bar and scroll ownership. The keyboard can reach the Information Panel and use Home and End to reveal the full last row.

The previous visual reference kept a fixed 28% height budget. The proposed panel can use more room at 1920×1080 and adjusts to the actual tool content at 1366×768 and 960×600. No protected geometry pins were edited. [R3 reference and prior production comparisons](../ui-mod-wave3/README.md#t2--workspace-tool-column) · [Before and after measurements](information-panel-geometry.json)

| Window | Arabic RTL and English LTR with Calculator and Information Panel |
|---|---|
| 1920×1080 | [Journal](information-panel-1920x1080.jpg) |
| 1366×768 | [Journal](information-panel-1366x768.jpg) |
| 960×600 | [Journal](information-panel-960x600.jpg) |

## F-1 · Navigation and tools

The owner resolved the R3/R5 width conflict in favor of a 182 px expanded navigation, a 56 px icon rail, and a 320 px default tool column. The existing 240–640 px slider, saved width and usable editor threshold remain in effect. The prior 240 px expanded scope measured 1,354 px of combined-state editor width at 1920 and 800 px at 1366. The new width yields 1,412 and 858 px. At 960, the icon rail and 578 px editor are unchanged. The six cases confirm these values in both languages and verify that the page does not scroll horizontally.

| Window | Nav / tools / editor (CSS px) | Arabic and English production evidence |
|---|---|---|
| 1920×1080 | 182 / 320 / 1412 | [Combined state](navigation-1920x1080.jpg) |
| 1366×768 | 182 / 320 / 858 | [Combined state](navigation-1366x768.jpg) |
| 960×600 | 56 / 320 / 578 | [Combined state](navigation-960x600.jpg) |

The protected geometry pins were left intact. The approved shell change for review is the full navigation width 240 → 182 px, with a matching 58 px gain in editor width when the navigation is expanded. [Measurements](navigation-measurements.jsonl) · [Earlier R3 and production comparison](../ui-mod-wave3/README.md#t2--workspace-tool-column)

## F-4 · Cash voucher editor design reference

The bilingual draft follows the approved R5 shell and the shared workbook editor. It places kind, account, date, party, reference, status and total above Lines and History. Save and Close remain outside the tab panels. History contains a discoverable Activity disclosure and the source event order. Amounts, dates and voucher numbers use direction isolation. The 960×600 version folds the navigation and keeps a horizontally scrollable Lines table when needed. The reference illustrates layout and keyboard tab behavior with sample data. The production fixture uses its existing labels, validation, actions and Calculator component.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Reference and app](cash-voucher-ar-1920x1080.jpg) | [Reference and app](cash-voucher-en-1920x1080.jpg) |
| 1366×768 | [Reference and app](cash-voucher-ar-1366x768.jpg) | [Reference and app](cash-voucher-en-1366x768.jpg) |
| 960×600 | [Reference and app](cash-voucher-ar-960x600.jpg) | [Reference and app](cash-voucher-en-960x600.jpg) |

The six production workbook journeys cover the editor header, complete first line, and Save/Close with all workspace tools docked. The draft is submitted for design acceptance. [Bilingual reference](cash-voucher-reference.html) · [Owner direction D-613](../../../../OWNER-DIRECTIVE-RECORD-2026-12-13.md#f-4-d-613-odr-2026-12-13-f-4-cash-voucher-editor-reference-cv-ref)

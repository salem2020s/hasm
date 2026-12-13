# Owner UI directions F-1 through F-6

The continuation uses the frozen Wave 3 review commit as its base. Independent design acceptance and protected geometry decisions remain with the owner and technical lead. [Assignment](https://github.com/salem2020s/hasm/issues/741#issuecomment-7671598808)

## F-2 · Document History

| Editor | History change |
|---|---|
| Journal | Added Editor and History tabs for saved entries. History contains Document Activity, the recorded approvals, and the original event list. The header, messages and action bar remain available. |
| Cash transfer | Added Editor and History tabs for saved transfers. History contains Activity and the source event table. Draft data and the action controls remain in the editor form. |
| Cash voucher | Retained the existing History tab and its source events. |
| Commercial documents, stock documents, and stocktake | Moved the existing Activity disclosure above the source History content inside the tab. |

The tab flags a newer authorized revision observed while the editor is open. A confirmed local mutation does not flag its own next revision. Visiting History clears the indicator for the current revision. An inbox link selects and focuses History on arrival. Activity retains its existing disclosure, read endpoint, and refusal behavior. Closing the disclosure or leaving History cancels pending reads. The browser cases open a journal into History from the inbox, exercise Home and End and the lazy read, and check the same unavailable state for the missing link in both languages and all three windows.

## F-3 · Responsive Information Panel height

The proposed replacement for R3 RG-4 uses the visible workspace height below the top bar and above the footer. The shared frame observes the column header and intrinsic tool-bay heights. The Information Panel uses its full content height whenever it fits in the remaining space. A compact 8 rem scroll area remains where space allows. If the panel and Calculator cannot fit together, the containing column scrolls instead of obscuring controls. The desktop editor keeps its own width, action bar and scroll ownership. The keyboard can reach the Information Panel and use Home and End to reveal the full last row.

The previous visual reference kept a fixed 28% height budget. The full Journal and Accounts panels fit at 1920×1080 beside the Calculator in both locales. At 1366×768 and 960×600 the panel adjusts to the available space and scrolls when the content is taller. The fourth row can still be partial at rest. The bounded scroll region exposes the final row with End in both languages. Short-height visual fidelity is partial and tracked under RM-5-F3. [R3 reference and prior production comparisons](../ui-mod-wave3/README.md#t2--workspace-tool-column) · [Before and after measurements](information-panel-geometry.json)

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [R3 and production](information-panel-ar-1920x1080.jpg) | [R3 and production](information-panel-en-1920x1080.jpg) |
| 1366×768 | [R3 and production](information-panel-ar-1366x768.jpg) | [R3 and production](information-panel-en-1366x768.jpg) |
| 960×600 | [R3 and production](information-panel-ar-960x600.jpg) | [R3 and production](information-panel-en-960x600.jpg) |

## F-1 · Navigation and tools

The owner resolved the R3/R5 width conflict in favor of a 182 px expanded navigation, a 56 px icon rail, and a 320 px default tool column. The existing 240–640 px slider, saved width and usable editor threshold remain in effect. The prior 240 px expanded scope measured 1,354 px of combined-state editor width at 1920 and 800 px at 1366. The new width yields 1,412 and 858 px. At 960, the icon rail and 578 px editor are unchanged. The six cases confirm these values in both languages and verify that the page does not scroll horizontally.

| Window | Nav / tools / editor (CSS px) | Arabic RTL | English LTR |
|---|---|---|---|
| 1920×1080 | 182 / 320 / 1412 | [R3 and production](navigation-ar-1920x1080.jpg) | [R3 and production](navigation-en-1920x1080.jpg) |
| 1366×768 | 182 / 320 / 858 | [R3 and production](navigation-ar-1366x768.jpg) | [R3 and production](navigation-en-1366x768.jpg) |
| 960×600 | 56 / 320 / 578 | [R3 and production](navigation-ar-960x600.jpg) | [R3 and production](navigation-en-960x600.jpg) |

At 1920×1080 without tools, content fills the 1738 px operational editor. The protected DF-03 assertions still require both 1680 px and 100% editor coverage. A 1680 px content cap reduced coverage to 96.7% and failed the coverage gate. The approved shell uses the available width while the exact pin decision remains with the owner.

The local geometry expectations reflect the approved shell widths. Docked editor width changes from 1354 to 1412 px at 1920 and from 800 to 858 px at 1366 in `toolColumn.spec.ts` and `calculator.spec.ts`. No-tools editor width in `toolColumn.spec.ts` moves from 1680 to 1738, 1126 to 1184 and 720 to 778 px. At 1366 the Journal description grows from 612 to 670 px in `fieldSizing.spec.ts` and `journalEditor.spec.ts`. The adaptation tests use a 182 px expanded navigation and exercise compact mode at 741 px. `e2e-geometry/known-gaps.json` retains its existing values.

At 960×600 the complete editor document is taller than the viewport and scrolls vertically. The journal QA checks keyboard focus, usable editable rows and the sticky Save bar while preserving zero page-level horizontal overflow. [Measurements](navigation-measurements.jsonl) · [Earlier R3 and production comparison](../ui-mod-wave3/README.md#t2--workspace-tool-column)

## F-4 · Cash voucher editor design reference

The bilingual draft follows the approved R5 shell and the shared workbook editor. It places kind, account, date, party, reference, status and total above Lines and History. Close, Save, Submit and Cancel remain outside the tab panels. Counter lines use the production column order and the list sits below the editor. History contains a discoverable Activity disclosure and the source event order. Amounts, dates and voucher numbers use direction isolation. The 960×600 version folds the navigation and keeps a horizontally scrollable Lines table when needed. The draft illustrates layout and keyboard tab behavior with sample data. The calculator in the reference illustrates tool placement. The production comparison uses the functional calculator. The production fixture uses its existing labels, validation, actions and Calculator component.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Reference and app](cash-voucher-ar-1920x1080.jpg) | [Reference and app](cash-voucher-en-1920x1080.jpg) |
| 1366×768 | [Reference and app](cash-voucher-ar-1366x768.jpg) | [Reference and app](cash-voucher-en-1366x768.jpg) |
| 960×600 | [Reference and app](cash-voucher-ar-960x600.jpg) | [Reference and app](cash-voucher-en-960x600.jpg) |

The six production workbook journeys cover the editor header, complete first line, and Save/Close with all workspace tools docked. The draft is submitted for design acceptance. [Bilingual reference](cash-voucher-reference.html) · [Owner direction D-613](../../../../OWNER-DIRECTIVE-RECORD-2026-12-13.md#f-4-d-613-odr-2026-12-13-f-4-cash-voucher-editor-reference-cv-ref)

## F-5 · Commercial quantity readability

The line preserves its existing compact layout for short values. Longer text expands the quantity cell to fit its digits, sign, padding and focus caret. In the card layout the expanded field spans the two content columns, with the amount and line action on the next row. In the table layout the table viewport owns any necessary horizontal scroll. Numeric text stays left to right with tabular digits, and the original parsed value and validation rules remain in use.

At 1366×768 with the Calculator docked, the short fixture `2.125` needed about 60 CSS px including padding, with 130 px available in Arabic and 118 px in English. The long signed fixture needed about 208.5 px and received 264 px in both languages. In the three approved viewports the test checks caret access at the end of the value, a fully visible sign and digits, and no page-level horizontal overflow. The signed fixture exercises editing and was never submitted. [AR/EN measurements](quantity-widths.json)

## F-6 · Display and report preferences

The RM-8f audit found that density selection and compact defaults were already implemented in Display Preferences under W1-S5/D-309. D-365 page sizes and their existing per-user server preference were also already implemented. The remaining work was preserving a person's display choice across sessions and remembering an appropriate report tab.

Text size, density and the last tab for the cheque and receivables read screens now persist per signed-in user on the current device. Reset removes the person's display choice, and sign-out exposes the default rather than the previous account's choice. Only validated report/tab identifiers are saved. An explicit cheque detail link opens in the Register context without overwriting the remembered tab. Document editors keep their explicit editor or History intent. The preference values remain on the device under the signed-out account’s profile key. Cross-device synchronization is blocked on the preference registry and a backend contract. See RM-8f-F6 in the remediation roadmap.

## F-1–F-6 review verification

| Finding | Evidence and state |
|---|---|
| M-1 | Own revision is acknowledged on the authorized mutation response. Inbox links focus History without loading Activity until the disclosure opens. First-open historical activity is reached through the deep link. A normal list visit has no server unread state for document history. |
| M-2 | Partial at short heights. Start/End measurements confirm access to the full final Information row. Short-height compaction is tracked as RM-5-F3. |
| M-3 | Revised bilingual cash voucher draft and six comparisons above. Design acceptance is pending. |
| M-4 and M-5 | R3/R5 conflicts and the F-5 exception are in the design specifications. The updated local expectations and the unresolved DF-03 pin decision are listed above. |
| M-6 and L-1 | Device-local profile settings remain available. The read views own the report-tab registry. Cross-device support is blocked at RM-8f-F6. |
| L-2 and L-3 | Quantity sizing uses named limits. The Journal and Cash Transfer Editor tabs indicate unsaved edits. The transfer fields stay mounted on first save. |
| L-4 | R3 and production are paired at each size and in each language. Reduced-height vertical scrolling and sticky action access are covered by journal QA. |

## Wave 3 review follow-ups

| Review item | Continuation |
|---|---|
| M1 · Information Panel cut with Calculator docked | Included in F-3. The full panel fits at 1920×1080. Short-height compaction remains tracked as RM-5-F3, with bounded keyboard scrolling available. |
| M2 · Cheque History columns extend past the detail pane at 1366 | Open. Compare fitting or reflow against the current keyboard-accessible rail. |
| M3 · Arabic notification preferences disclosure partly out of view at 960×600 | Open. Verify that focus and internal scrolling expose the whole disclosure. |
| Low · Party filter appearance | Open for design confirmation. The live filter is the shared SearchPicker. |
| Low · Ageing Total initially outside the scrollport with 18-digit amounts | Open. Compare full-amount visibility at first paint with the current rail. |
| Low · Raw transition actor identifiers | Open. Verify authorized display-name availability before changing the fallback. |
| Low · Latin party-name capitalization in Arabic ageing | Open. Verify the source name and display treatment. |
| DF-04 · Combined workspace tools at 960×600 | Continues as R4-1. |

[Claude’s Wave 3 review and follow-up assignment](https://github.com/salem2020s/hasm/issues/741#issuecomment-7671802577)

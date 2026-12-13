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

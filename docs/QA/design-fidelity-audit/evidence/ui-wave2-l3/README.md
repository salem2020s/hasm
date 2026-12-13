# UI Wave 2 slice 2 (L3-CLIP): Information Panel cut at the tool-bay divider

Browser (mock API, Chromium 1243 via the QA_CHROMIUM_PATH shim, Linux fonts) evidence only; no native Windows/Tauri evidence. Base origin/main 5e416322.

## Root cause (measured, `L3M` lines of the new toolColumn assertions, tools + calculator in the bay)
The Panel width row is NOT overlaying the content: it sits in the column header and the tab section starts at/below the header bottom in every case (top >= hdrBottom, 12/12).
The cut is the tab section's approved cap (`.workspace-tabsection`, max 28vh, RG-4 of R3, asserted by toolColumn.spec.ts at 960x600): content taller than the cap scrolls inside it and the first view ends mid-line.
| screen locale size | scrollHeight | clientHeight | result at rest |
|---|---|---|---|
| journal EN 1920x1080 | 374 | 326 | last 48 px cut (room is free below the calculator) |
| journal EN 1366x768 | 374 | 199 | "Currency" row cut |
| journal EN 960x600 | 301 | 128 | cut |
| journal AR 1366x768 | 394 | 195 | cut |
| chart EN 960x600 | 156 | 128 | "information." cut |
| chart AR 960x600 | 138 | 128 | cut |
| chart 1920/1366 EN+AR | 154-172 | = | fits |
Scrolled to the end the last line is fully inside the section in all 12 states (nothing is overlaid); the section is `tabindex=0`, role region, named "Workspace tools" / AR name.

## Change (no geometry change)
`apps/web/src/app.css`: scroll-shadow cue on `.workspace-tabsection` (tokens only, 4 gradient layers, `local` layers hide them at the scroll ends) so the cut edge reads as scrolling. Section height, tool column, bay and calculator positions are unchanged (toolColumn, journalCombined, workspace specs and geometry suite pass unchanged).

## Not solved (needs a design choice, reported, not decided)
Removing the half-cut line itself requires either raising/removing the 28vh cap (R3 RG-4; at 1920x1080 free room exists below the calculator, at 1366x768 and 960x600 it does not and the calculator would move) or compacting the calculator further. That is a trade-off against an approved, tested cap, not a clipping bug of the Panel width row.

## Checklist
- [x] Panel width row never overlays content (assertion, 12 states)
- [x] Scroll region keyboard reachable and named (assertion)
- [x] Last line reachable fully by scrolling (assertion)
- [x] Scroll-edge cue present when content is cut (assertion)
- [x] Other geometry unchanged: toolColumn, journalCombined, workspace qa specs 53 passed; geometry suite 24 passed
- [ ] Cut line eliminated at rest: open (see above)

Images `<screen>-<locale>-<size>-before-after.jpg`: left = main, right = this branch, column crop, combined state.

# UI-SCROLL-551 shared workspace table integration

Base `83eb926be8da2d56cf908281754d2cf468ec729f`. [Issue #551](https://github.com/salem2020s/hasm/issues/551) records the owner requirement and reservation. This slice connects the approved rail from PR #574 to the shared sticky-header table in WorkspaceFrame, used by commercial and stock screens.

- [Arabic RTL](ar-960x600.png) and [English LTR](en-960x600.png) show the Chromium result with the calculator, Learning Mode, Information Panel and status footer enabled.
- The populated commercial table uses 50 synthetic records. At 960×600 the measured horizontal ranges were 1,089 CSS pixels in Arabic and 1,203 in English.
- Both browser journeys passed. They verify the rail stays above the footer while internal rows are at the top, both horizontal endpoints are reachable by keyboard and pointer, vertical scrolling reaches the final row, and enlarging the viewport removes unnecessary horizontal scrolling and returns focus to the table.

The live browser run covers the commercial table. Stock consumers inherit the shared integration. Other overflow wrappers, Firefox's native scrollbar fallback and Windows/Tauri need separate verification.

# RM-8h floating calculator acceptance

Browser-tested source base `5e24cb275d83b90ba512fe446663b552d0a30517`. The branch also includes the subsequent documentation-only main merge at `54ff5594708087675e892d883337ed7aa8e34603`. Owner calculator enhancement, December 7, 2026. [Coordination](https://github.com/salem2020s/hasm/issues/559#issuecomment-7482425289).

| Desktop viewport | Arabic RTL | English LTR |
| --- | --- | --- |
| 2560×1440 | [Current](ar-2560x1440.png) | [Current](en-2560x1440.png) |
| 1920×1080 | [Before and after](ar-1920x1080.png) | [Before and after](en-1920x1080.png) |
| 1366×768 | [Before and after](ar-1366x768.png) | [Before and after](en-1366x768.png) |
| 960×600 | [Before and after](ar-960x600.png) | [Before and after](en-960x600.png) |

[Rendered measurements](measurements.json) use a synthetic journal and Chromium 156 on Linux. At 960×600 the editor remained 720 CSS px wide in both languages before opening, while floating and while minimized. Its measured content height also stayed unchanged. The window measured 352×400 CSS px by default, 388×442 after the recorded resize sequence and 288×34 minimized. The four viewport runs verify the open and minimized dimensions relative to the available workspace. Below the desktop breakpoint the existing phone drawer takes over.

Use the title grip to move the overlay with a pointer or the arrow keys. Drag an edge or corner to resize, or focus the resize button and use the arrow keys. Shift increases the keyboard step. The reset button restores default position and size. The floating window can overlap the document, so move it or minimize it to reveal a covered field. The usable size is bounded by the workspace and follows the browser text size. The calculator body can scroll at constrained heights and when history expands. The title controls remain reachable.

Side and bottom docking use the same calculation state as floating. Device-local preferences remember placement, position, dimensions, and minimized state. Viewport clamps preserve the saved geometry so it can be restored when space returns. Calculation and history remain in session memory. The existing decimal engine and opted-in insertion path are unchanged.

DF-02 still pins Float as unavailable at 960×600. The protected assertion and integrity hash require separately recorded owner authorization. RM-8g remains tracked with #599 because it shares workspace-footer layout with other work. Native Windows/Tauri verification remains pending.

All 18 focused browser journeys and 50 calculator unit tests passed. The touch cases used Chromium touch input and ran scoped axe scans in both languages. Strict typecheck, localization QA and all 13 integrity checks passed. The protected geometry run passed 16 of 24 cases. Each of the eight 960×600 failures was the unchanged DF-02 availability pin.

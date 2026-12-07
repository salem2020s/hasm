# RM-8h floating calculator acceptance

Review base `47370c728a4a84c3a44b00fca7ad8c5fbec88a60`. [Owner decision D-477](https://github.com/salem2020s/hasm/blob/47370c728a4a84c3a44b00fca7ad8c5fbec88a60/docs/DECISIONS.md) and [coordination](https://github.com/salem2020s/hasm/issues/559#issuecomment-7482425289).

| Desktop viewport | Arabic RTL | English LTR |
| --- | --- | --- |
| 2560×1440 | [Current](ar-2560x1440.png) | [Current](en-2560x1440.png) |
| 1920×1080 | [Before and after](ar-1920x1080.png) | [Before and after](en-1920x1080.png) |
| 1366×768 | [Before and after](ar-1366x768.png) | [Before and after](en-1366x768.png) |
| 960×600 | [Before and after](ar-960x600.png) | [Before and after](en-960x600.png) |

[Rendered measurements](measurements.json) use a synthetic journal and Chromium 156 on Linux. At 960×600 the editor remained 720 CSS px wide in both languages before opening, while floating and while minimized. Its measured content height also stayed unchanged. The window measured 352×400 CSS px by default, 388×442 after the recorded resize sequence and 288×34 minimized. The four viewport runs verify the open and minimized dimensions relative to the available workspace. Below the desktop breakpoint the existing phone drawer takes over.

Use the title grip to move the overlay with a pointer or the arrow keys. Drag an edge or corner to resize, or focus the resize button and use the arrow keys. Shift increases the keyboard step. The reset button restores default position and size. The default searches for a clear location without moving the editor, or chooses the sampled position covering the least field area. It is clear at 1920×1080 and 2560×1440 in both languages on the journal fixture. At 960×600 the measured intersected area fell by about 39% in RTL and 42% in LTR. Users can move or minimize the floating window to reveal any covered field. The usable size is bounded by the workspace and follows the browser text size. The calculator body can scroll at constrained heights and when history expands. The title controls remain reachable.

Side and bottom docking use the same calculation state as floating. Device-local preferences remember placement, position, dimensions, and minimized state. Viewport clamps preserve the saved geometry so it can be restored when space returns. Calculation and history remain in session memory. The existing decimal engine and opted-in insertion path are unchanged.

The authorized final DF-02 commit asserts Float availability at 960×600 when the measured minimum fits. The historical gap identifier remains stable for the frozen check. DF-04, DF-05 and the 24-case execution count come from current main. RM-8g and native Windows/Tauri remain open.

The default location samples candidate space beside actual controls. At restored sizes some field overlap remains when the viewport has no completely clear position for the expanded window. Save stays reachable on the representative journal. This residual holds the design gate open for independent review. The 63 focused calculator cases include five new declarations for minimum-fit recovery, RTL edge resizing, minimized Escape focus, release of the side bay and a field-adjacent default.

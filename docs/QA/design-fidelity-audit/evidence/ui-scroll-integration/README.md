# UI-SCROLL-551 shared workspace table integration

[Issue #551](https://github.com/salem2020s/hasm/issues/551) records the owner requirement. This slice connects the rail from PR #574 to sticky-header tables within WorkspaceFrame. Review revision based on main `5e24cb275d83b90ba512fe446663b552d0a30517`.

| Viewport | Commercial | Stock Documents |
| --- | --- | --- |
| 1920×1080 | [Arabic](screenshots/commercial-ar-1920x1080.png) · [English](screenshots/commercial-en-1920x1080.png) | [Arabic](screenshots/stock-ar-1920x1080.png) · [English](screenshots/stock-en-1920x1080.png) |
| 1366×768 | [Arabic](screenshots/commercial-ar-1366x768.png) · [English](screenshots/commercial-en-1366x768.png) | [Arabic](screenshots/stock-ar-1366x768.png) · [English](screenshots/stock-en-1366x768.png) |
| 960×600 | [Arabic](screenshots/commercial-ar-960x600.png) · [English](screenshots/commercial-en-960x600.png) | [Arabic](screenshots/stock-ar-960x600.png) · [English](screenshots/stock-en-960x600.png) |

Chromium 156.0.8078.79 on Debian Linux, device scale factor 1, with Playwright's scrollbar-hiding launch option disabled. The application font stack resolves against the installed fonts, including Noto Sans Arabic. Browser and font differences change the measured ranges. Each screen contains 50 synthetic records and captures the calculator, Learning Mode, Information Panel and status footer enabled. The captures show one horizontal rail and the table's vertical scrollbar. The original captures hid native scrollbar visuals. Enabling them during review exposed a duplicate horizontal bar, which the revised CSS removes while keeping the vertical thumb visible.

All 12 journeys passed. They verify that the rail is above the status footer while internal rows are at the top, both horizontal endpoints are reachable by keyboard, the pointer can scroll horizontally, vertical scrolling reaches the final row, and after resizing to 2560×1440 the rail remains visible and focused if the table still overflows. If the measured range is zero, the rail disappears and focus returns to the table. All twelve local samples fit at 2560×1440; the independent Chromium 158 run of the prior test measured overflow in five cases. The translated rail has a distinct accessible name. The one-pixel comparison allowance covers fractional Chromium RTL rounding at the endpoint.

[Measured scroll ranges](measurements.json) are in CSS pixels. At 960×600 the commercial ranges are 1,120 Arabic and 1,234 English. Stock ranges are 1,273 Arabic and 1,321 English. The rail is 19 pixels high in all captures.

Run the focused checks with `npm run qa:screens -- workspaceScroll.spec.ts`. This spec is currently outside the hosted workflows.

Firefox keeps its native table scrollbar. Firefox, screen reader and native Windows/Tauri verification remain open, as do screens using bespoke overflow wrappers.

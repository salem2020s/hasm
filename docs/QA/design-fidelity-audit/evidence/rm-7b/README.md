# RM-7b party and inventory field sizing

[Issue #558](https://github.com/salem2020s/hasm/issues/558), D-447, REQ-FIELD-1 and G6. Base `5e24cb275d83b90ba512fe446663b552d0a30517`. The nine reserved party and inventory pages use the existing semantic Field sizes. Two Negative Stock checkboxes deliberately retain intrinsic width.

[Measurements](measurements.json) and [960×600 captures](screenshots/) cover Parties, Inventory Units and Stock Balances. All 18 synthetic Chromium cases passed in Arabic RTL and English LTR at 1920×1080, 1366×768 and 960×600. Tests check the approved role width, containment and absence of page-level horizontal overflow.

At 1366×768, the original grid constrained long Inventory Unit and Stock Balance fields to 253 CSS px against a 256 px role minimum. The existing wrapping field row now gives the measured name, search and warehouse fields 368 px. At 960×600 those fields wrap at the 256 px minimum. Dates and single-digit precision stay compact. No accounting or data behavior changes.

Before merge, add representative browser geometry for Party Roles, Party Approvals, Negative Stock, Negative Exception Panel, Stock Adjustment Panel and Inventory Accounting. This draft shows measurements for the three sampled screens only. Native Windows/Tauri, real-backend and combined-tool checks remain open.

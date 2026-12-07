# RM-7b party and inventory field sizing

[Issue #558](https://github.com/salem2020s/hasm/issues/558), D-447, REQ-FIELD-1 and G6. Base `806f7753e651c212ae41e448472e12a817f86c12`. All nine reserved party and inventory pages use the existing semantic Field sizes. The source guard identifies the two intrinsic-width Negative Stock checkboxes by stable ID and verifies their checkbox type. A mutation test proves that removing the representative code size fails the guard.

[Measurements](measurements.json) cover representative fields on all nine surfaces in Arabic RTL and English LTR at 1920×1080, 1366×768 and 960×600. [960×600 captures](screenshots/) show each surface in both languages. These synthetic Chromium journeys assert the role range, containment and absence of page-level horizontal overflow.

At 1366×768 the original grid constrained long Inventory Unit and Stock Balance fields to 253 CSS px against a 256 px role minimum. The existing wrapping field row now gives the measured name, search and warehouse fields 368 px. At 960×600 those roles wrap at 256 px. Inventory Accounting now also uses the wrapping role row and the Stock Balance ledger picker uses Field. Dates and single-digit precision stay compact. The decimal-places label wraps at the narrowest sampled size.

Native Windows/Tauri, real-backend and combined-tool checks remain open.

# RM-7a accounting master field sizes

[Issue #558](https://github.com/salem2020s/hasm/issues/558) tracks adoption of the approved semantic field-sizing roles. All eleven reserved accounting-master pages use the shared Field component. Review revision based on main `ea7c65b38e0c96babda0906f0af06c531614dba4`.

- [First six pages](measurements.json) records the Cash Accounts, Cost Centers, Cost Center Policies, Exchange Rates, Branches and Warehouses picker measurements. All 48 initial journeys passed.
- [Five additional forms](remaining-forms.json) records the Chart of Accounts editor, Cash Transfer editor, Currencies, Fiscal Years and Numbering. All 30 journeys passed in Arabic RTL and English LTR at 1920×1080, 1366×768 and 960×600. [Screenshots at 960×600](review-forms/) show all five in both languages.
- The additional spec asserts each sampled field has a semantic role, its width fits the approved CSS-pixel range and the page has no horizontal overflow. At 1366×768 the original Cash Transfer grid constrained both selectors to 253 pixels. The shared wrapping field layout now gives each 368 pixels in both languages, with 256 pixels per selector at 960×600. All eight existing Cash Transfer picker journeys passed after the change.
- The 11-page source guard accepts different prop ordering, checks size values, and flags raw editable controls inside literal field wrappers. Checkboxes, radio buttons and hidden controls retain their existing sizing.

The exact DF-05 Chart of Accounts protected scope is authorized in merged PR #605 (OWNER-2026-12-07-DF04-DF05-PINS). The earlier two 1920×1080 list cases measured zero unroled fields against the historical pin of four. The separate final protected commit changes the account pin to zero, adds the positive four-roled-field assertion and preserves the commercial case and all unrelated integrity checks. Fresh exact-head CI and independent review, followed by the owner label, remain required; no fresh browser run is claimed here.

This browser evidence uses a synthetic API with tools off. Combined-tool and native or real-backend acceptance remain open.

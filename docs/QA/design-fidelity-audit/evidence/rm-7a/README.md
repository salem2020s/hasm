# RM-7a accounting master field sizes

Base `83eb926be8da2d56cf908281754d2cf468ec729f`. [Issue #558](https://github.com/salem2020s/hasm/issues/558) tracks adoption of the approved semantic field-sizing roles. All eleven reserved accounting-master pages declare roles using the shared Field component. Codes, dates and numeric values stay compact, reference selectors have room for labels, and notes can expand.

The focused Vitest guard passed all 11 page checks. The browser picker suites passed all 48 synthetic Chromium journeys across six pages in Arabic RTL and English LTR at 1920×1080, 1366×768, 960×600 and 390×844. The accompanying screenshots show the Cash Accounts branch picker and the Exchange Rates rounding account picker, with CSS-pixel readings in [measurements.json](measurements.json). Browser evidence for the other five pages and native or real-backend acceptance remains open.

The protected DF-05 Chart of Accounts geometry count requires independent review. This PR changes no protected files.

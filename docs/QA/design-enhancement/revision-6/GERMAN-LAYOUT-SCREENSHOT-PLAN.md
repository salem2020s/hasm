# German hyphenation and width: screenshot plan (plan only; no German screenshot exists)

Status: NOT STARTED. German is unbundled (`bundled: false`), so no German screen can be shown by the product today and no German screenshot has been taken or opened. Nothing in this file claims otherwise. Source of the requirement: PR 503 reviewer L-1 (German navigation labels break mid-word at 960x600), D-426 (inert `:root:lang(de)` rule in `tokens.css`).

## What must be shown before `de` may be bundled (see `BUNDLING-SLICE-PLAN.md` gate 5)
1. Locales and sizes: EN LTR, AR RTL and DE LTR at 1920x1080, 1366x768 and 960x600 (and 390 px phone where the spec requires), same screens and states in all three languages.
2. Screens: shell with the navigation open and collapsed, the top bar and its menus, the login screen, the User Preferences dialog, the journal list and editor header, one master form per adopted family (inventory, taxes, pricing), one report table with long German column headers, one dialog with long German buttons (Abbrechen, Bestätigen).
3. Assertions per screenshot run (measured, then the image opened and read): no mid-word break outside the dictionary hyphenation points, no clipped label or button text (canvas text-fit as in the 513 and 519 specs), no collapsed column, no page-level horizontal scroll, scrolling regions keyboard reachable, `html[lang=de]` and `dir=ltr`, text-size preference still applies.
4. Hyphenation: `hyphens: auto` needs the language dictionary of the engine (Chromium, WebView2 on Windows); the check is run in the Tauri/WebView2 client and in Chrome, because dictionary availability differs by engine and OS. Where hyphenation is unavailable the fallback is a minimum field width from shared tokens, never `word-break: break-all`.
5. Evidence handling: screenshots are written to `qa-artifacts` (not committed as baselines) and the PR body names exactly the files that were opened and inspected; a screenshot that was not opened is not listed.

## How it can be produced without bundling (proposal)
- A QA-only build flag (test build, never shipped) registers the pilot catalog as a bundled `de` for the QA run, so the existing `e2e-qa` pattern can capture DE. The pilot catalog has about 77 keys, so most text falls back to English; long German words appear only where the pilot has them. A genuine layout check needs the full German catalog, so this proves the mechanism only; real evidence waits for the bundling slice.
- Add German-length stress strings in the QA run only (for example the longest workbook terms: Summen- und Saldenliste, Gewinn- und Verlustrechnung, Importverwaltung) to exercise hyphenation and widths.

## Owner or reviewer items
- Which engines and Windows versions count as the acceptance baseline for hyphenation.
- Whether a minimum-width fallback is acceptable where the engine has no German dictionary.

# UI-REC-1 evidence

- `reference/` contains the Revision 3 combined journal reference at three sizes in both languages.
- `production/` contains the corresponding production Web journal captures and the chart and dialog captures.
- `side-by-side/` places the Revision 3 journal and production journal next to one another. The middle column is the Revision 5 **list view** for shell and tool placement context only. It is not a matched journal editor comparison or G1 evidence for the editor.
- `measurements/` contains 72 geometry cases (four routes × three tool states × three sizes × two locales), the 62-row chart measurements and check logs.
- `probes/` preserves the supplementary browser scripts and the exact chart fixture. `desktop-resize.spec.ts` seeds `MockApi.seedManyAccounts(60)` and captures the chart with the calculator, Learning Mode and Information Panel. It checks the reference production Web bundle with synthetic API responses. The expected layout is evidence, not a new CI baseline.

To reproduce the probes, copy the files in `probes/` to a scratch directory beside a sibling `repo/` checkout of the tested main SHA. Use the repository Playwright installation and serve the unmodified QA build on loopback port 4173 with the repository's synthetic-API QA configuration. The scratch config uses the local Chromium executable. Run each spec independently. The 800×500 case is browser stress outside the supported Windows desktop minimum.

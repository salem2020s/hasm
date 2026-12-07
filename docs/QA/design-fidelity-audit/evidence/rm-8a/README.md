# RM-8a restored document editor baseline

[Issue #559](https://github.com/salem2020s/hasm/issues/559), R4 tracker remaining item 3 and R4-F11. Production web bundle at `5e24cb275d83b90ba512fe446663b552d0a30517`, Chromium 156 on Linux, synthetic document records.

[Measurements](measurements.json) contain 24 samples at 960×600 before focusing a line, across four editors and both locales. S0 has no tools, S1 has the calculator, and S2 has the calculator and both side-panel tabs. All samples were taken at page scroll zero. Eight existing keyboard and sticky-action journeys still passed. All 24 first-paint samples miss the complete-row requirement.

| Editor | First row bottom in S2, AR / EN (CSS px) | Action bar top in S2, AR / EN (CSS px) | Rendered gap |
| --- | --- | --- | --- |
| Commercial | 861 / 868 | 545 / 545 | Header and surrounding controls push the first line below Save. |
| Stock Documents | 722 / 741 | 545 / 545 | The first row extends under Save or starts below it. |
| Stocktake | 723 / 682 | 545 / 545 | The first row starts below Save. |
| Cash Voucher | 1227 / 1196 | 745 / 709 | The editor opens below its list. Its header starts below the window before scrolling. |

[Combined-state captures](screenshots/) show the first paint. The existing Cash Voucher test also scrolls the header into view and verifies focus reveals the line control. That behavior remains useful even though the stricter first-paint target is open.

Each editor needs a focused layout change. Begin with Stocktake or Stock Documents, which have a smaller first-paint gap than Commercial. Cash Voucher also needs a deliberate editor-opening layout decision because it shares a page with the list. The [roadmap](../../REMEDIATION-ROADMAP.md) tracks the separate D-446 bottom-dock band as RM-8g. This PR changes only browser measurement and tracking. Native Windows/Tauri and real-backend verification remain open.


The baseline is observational. The metrics can reproduce the layout gap while existing functional assertions still gate keyboard and sticky actions. Repeat the 960×600 selection with `npm run qa:screens -- workbookCommercial.spec.ts workbookStock.spec.ts workbookStocktake.spec.ts workbookCash.spec.ts -g '960x600.*all three tools'` and retain the JSON from the console lines prefixed `RM8A`. Repeated runs can move some Arabic row bottoms by about 19 CSS px. The observed margins are large enough that this variation did not change the acceptance verdict.

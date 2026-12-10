# RM-7c-8 evidence: cash movement result table at 960x600

Problem (measured on main): wrapper 654 px, table scrollWidth 855 (AR) / 958 (EN); Debit, Credit and Running balance clipped, no cue.
Fix: `CashMovementReport.tsx` column order Date, Number, Debit, Credit, Running balance, Source, Description; footer label spans 2, trailing cell spans 2. No CSS, no shared component, no catalog change; the 12rem description minimum (PR 495 M2) is untouched, so descriptions never break mid-word.
Result at 960x600: amounts fit (EN needs about 620 px, AR about 568 px of the 654 px wrapper); Source and Description scroll inside the wrapper, which is a keyboard-focusable named region (tabindex 0, role region, aria-label); the partially visible Source column is the cue. 1366x768 and 1920x1080: the whole table fits, no scrolling.
Files: `pr-head/` and `main/`, `<locale>-<viewport>-<state>.png`, states filters and cashbox-result (browser mock, `e2e-qa/cashMovement.spec.ts`).
Opened and inspected: head en-960x600, ar-960x600, en-1366x768, ar-1366x768, ar-1920x1080 (result); main ar-960x600 (result, shows Credit and Running balance hidden). Others NOT individually opened.
Tests: jsdom order test (AR+EN), Playwright assertion that the three amount cells are inside the wrapper at widths of 960 and above (a 390 px phone scrolls by design).
Not shared-component change, so no other consumer is affected. Layers: browser mock and jsdom only; real backend and native Windows/Tauri NOT VERIFIED.

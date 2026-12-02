# Visual / UX / localization finding format

One file per audit run: `docs/QA/findings/<yyyymmdd>-<agent>.md`. Every finding below is MANDATORY in full; an incomplete finding is returned unread.

**Run header:** tested commit SHA (full 40 characters of `git rev-parse HEAD` of the code under test), agent and model, date, command used (`npm run qa:screens`), environment (OS, Node, Chromium version), and the statement "screenshots were opened and visually inspected" (with the number inspected). Reports based on HTML, CSS or DOM reading alone are rejected: every claim cites a screenshot you looked at.

## Finding entry
```
### F-<nnn> <short title>
- Commit SHA: <40 hex>
- Severity: Critical | High | Medium | Low   (Critical: wrong or unusable screen, wrong financial wording that could mislead, brand error on a primary screen; High: broken layout/RTL, clipped or unreadable content; Medium: inconsistent component/spacing/typography; Low: polish)
- Category: arabic-spelling | accounting-terminology | rtl-alignment | typography | spacing | clipping-overflow | component-inconsistency | branding | navigation | state (empty/loading/error) | accessibility | other
- Screen: <screen name as in manifest.json>
- Language: ar (RTL) | en (LTR)
- Viewport: 1920x1080 | 1366x768
- State: the state name used in manifest.json (default | error | dialog | validation | empty | loading | long-text-many-rows | with-data | menu-open | step-1)
- Screenshot: <path under qa-artifacts/, referenced by its qa-artifacts path and manifest entry (screenshots are not committed; the lead regenerates them at the stated commit SHA)>
- Reproduction steps: <numbered steps from a clean `npm run qa:screens` run, or the exact spec/state name>
- Observation: <what you SEE in the screenshot>
- Expected: <wording from docs/QA/GLOSSARY.md (shipped wording awaiting owner confirmation, unless the term is marked approved from the SRS), the PHASE-UI-1 rule, or the consistent component>
- Recommended correction: <specific change; never "redesign">
- Confidence: high | medium | low (and why if not high)
```

## Mandatory checks on every screen and locale
Arabic spelling; accounting/inventory terminology against the glossary; RTL alignment and icon mirroring; typography (font, size, weight, line height, mixed Arabic/Latin and numerals); spacing and alignment; clipping, truncation and overflow; inconsistent components (buttons, inputs, tables, dialogs, tabs); product name must be «حسم» in Arabic and HASM in English (any other form is a branding finding).

## Limits of this review layer
Mock-based Visual QA is the INITIAL review layer. It does not replace real-backend end-to-end tests (`npm run e2e:fullstack`) or testing of the Windows desktop application. State in the report which layer you reviewed; do not claim backend behaviour or Windows behaviour from it.

## Baselines
No visual baseline is approved without independent visual inspection: the reviewer opens the images, records approval (reviewer, model, commit SHA, date) in the review record, and only then may the reference screenshots be added through a reviewed PR. Findings reports never approve baselines themselves.

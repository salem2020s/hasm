# Owner decision package: Audit 001 product items F-120, F-122 and O-5 (2026-12-03)

Requested by the owner (2026-12-03). Each item: issue, options, recommendation, functional/accounting implications, proposed default. The default applies automatically as a reversible, presentation-only choice if the owner does not answer; none touches accounting rules, posting, permissions or data. F-109 (walkthrough popover covering rows) is NOT in this package: the owner delegated it and the lead resolves it under the approved design principles (anchor the card to its target, keep row actions visible; slice tracked in the roadmap).

## F-120: Home (dashboard) emphasises routine work
**Issue.** On the Home screen at 1366x768 the Quick access block shows three configuration links and an empty cell, and Sales and Inventory placeholders labelled "Not available yet" fill the lower area, so first-time and daily users see little of what they can actually do (evidence: `en/1366x768/dashboard--default.png`, docs/QA/AUDIT-001-RECONCILIATION.md).
**Options.**
- A. Keep as is (no work).
- B. Permission-filtered shortcuts (only actions the user may perform, ordered by usage frequency per user from the existing recents/favorites), setup guidance shown only while company setup is incomplete, unavailable modules collapsed into one quiet "coming later" line instead of cards.
- C. Role-based widget dashboard using the W2-S6 widget framework (per-role layouts, low-stock widget, KPIs).
**Recommendation: B now, C later** (C needs content decisions per role and the stock-allocation contract D-257 for the low-stock widget, which is not built).
**Implications.** Functional: Home only; shortcuts come from the existing permission checks (no new permission, no new endpoint beyond reading existing favorites/recents). Accounting: none (no figures shown; no KPI introduced). Risk: a shortcut must never imply access: it is derived from `can()` and the server still enforces. Dependencies: slice 8 (adoption) and the shared Card/Tabs components.
**Proposed default: B**, reversible by one component revert; implemented as a bounded UI slice with the normal reviews.

## F-122: Shell labels, menus and English capitalisation
**Issue.** English labels in the header, View menu and shell mix Title Case and sentence case; `docs/QA/GLOSSARY.md` defines no case convention (it says case is a separate backlog item F-030). Arabic is unaffected.
**Options.**
- A. Sentence case everywhere (e.g. "Company settings", "View", "Learning preferences"); proper nouns, product name and acronyms keep their case.
- B. Title Case for menus and navigation, sentence case for field labels, buttons and messages.
- C. Leave mixed.
**Recommendation: A** (one rule, no exceptions to remember, matches the existing field-label majority and current accessibility/readability guidance, and the package's English prototype labels).
**Implications.** Functional: text only; no keys renamed (case changes are value changes in the English catalog); tests that assert English text change in the same PR (never weakened). Accounting: none; accounting term spelling (Debit, Credit, Trial balance) follows the same rule but keeps glossary terms. Dependencies: glossary entry plus a warning-only rule in `tools/verify/check-qa.js` (protected file: a change needs the owner's recorded instruction; until then the rule is a documented convention enforced by review).
**Proposed default: A**, applied incrementally when each screen is next revised (not a bulk rewrite), glossary entry added by the lead.

## O-5: Year-end-close captions follow the journal wording?
**Issue.** Slice 1b changed journal-entry Arabic to «البيان» and «سطور القيد». Three year-end-close (`fyc.*`) captions still say «البنود»: `fyc.lines_total` «عدد البنود: {n}», `fyc.closing_lines` «بنود قيد الإقفال», `fyc.opening_lines` «بنود قيد الأرصدة الافتتاحية». They describe the lines of the closing and opening journal entries the close generates.
**Options.**
- A. Change to «عدد السطور: {n}», «سطور قيد الإقفال», «سطور قيد الأرصدة الافتتاحية» so every journal-entry line reads «سطور القيد» across the product.
- B. Keep «البنود» in the close screens.
**Recommendation: A**: they are journal-entry lines by definition (the close posts journal entries), so one term avoids a user thinking they are different objects.
**Implications.** Functional: three catalog values; no keys, no logic. Accounting: wording only; no figure, rule or posting changes. Process: any Arabic financial wording change requires an independent Arabic financial-wording review (model-based review recorded; human sign-off remains in docs/VERIFICATION-BACKLOG.md V-5/V-6). Dependencies: none.
**Proposed default: A**, implemented as a tiny wording PR with the independent review; not shipped as human-reviewed until V-5/V-6 close.

## What the owner may reply
"Accept all defaults" is enough. A different choice per item replaces the default; the lead then adjusts the slice. No other decision is waiting on this package.

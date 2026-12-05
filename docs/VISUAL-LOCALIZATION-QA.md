# Visual QA and Localization QA (permanent policy, owner directive 2026-12-01)

Passing functional tests and CI does not prove professional UI quality. Manual Windows testing found inconsistent layouts, poorly designed screens and spelling errors (for example «هسم» instead of «حسم»). This policy adds visual and language gates to every UI change. It adds to, and never weakens, the functional, accounting, security and database gates.

## 1. One design system
* The approved UI-1 system (`packages/ui`, `docs/PHASE-UI-1.md`) is the only component system for Web and Tauri. No competing components, no per-screen CSS look-alikes.
* **Design-system audit (task DS-A1):** inventory typography, colours, spacing, buttons, forms, tables, dialogs, icons, navigation and responsive behaviour as actually used by `apps/web`; list every deviation (hard-coded colours or sizes, local re-implementations of shared components, inconsistent spacing); consolidate into `packages/ui` tokens/components. Output: `docs/QA/DESIGN-SYSTEM-AUDIT.md`. No wholesale redesign before the standard is agreed in that document.

## 2. Visual QA, for every new or modified UI screen
1. Run the real application (Web build against the real backend where the screen needs it; Tauri uses the same bundle).
2. Capture Playwright screenshots at 1920x1080 and 1366x768 (the external-review environment), and at the narrow breakpoint and 960x600 (the Tauri minimum) for screens with responsive behaviour, in **Arabic RTL and English LTR**.
3. **Look at the screenshots** (open the image; reading source or DOM is not enough). Check alignment, spacing, typography, clipping, overflow, truncation, icon mirroring in RTL, responsive behaviour, component consistency.
4. Cover the relevant states: empty, loading, validation error, server error, dialog open, long text, many rows.
5. Synthetic data only. Never real company data in a screenshot.
6. Fix every visual defect before the task is marked complete. The PR description lists the screens and states checked and links the screenshots (stored under `docs/QA/screenshots/<pr-or-slice>/` only when small; otherwise as CI artifacts).
7. **Visual regression tests** use reference screenshots that were independently reviewed (the reviewer opens them and records approval in the review record). A reference image changes only through a reviewed PR. Introduction is incremental: first the shell, the shared components gallery, and the screens already touched.

## 3. Language QA
* **Glossary** `docs/QA/GLOSSARY.md` (+ machine-readable `src/frontend/apps/web/src/qa/glossary.ts` when built): one Arabic and English term for every accounting and inventory concept (SRS-sourced terms are approved; shipped catalog wording stays 'awaiting owner confirmation' until the owner confirms it), with forbidden variants. Terms come from the approved SRS; a missing or disputed term is an owner question, never invented.
* **Official name:** «حسم» in Arabic, «HASM» in English, everywhere (UI, window titles, installer, errors, docs). Enforced by `apps/web/src/branding.test.ts` and `src/qa/brandRules.ts` (known misspellings; every new mistake found adds a rule and is never removed).
* Automated checks (beyond key parity): known branding/spelling mistakes (done), glossary forbidden variants, untranslated strings (Arabic value equal to English value or Latin letters in Arabic UI text outside an allow-list), mixed-language UI strings, English text in Arabic catalogs and the reverse, digit/punctuation conventions.
* Human review: new or changed Arabic text is reviewed by a reviewer reading the Arabic itself; findings are recorded.

## 4. Existing UI audit and backlog (task UI-A1)
Systematic audit of every existing screen (visual and linguistic) with synthetic data. Output: `docs/QA/UI-AUDIT-BACKLOG.md`: per finding the screen, locale, screenshot, severity (Critical/High/Medium/Low), proposed correction and owner-visible effect; prioritised. Remediation follows the agreed standard (section 1) in small reviewed slices; no automatic redesign of the whole application.

## 5. Gates
* Frontend PR review checklist (reviewer records each item): screenshots inspected in both locales; states covered; shared components only; glossary terms; brand rule tests pass; no hard-coded visual values outside tokens.
* A UI task is not complete until the visual and language checks are done and recorded. They are never deferred to the final milestone (this replaces the earlier "routine manual visual review may wait" allowance for NEW and MODIFIED screens; the existing-screen audit above covers the backlog).
* Proposed amendment of `CLAUDE.md` (protected file: needs the owner's explicit merge instruction): add to the Mandatory Shared Web/Desktop section one line referencing this document and the checklist above.

## 6. Design fidelity evidence gates (owner directive 2026-12-05, D-445; binding; adds to every gate above)
* The approved designs (Codex Revision 3, 4 and applicable 5) are binding requirements. Every applicable UI PR carries the evidence defined in `docs/DESIGN-FIDELITY-DOD.md`: requirement traceability checklist, approved reference image and actual production screenshot side by side per screen, locale (AR RTL, EN LTR), viewport (1920x1080, 1366x768, 960x600) and relevant workspace-tool state (navigation, calculator, Learning Mode, Information Panel), with measured values for gates G1 to G8 and the evidence layers (source, browser mock, real backend, native) kept separate.
* Reviewer rule: the independent reviewer MUST personally open the approved reference images and the production screenshots and compare them with the approved requirements. Reading the implementer's description, a generated report or the CI result does not satisfy this. A documented deviation is not an accepted deviation; a material difference is "request changes". A review that did not inspect the references is recorded as functional-only and the design gate stays open (`docs/review-records/TEMPLATE.md`, Design fidelity section).
* Screenshots that exist but were not opened and compared are not evidence. Baselines for visual regression are never created or updated merely to make a failing test pass.

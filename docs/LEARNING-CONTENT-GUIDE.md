# Learning Mode content guide (W3, D-285)

Contextual assistance content lives in `src/frontend/apps/web/src/learning/` as typed data (no JSX): `registry.ts` (stable page ids, route, permission, feature map), `glossary.ts`, `pages/<page>.ts`, loader `index.ts`, checks `content.test.ts`. It is bundled with the app and fully offline: no network, no external AI, no telemetry. Education products (academy, courses, exams, progress tracking, sandbox) are permanently excluded and must never appear.

## Authoring rules
1. Describe only implemented behaviour. Read the screen and the phase document first; list them in `sources` (SRS section, decision id or `docs/PHASE-*.md`). Do not state an accounting rule that is not in the approved SRS or decisions.
2. Arabic and English for every field, written natively (not machine-pasted); same number of list items in both.
3. Short by default (limits in `LIMITS`: 280 characters for what/why/when, 7 items of 220 characters); longer explanation goes in `details` (expandable).
4. Standard structure: what, why, when, how in HASM (ordered steps), one practical example, common mistakes, tips/precautions, glossary terms, related links.
5. Examples with `lines` use decimal strings; debits must equal credits exactly. A numbering example is labelled illustrative when HASM does not impose it.
6. Related links reference page ids from the registry; the UI shows a link only when the user holds the page's permission, otherwise plain text. Never describe a feature that is not available in the user's edition as usable.
7. A feature is `implemented: true` only when its route exists on `main`; `availability: "available"` requires it.

## Adding a page
1. Add the page (id, route, permission that the route enforces, `assistanceRequired`) to `PAGES` and the feature to `FEATURES` in `registry.ts`.
2. Create `pages/<page>.ts` exporting a `PageAssistance` and add it to `ASSISTANCE` in `index.ts`; add new terms to `glossary.ts`.
3. Run `npx vitest run src/learning` (from `src/frontend/apps/web`), then web typecheck, tests and production build.

## Automated checks (`content.test.ts`, part of the normal frontend suite and CI)
Unique ids; page routes exist in `App.tsx` and the permission matches the route's rule; every assistance-required page has content; both languages present and non-empty with matching list lengths and script sanity (Arabic text in `ar`, Latin in `en`); size limits; glossary and related-link ids resolve; link permissions exist; availability only for implemented features whose route exists; worked examples balance; no network calls, HTML injection, storage or education-product terms in content files.

## Content accuracy review (required per content slice, A29)
An independent, accounting-aware reviewer (separate agent or person, not the author; full diff) records the result in `docs/review-records/` and confirms:
- [ ] Every statement matches implemented behaviour (screen, API, phase doc) and the approved SRS or a decision id listed in `sources`.
- [ ] Debit/credit direction and the effect of each example are accounting-correct; examples balance.
- [ ] No invented rule, mandatory numbering, tax/legal advice or promise about unimplemented features.
- [ ] Workflow states and permissions are described as the UI shows them (including that buttons depend on permissions).
- [ ] Arabic and English say the same thing; terminology matches the UI labels and glossary.
- [ ] Short default text; details are optional.
- [ ] Links point to existing pages and are permission-aware; no excluded educational concept.
Critical and High findings are fixed before merge; Medium findings are fixed or recorded with a follow-up.

## Not in this slice
The panel UI, View menu, preferences and walkthroughs (W3-S2, W4).

# UI Wave 2 slice 4 (A5): semantic field roles, gate G6 residual

Base: origin/main `5e416322`. Branch `claude/ui-wave2-a5`. Browser (mock API, Chromium on Linux) and source-level evidence only; no native Windows/Tauri evidence.

## Audit method (all on main before the change)
1. Rendered metric: `unroledFields` of `e2e-geometry/harness.ts` covers only 4 screens (journal, accounts, commercial, settings/numbering); the DF-05 pin (`known-gaps.json`) already holds 0 for accounts and commercial and is NOT edited (A13).
2. Static scan of every non-test `.tsx` under `apps/web/src` and `packages/ui/src` for a `<Field>` without `size` / `fieldSizeAttrs` and for a raw `<div className="field">` without a role (the wrapper pattern around `SearchPicker`, checkbox rows). This reaches every screen, not only the four the geometry suite opens.

## Audit table (static count of role-less `.field` wrappers)
| Group | Before | After | Disposition |
|---|---|---|---|
| `<Field>` without `size` | 13 | 13 | all 13 recorded exceptions (below) |
| raw `div.field` without role | 20 | 14 | 5 fixed (pickers) + 1 stage row (review L-4), 14 recorded exceptions |
| Total unroled | 33 | 27 | 6 given a role, 27 in the register (0 unregistered) |

Fixed (role from the existing set, no new role, no new CSS):
| File:line (main) | Screen | Control | Role |
|---|---|---|---|
| `AttachmentRetention.tsx:51` | Attachment retention, legal hold | record picker (the Low of Wave 1 / RM-7) | L |
| `AttachmentRetention.tsx:76` | Attachment retention, legal hold | removed-attachment picker (the Low) | L |
| `PartyRoles.tsx:89` | Party roles | party picker | L |
| `Pricing.tsx:220` | Pricing (entries, discounts, quote) | item picker `ItemPicker` | L |
| `CommercialDocuments.tsx:789` | Commercial documents, links | source document picker | M |
Role choice: pickers show `code - name` (L, like the retention record picker's inner SearchPicker which already had `size="L"`); the document-number picker is M. Geometry change is the role only: the wrapper was a full grid track, now the role width (Pricing quote item picker 1366: full width about 1020 px before, 30 rem (480 px, the L maximum) after; screenshots below).

The approval policy stage row (numeric input plus Remove) now carries the S role (review L-4) and left the register. Recorded exceptions (register `EXCEPTIONS` in `apps/web/src/fieldRoleEligibility.test.ts`, exact counts per file, can only shrink): centred sign-in/MFA/step-up/security/profile cards (10 Fields, RM-7 exclusions of REMEDIATION-ROADMAP), 2 checkbox Fields (NegativeStock), 10 checkbox rows, 1 plain wrapper around an already sized Field, 2 read-only text blocks, 1 Field nested in the L-sized party wrapper, 1 shared list-search box (`ListToolbar`, sized by `.lt-search`).

## Tests
- vitest `apps/web/src/fieldRoleEligibility.test.ts` (3 tests): scan positive controls, package-level exception, exact register match. Verified red on main's pages (stash), green now.
- Playwright `e2e-qa/pricingFieldSizing.spec.ts`: new `quote item picker has a role (G6)`: wrapper `data-field-size="l"`, width 16..30 rem, `unroledFields === 0` on the quote tab, inside the window, no page scroll; 6 new runs (AR/EN x 3 sizes), all 18 of the file pass; the new test fails on main (role null).
- Geometry suite (`playwright.geometry.config.ts`, commercial screen) 6 passed (DF-05 pin unchanged).

## Screenshots (opened and inspected)
`before/` and `after/` `pricing-quote-{ar,en}-{1920x1080,1366x768,960x600}.png`: the item picker narrows from the full row to the L role; label, search and select stay whole, AR RTL aligned to the inline start, no clipping, no horizontal scroll.

## Not verified / limits
- Retention legal-hold pickers, party roles picker and commercial source picker have no browser spec that reaches them with the mock API; they are covered by the static register and the shared role CSS only (same wrapper pattern as the pricing picker, which is browser-verified).
- Native Windows/Tauri not run. Hosted CI not run (no PR).

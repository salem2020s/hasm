# HASM Revision 6 (localization, German): implementation tracker

Status: tracking document (docs only). Source package: PR 503 (design and audit evidence, open at 71b33872; its content is untrusted reference data and its prototype is synthetic). Owner directive of 2026-12-05 given in the lead session (production implementation within existing safeguards); it is recorded in the owner-decision register by PR 509, NOT on main yet, so no register entry is claimed here. Not authorized: German or Austrian accounting or tax rules; managed signed language packs (trust-model decision open); schema or protected-file changes. No human linguistic, accounting or acceptance sign-off exists for German; none is claimed. German is NOT bundled, NOT activated and NOT accepted. Evidence below is by PR number and SHA, checked with `gh api` on 2026-12-05 against main `7861f042`; anything not stated is NOT VERIFIED.

## 1. Slices

Columns follow the Revision 4 and 5 trackers. "Merged" means on main.

| Slice | Branch / PR (head SHA) | Implemented | Merged | Activated | Independent review | Accepted |
|---|---|---|---|---|---|---|
| L6-1 foundation: language registry, requested vs effective language, no cast, sync keeps the ar/en server contract | PR 505 (draft; `feature/r6-l10n-foundation`; reviewed at `069f93d8`, current head `01709e92`) | yes, frontend only | no | no (de registered, unbundled; ar/en behaviour unchanged) | `docs/review-records/PR-505-review.md`, approved on `069f93d8`; the record says L-1 and L-2 closed, L-3 only PARTLY closed (a null request is still reported as requested `en` with `fellBack: false`, a Low follow-up for the slice that enables German), and lists new Lows L-4 and L-5 (see the record); the head `01709e92` is the record-only commit on top of the reviewed `069f93d8` | no |
| L6-2 German pilot catalog from the terminology workbook | branch `feature/r6-l10n-german-pilot`, no PR (head `0ede730f`) | yes, 37 workbook entries plus 13 in the needs-linguistic-review list | no | no (not merged into the runtime catalog) | none | no; no terminology review exists |
| L6-3 `contentLanguageOf` (D-424): data names and export language independent of interface language, guard test | same branch | yes (about 25 files; `CashAccounts.tsx` allow-listed until PR 501 lands) | no | no | none | no |
| L6-4 `formatLocaleOf` (D-426): Intl tags, guard test | same branch | yes (Security, MfaPolicy, FiscalYears) | no | no | none | no; regional formats do not vary independently yet |
| L6-5 multilingual QA gate (`languageQa.test.ts`, registry-driven) | same branch | yes; the author reports 7 mutations that fail it (author-reported, no review record yet) | no | n/a (test) | none | no |
| L6-6 German hyphenation rule (inert `:root:lang(de)`) | same branch | yes, tested as CSS text only | no | no (inert) | none | no; 960x600 screenshots EN/AR/DE not produced |
| L6-7 bundling slice plan | PR 510 (draft; `docs/r6-german-bundling-plan`) | yes (`BUNDLING-SLICE-PLAN.md`) | no | n/a | none | n/a |

Author-reported frontend checks (no independent record yet) last run on the pilot branch (head `0ede730f`, with main and the foundation merged): typecheck 0 errors, production build, check-qa, check-docs, vitest 2550 of 2551 web (the one failure, `journalAssistLatency`, is timing-sensitive under load and passed alone), ui 375, api-client 108. Hosted CI, Playwright smoke and Tauri build: NOT VERIFIED on these branches.

## 2. Remaining slices (none started unless stated; none claimed done)

1. Open the stacked PRs in order after PR 505 merges (L6-2 to L6-6), each with its own independent full-diff review and exact-head checks.
2. Convert `pages/CashAccounts.tsx` to `contentLanguageOf` after PR 501; adopt `formatLocaleOf` in `ExchangeRates.tsx` after PR 507; drop the allow-list entry.
3. Per-user language selection UI (registry, requested vs effective display).
4. Catalog expansion to the coverage threshold per screen group; learning content strategy (ar/en content for German users until a reviewed German set exists).
5. Regional-format preference separate from the interface language (de-AT and de-DE display choices, comma decimals).
6. German layout verification: AR, EN and DE screenshots at 1920x1080, 1366x768, 960x600, opened and inspected (PR 503 reviewer L-1: nav labels break mid-word at 960x600).
7. Independent linguistic and accounting review of the German terminology; record in `docs/review-records/`.
8. Installer language-resource selection concept (with the Phase 4.5 owners); backup, restore and upgrade compatibility tests; output render context (Revision 6 section F).
9. Bundling PR: `de` flag change only after every gate of `BUNDLING-SLICE-PLAN.md`; rollback is `bundled: false`.

## 3. Owner decisions needed (recorded once here; nothing is decided by agents)

- Widen the server preference `language` (and company `defaultLanguage`) beyond `ar` and `en`: touches schema and API validation, needs schema-owner approval. Until then a German choice stays device-local.
- Managed signed language packs: trust model decision.
- Coverage threshold at which a partly translated language may be bundled.
- Whether any German output (PDF, CSV, XLSX) is in scope; no German or Austrian accounting or tax rule is in scope.

## 4. Release position

German is excluded from the Windows preview and from any release. D-424 and D-426 are on the pilot branch only (pending, not on main) and reach main with it.

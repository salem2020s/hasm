# HASM Revision 6 (localization, German): implementation tracker

Status: tracking document (docs only). Source package: PR 503 (design and audit evidence, MERGED to main 2026-12-05 11:00 UTC as `ecb54cca`; its content is untrusted reference data and its prototype is synthetic). Owner directive of 2026-12-05 given in the lead session (production implementation within existing safeguards); it is recorded in the owner-decision register row OWNER-2026-12-05-SESSION-DIRECTIVES of `docs/INTEGRATION-STATUS.md`, now ON main (PR 509 merged 2026-12-05 12:11 UTC as `a9b1028a`); the row holds the owner's four points as reported by the lead (summarized, not verbatim), and Revision 6 authorization is its point 2. Not authorized: German or Austrian accounting or tax rules; managed signed language packs (trust-model decision open); schema or protected-file changes. No human linguistic, accounting or acceptance sign-off exists for German; none is claimed. German is NOT bundled, NOT activated and NOT accepted. Evidence below is by PR number and SHA, checked with `gh api` on 2026-12-05 against main `a9b1028a`; anything not stated is NOT VERIFIED.

## 1. Slices

Columns follow the Revision 4 and 5 trackers. "Merged" means on main.

| Slice | Branch / PR (head SHA) | Implemented | Merged | Activated | Independent review | Accepted |
|---|---|---|---|---|---|---|
| L6-1 foundation: language registry, requested vs effective language, no cast, sync keeps the ar/en server contract | PR 505 (MERGED 2026-12-05 10:59 UTC as `7d65852a`; PR head `e0107c25`; reviewed at `069f93d8`) | yes, frontend only | yes (main `7d65852a`) | yes for the registry and effective-language resolution; `de` is registered but unbundled, so ar/en behaviour is unchanged | `docs/review-records/PR-505-review.md`, approved on `069f93d8`; the record says L-1 and L-2 closed, L-3 only PARTLY closed (a null request is still reported as requested `en` with `fellBack: false`, a Low follow-up for the slice that enables German), and lists new Lows L-4 and L-5 (see the record); the later head commits were the record-only commit and the merge of main on top of the reviewed `069f93d8` | no |
| L6-2 German pilot catalog from the terminology workbook | PR 522 (`feature/r6-l10n-german-pilot`), MERGED to main as `cd67840a` | yes, 37 workbook entries plus 13 in the needs-linguistic-review list | yes (main `cd67840a`) | no (catalog merged but `de` stays unbundled) | `docs/review-records/PR-522-review.md` (verdict approve, covering head `f3175f87`; the merged head was `821a38b3`, a later commit not covered by that record) | no; no terminology review exists |
| L6-3 `contentLanguageOf` (D-424): data names and export language independent of interface language, guard test | PR 522 (merged `cd67840a`) | yes (about 25 files; `CashAccounts.tsx` allow-listed until PR 501 lands) | yes | no | `PR-522-review.md` | no |
| L6-4 `formatLocaleOf` (D-426): Intl tags, guard test | PR 522 (merged `cd67840a`) | yes (Security, MfaPolicy, FiscalYears) | yes | no | `PR-522-review.md` | no; regional formats do not vary independently yet |
| L6-5 multilingual QA gate (`languageQa.test.ts`, registry-driven) | PR 522 (merged `cd67840a`) | yes; the author reports 7 mutations that fail it (author-reported; see `PR-522-review.md` for what the reviewer ran) | yes | n/a (test) | `PR-522-review.md` | no |
| L6-6 German hyphenation rule (inert `:root:lang(de)`) | PR 522 (merged `cd67840a`) | yes, tested as CSS text only | yes | no (inert) | `PR-522-review.md` | no; 960x600 screenshots EN/AR/DE not produced |
| L6-7 bundling slice plan | PR 510 (MERGED as `cc9fcb35`; `docs/r6-german-bundling-plan`) | yes (`BUNDLING-SLICE-PLAN.md`) | yes (main `cc9fcb35`) | n/a | `docs/review-records/PR-510-review.md` (latest section approves 5f67ac50; merged head was 40a053e7) | n/a |

Author-reported frontend checks, last run on the pilot branch before PR 522 merged (the reviewer's own runs are in `PR-522-review.md`; the status of hosted CI on the merge commit is not re-verified here) (head `0ede730f`, with main and the foundation merged): typecheck 0 errors, production build, check-qa, check-docs, vitest 2550 of 2551 web (the one failure, `journalAssistLatency`, is timing-sensitive under load and passed alone), ui 375, api-client 108. Hosted CI, Playwright smoke and Tauri build: NOT VERIFIED on these branches.

## 2. Remaining slices (none started unless stated; none claimed done)

1. Done: L6-2 to L6-6 were merged together with PR 522 (`cd67840a`, reviewed in `PR-522-review.md`); nothing in this item remains to open. Activation, bundling and acceptance of German stay open (items below).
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

German is excluded from the Windows preview and from any release. D-424 and D-426 are merged on main with PR 522 (`cd67840a`); German stays unbundled, not activated and not accepted.

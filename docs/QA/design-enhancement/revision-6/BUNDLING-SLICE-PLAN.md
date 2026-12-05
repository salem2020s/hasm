# Revision 6: gates before German (`de`) may be flagged `bundled: true`

Status: plan, not approved scope. `de` is registered and unbundled in `packages/ui/src/languageRegistry.ts`, a file that is on main since PR 505 (merged as `7d65852a`); nothing here is verified German content.
No German or Austrian accounting or tax rule is part of this plan. Related decisions, on the pilot branch and pending (NOT yet on main): D-424 (content language), D-426 (pilot, hyphenation, `formatLocaleOf`).

## Gate 0: what exists (frontend only; the registry is merged on main with PR 505, the rest is unmerged pilot work on `feature/r6-l10n-german-pilot`)
- Registry with effective-language resolution and bundled English fallback; stored requested language kept (PR 505, on main).
- `contentLanguageOf` for data names and export `lang`; guard test forbids new `locale === "en"` checks (D-424, pending).
- `formatLocaleOf` for Intl tags; guard forbids hard-coded ar/en Intl locales (D-426, pending).
- Unbundled pilot catalog `messages.de.pilot.ts` (workbook entries plus a tracked needs-linguistic-review list).
- Registry-driven QA `languageQa.test.ts`: keys within English, no empty text, placeholder parity, no untranslated duplicates, plural families, direction.
- Inert `:root:lang(de)` hyphenation rule in `tokens.css`.

## Gate 1: catalog coverage per screen group
- Groups: shell and navigation, common actions and dialogs, accounts, journal and ledger, reports, inventory, cash, commercial documents, imports, settings and security, errors (`error.*`, `field.*`), learning/help.
- A group may be shown in German only at 100% of its keys; a missing key silently shows English, which is acceptable as a fallback but never counts toward the threshold.
- Threshold to bundle: shell, common, errors and every screen a signed-in user reaches on first login at 100%; remaining groups may fall back to English only if the language picker states "partly translated" per group. Owner decides the threshold; this plan proposes it.
- `languageQa.test.ts` runs on every group; the duplicate allow-list stays empty except brand names.

## Gate 2: terminology review (not done; no sign-off exists or may be claimed)
- Every workbook term and every `NEEDS_LINGUISTIC_REVIEW` entry needs an independent linguistic reviewer, and the accounting terms (Soll/Haben, Buchung, Stornobuchung, Summen- und Saldenliste, Bilanz) an independent accounting reviewer.
- Record reviewer, date, scope and findings in `docs/review-records/`; until then `bundled` stays false.

## Gate 3: learning and help content
- Strategy: bundled learning/assistance content stays ar/en (`ContentLang`); German users get the English content with a visible note until a German content set passes its own editorial and accounting review. The interface strings of the learning panels are translated like any other group.
- No machine translation or external service.

## Gate 4: formatting
- `formatLocaleOf` stays ar/en until a separate regional-format preference exists (de-AT versus de-DE display choices, decimal and thousands separators, date order). Interface language never changes currency, base currency or jurisdiction.
- Amount inputs, parsing and numerals checked in German (comma decimal) with tests that cover entry and display.

## Gate 5: layout and hyphenation
- Activate the `lang="de"` rule only with the bundle; verify navigation, tabs, buttons, table headers and dialogs at 1920x1080, 1366x768 and 960x600.
- No mid-word breaking, no collapsed columns, no clipped controls, no page-level horizontal scroll; text-size and density preferences still apply.
- Screenshots in EN, AR and DE at all three sizes, opened and inspected per `docs/VISUAL-LOCALIZATION-QA.md`; `check-qa.js`, the whole Playwright smoke suite and the language QA pass.

## Gate 6: server contract (owner item)
- The server preference `language` accepts `ar` and `en` only; `isValidServerPreference` and the sync mapping mirror it. Saving a German choice needs the contract widened, which touches schema and API validation: needs schema-owner approval. Until then a German choice is device-local (`hasm.locale`), never imported or overwritten by the sync.
- Company `defaultLanguage` and the options list follow the same decision. Old clients must keep working: a stored value they do not know is ignored, not deleted.

## Gate 7: language selection UI
- Per-user language choice in the existing profile/settings area and login screen from the registry (native names, no flags), showing requested versus effective language when they differ and why; shared `Combobox` or short fixed list per QA-08; keyboard accessible; AR/EN/DE tested.

## Gate 8: installer and offline resources (concept only)
- The installer offers the languages bundled in that build and sets the initial default; all language resources ship inside the package (offline). Managed signed language packs need a trust-model decision (owner) and are out of scope here.
- Installer language is independent of the interface language chosen later; coordinate with the Phase 4.5 installation owners.

## Gate 9: backup, restore, upgrade
- A restore of a backup containing a language preference or company default the running build cannot show falls back to English without data change; tests with a preference value `de` on a build where `de` is unbundled and on an older build.
- Outputs (PDF, CSV, XLSX exports) keep their stored language and provenance; German output needs its own render-context decision (Revision 6 section F) and is not part of the interface bundle.

## Gate 10: release
- Independent full-diff review recorded in `docs/review-records/`, exact-head CI green, `de` flag change in its own small PR, rollback = set `bundled: false`.
- German is excluded from any preview or release until all gates above hold and the owner has approved the threshold.

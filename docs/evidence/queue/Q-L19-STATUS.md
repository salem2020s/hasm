# Q-L19 STATUS (C1/C2 design-clearance packages released to Local)

- Work item: Q-L19 (WP-C1-2 `postStatementCsv`, WP-C2-1 amount request builder, WP-C2-2 snapshot reader, WP-C2-4 C2 catalogs, WP-C2-5 Screen A format region if allowed)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent B
- Working branch: local/q-l19-c2-recon
- Start commit: fc05fa42d13a (origin/feature/batch-1-2-cloud)
- Start time UTC: 2026-12-17
- Status: DELIVERED (WP-C1-2 found already delivered; WP-C2-1/2/4/5 delivered UNWIRED)
- Scope: new files under `packages/api-client/src/lw/**`, new `apps/web/src/messages.lwb1.recon.ts`, tests, Screen A page file only if allowed
- HELD, not touched: `messages.ts`, `screenRegistry.tsx`, `App.tsx`, api-client `index.ts`, `packages/ui/**`, `app.css`, `pages/Lw16/kit/catalog.ts` (index line)

## Delivered (all new Local-owned files; nothing reserved touched)
| WP | Result | Files | WIRED |
|---|---|---|---|
| WP-C1-2 `postStatementCsv` | ALREADY DELIVERED on the integration head by Q-C2 (`createApiClient(...).postStatementCsv` in api-client `index.ts` line 1158, cookie on web / bearer on desktop, id and 10 MiB guards, 5 tests in `index.test.ts` lines 1062-1097). The clearance text (no `postStatementCsv`) was stale; nothing duplicated. | none | the page still takes an injected `StatementUploadTransport`; the shell passing `createApiClient(...).postStatementCsv` is C1 row 15 (held registry) | 
| WP-C2-1 | `buildMatchBody` (raw body string, unquoted JSON number), `isMatchAmountText`, `defaultMatchAmount` (OQ-13 default rule), `MatchBodyError`; no float parsing (source assertion). The raw-body option on the shared client (R-8, `index.ts`) stays HELD, so nothing can SEND the body yet. | `api-client/src/lw/matchBody.ts`, `matchBody.test.ts`, `apps/web/src/matchAmountText.test.ts` | NO (not exported from `lw/index.ts` or `index.ts`: re-export lines are held; no caller) |
| WP-C2-2 | Snapshot reader: session read then report read, one re-read on state mismatch, `consistent` flag, `refresh` keeps the previous unit on failure, flags read, strict string-only models (a JSON number in a figure field is refused), GUID guard, route allow-list `isWorkbenchReadPath` (session, JSON report, flags only; `/difference`, `/statement-lines/unmatched`, `/close`, `/reopen-requests`, `/decision`, `/execute`, suggestions, exports refused). Uses the existing `LW_ROUTES`. | `api-client/src/lw/snapshot.ts`, `snapshot.test.ts` | NO (no screen consumes it yet; WP-C2-6/7 are not released) |
| WP-C2-4 | `messages.lwb1.recon.ts`: 81 `lwb1.recon.*` keys (spec section 10 plus the 5 rule texts of the format region, see below) and 7 `error.<code>` texts that were missing in every shipped catalog (`currency_mismatch`, `match_parameters_invalid`, `amount_invalid`, `note_invalid`, `precondition_required`, `invalid_request`, `export_too_large`). F7 test enumerates 43 refusal codes. Arabic is a DRAFT, no sign-off. | `apps/web/src/messages.lwb1.recon.ts`, `messages.lwb1.recon.test.ts` | NO: not registered in `kit/catalog.ts` (held index line) nor `messages.ts` |
| WP-C2-5 | Screen A format region: `StatementFormatGuide.tsx` (button with `aria-expanded`/`aria-controls`, rules list, `<pre dir="ltr">` example with `tabindex=0` and name, closed by default, 0 requests, state survives a language switch), rendered by `StatementImportPage.tsx` (2 lines). 409 banner keeps using the existing `lwb1.bankimport.error.statement_file_already_imported` (existing test, unchanged). | `StatementFormatGuide.tsx`, `statementFormatGuide.test.tsx`, `StatementImportPage.tsx` (import + 1 element) | PARTLY: the component is in the page; the page itself is NOT registered (C1 row 15, held) and its new texts are not in the shell catalog (held), so in a built shell the region would show raw keys. |

Additions beyond the literal key table (necessary, derived from spec section 4 item 1 / finding 3, flagged for review): 5 keys `lwb1.recon.bankimport.format.rule.{encoding,required,amount,optional,refusal}` (the clearance names only `.title/.rules/.example`, but "lists the rules of finding 3 as plain text" needs the sentences); `col.statementLineId` and `col.journalLineId` are two keys; export format labels are Arabic "ملف CSV/XLSX/PDF" (identical text in both locales would fail the untranslated-duplicate rule on registration).

## Executed (real counts)
- `npx vitest run` in `packages/api-client`: 12 files, 207 passed (includes the 23 `matchBody` and 10 `snapshot` tests).
- Web: new/changed files `messages.lwb1.recon.test.ts` 9, `statementFormatGuide.test.tsx` 4, `matchAmountText.test.ts` 3, existing `bank-workbench` tests and `messagesUnique.test.ts` (46 passed together).
- Full web vitest (`npm --prefix apps/web run test`): 203 files; 3217 passed, 8 failed in the first full run; 7 of them are PRE-EXISTING on the integration head (verified by running the same three files in a clean worktree of `fc05fa42d`: `errorCodes.test.ts` 5 failures, `messages.test.ts` 1 (49 unregistered `lwb1.*` keys), `mobileFormsCss.test.ts` 1); the 8th was my own new `matchAmountText` test (a wrong expectation, fixed, see deviation 1). New versus pre-existing: the only effect of this work on a pre-existing failing test is that `messages.test.ts` "defines every literal translation key" lists 3 more unregistered keys (`lwb1.recon.bankimport.format.title|rules|example`, used literally by the new component) until the held registration lands (the clearance states this dependency).
- Workspace typecheck: `@hasm/web` and `@hasm/ui` clean; `@hasm/api-client` reported 3 errors: 2 in my `matchBody.test.ts` (`node:fs` types), fixed afterwards; re-run of `tsc -p .` in api-client: only the pre-existing error remains, and 1 pre-existing `src/lw/ops/recurring.test.ts(4,19)` (unused `opsGate`, fixed on `local/q-l14-frontend-completion` per the lead).
- Production build `npm --prefix apps/web run build`: exit 0. `node tools/verify/check-qa.js`: `check-qa OK`.
- Mutation checks (each mutant fails the named test, restored afterwards): grammar 15 digits, all-zero guard removed, sign check removed, scale strip removed, amount quoted, re-read removed, `reconDifference` added to the allow-list, numbers accepted as strings, GUID guard removed (9 mutants, all killed).

## Deviations and findings
1. Clearance section 12 lists `.5` as a rejected typed text; the shared normaliser `parseAmount` returns the exact canonical `0.5`, which passes the grammar. Recorded in `matchAmountText.test.ts`, shared policy (QA-03) not changed. Cloud to decide whether `.5` should be refused by the Match field.
2. `postStatementCsv` already exists (see table).
3. NOT RUN: screenshots at the three sizes and both locales for the format region and the whole DoD tool-state evidence (G1 stays open; the page is not reachable in the shell), Playwright smoke, Tauri compile (no Rust change), real backend, native Windows.

## Backend contract gaps for the Local lead (no backend code written)
- R-4: `409 statement_file_already_imported` has no body field naming the original import (id/time); DS05-FU-1 stays open.
- R-9: report `statementLines[]` has only the FULL `amount`, no `remainingAmount`; until then the screen can only mark "partly matched" by set membership.
- Also open from the clearance: R-1 (find the open session / `existingSessionId` in the `session_already_open` 409), R-2 (date and reference on `matches[]`), R-3 (size/limit rule for the unpaged report).
- Not a gap but to verify when the backend is next touched: the exact scale of `Lw14Http.Dec` strings (`-250` or `-250.00`); reader and default rule are scale agnostic and tested in both shapes.

## HELD (not touched)
`messages.ts`, `screenRegistry.tsx`, `App.tsx`, api-client `index.ts` (incl. the R-8 raw-body option and re-exports), `kit/catalog.ts` index line (18th file), `packages/ui/**`, `app.css`. WP-C2-3, C2-6, C2-7, C2-8 not started (not in the released scope).

## Update (Q-L29, 2026-12-17): deviation 1 closed
The `.5` deviation recorded above is resolved by the lead's decision (approved CLEARANCE-C2 is binding): the Match amount input now refuses a typed amount without a leading digit via `hasLeadingDigit` / `matchAmountFromTyped` (`lw/matchBody.ts`); the shared `parseAmount` is unchanged and still reads `.5` as 0.5. Original text above left as written.

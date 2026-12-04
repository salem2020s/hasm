# Data migration wizard: design refinement and isolated read-only pilot (Revision 5, Workstream C, slice R5-C2)

Status: DESIGN PROPOSAL (documentation only; not independently reviewed; not owner-approved beyond the scope stated in section 1). No code, no migration, no new accounting rule. Where this document offers options, they are proposals; the "fail-closed default" is what applies until the owner answers.

Extends, does not duplicate: no migration-wizard design document existed on `origin/main` or in open pull requests (checked 2026-12-04: open PRs were 471, 475, 476, none concerning migration). Inputs read: `CLAUDE.md`; `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md` (the 12 owner topics, referred to below as T1 to T12); Revision 5 `specification/DESIGN-AND-ARCHITECTURE.md` (routine and migration flow, dependency and financial treatment, orchestration), `ACCEPTANCE.md`, `CLAUDE-HANDOFF.md`; the Revision 5 tracker section 5 (Workstream C); `docs/ROADMAP.md` Phase 3.27; the import framework (`src/backend/Hasm.Infrastructure/Imports/`, `src/backend/Hasm.Api/Company/ImportEndpoints.cs`, `src/frontend/apps/web/src/pages/Imports.tsx`). Code facts were read, not executed.

## 1. Scope boundaries

Authorized by the owner (2026-12-03, Revision 5; D-390, D-392): design refinement and an isolated, READ-ONLY pilot.

NOT authorized, not started, and not to be built, enabled or hinted at in any screen, API or test by this work: new financial import adapters; opening-balance posting; effective historical imports; replay; migration inventory movements; automatic posting; overwriting or merging existing records; production migration or cutover. Phase 3.27 (Critical) stays unimplemented. The adapter registry keeps exactly its five master-data adapters (chart of accounts, parties, inventory units, groups, items), unchanged.

Consequences that hold throughout this document:
- The pilot analyses a supplied file and reports; it has no apply, approve-for-execution, resolve-by-overwrite or cutover step.
- File > Migrate stays disabled and unlisted from command search until a capability is separately approved (tracker R5-C5). Workstream A slices never import or reference migration code.
- Nothing here changes an approved requirement (SRS 14.1, 14.2, 15) or accounting policy. Business details the SRS leaves open are listed in section 11 as owner topics, not decided.

## 2. Reuse, not a parallel engine

The wizard is a guided presentation over the existing import services (ImportManagementService, ImportService, ImportTemplateService, the adapter registry, bounded file readers, encrypted evidence, audit) and lives under the existing Data Import Center (`/company/imports`; Tools > Data Import Center owns drafts, history, mappings, approvals and errors). Rules:
- No second upload path, parser, staging store, mapping store, approval store or audit stream. The bounded readers (`ImportOptions` limits: size, rows, columns, worksheets, cell length, expanded size, zip entries, processing time; no macros or active content; formula neutralization; encoding validation) are used as they are and never bypassed or loosened.
- Where a persisted batch is used (section 4, P2) the wizard calls the same endpoints a routine import calls, reused verbatim. A stateless analysis (P1) cannot be served by any existing endpoint (section 4): it needs ONE new read-only analysis endpoint that calls the SAME shared functions (the bounded `ImportFileReader`, the adapter analysis and the plan computation, refactored into pure functions if needed). That endpoint is a backend slice that needs its own approved implementation plan; it is not a second parser, staging store or engine.
- Lifecycle checks (revision/If-Match, allowed transitions, independent-approver rule) stay server-side; the UI never carries them.
- Mapping templates (per company, per adapter, versioned) are the only reusable mapping store; template download or re-import is separate from them and carries adapter and version, with no sample rows by default.

## 3. Wizard steps (pilot scope)

All steps are read-only with respect to ledger, stock, party, tax and numbering data. Each step shows the company and cutover context banner, can be left and resumed, and never saves, discards or resets input when the user moves between steps (shared `Tabs`/step pattern of the UI standard; Save/Cancel and record identity stay visible).

1. Source selection. User picks the category in scope (from the five existing categories; financial categories are listed as "not available in this pilot" and cannot be selected) and the local file (CSV or spreadsheet (XLSX); sheet, header row, encoding and delimiter choices limited to those the reader supports). Formats are named neutrally ("spreadsheet (XLSX)", "CSV", "structured export of another system"); no product or compatibility promise. Per T1 the pilot accepts HASM canonical templates only (option A); named source profiles (option B) are not enabled.
2. Read-only analysis. The server reads the file through the bounded reader and returns: file kind and size, SHA-256 of the bytes, sheets, header row, column count, row count, detected encoding and delimiter, per-column inferred type, null and duplicate-key counts, and a source-format fingerprint (signature plus column-schema hash; deterministic, matched only against reviewed adapter versions; ambiguity is shown and asked, never guessed). Unknown or unsupported structure is refused with a stable code (fail closed). Previews keep the source row address, mask personal fields, and render all text as text (leading zeros and original references round-trip).
3. Mapping preview. Reuses suggestion and manual override (bilingual field names, aliases, required/optional and type hints) and the saved templates. Adds, as presentation only (tracker R5-B7): a sample before/after preview with explicit date, number and decimal transformations, rejected or ambiguous transformations shown, and duplicate-target highlighting. Decimals are never passed through binary floating point.
4. Validation report. Row outcomes (error, warning, conflict, exact match) from the adapter's dry-run analysis, with row address and error code, plus a dependency and gap report: which categories must exist first (company, branches, warehouses, currency, periods, account hierarchy, tax and valuation policy, parties, groups, units, then items), what the file references that the company does not hold, and which later-phase categories the file appears to contain that the pilot cannot process (reported as information only). Cross-file reference checks are reported; nothing is created to satisfy them.
5. Dry-run summary with zero writes. A summary of counts and control totals per category and, only where a persisted batch exists (P2), the plan hash the existing dry run produces (the hash derives from stored staged rows and the stored mapping, so P1 shows no plan hash), labelled "analysis only: nothing was or can be imported". The summary has no Submit, Approve or Apply control. It may be exported as a report (subject to the export permission and with masked personal data).

Terminal states: Analysed, Refused (reason code), Expired. There is no "Applied".

## 4. Persistence boundary (isolation)

Facts on `main` (read in `ImportService`, not executed). The writes of the existing flow are separate per step:
- Upload (`POST /imports`, needs a registered adapter code): the encrypted original to the filesystem store (ciphertext outside the database; fails when storage is not configured), one import batch row, and the Uploaded history event with its audit event, in one audited transaction.
- Stage (`/stage`): the staged rows. Mapping (`PUT /mapping`): the mapping on the batch. Dry run (`/dry-run`): row analysis, the plan and its plan hash. Resolutions: the chosen resolutions.
- Later steps (submit, approve, apply) are the routine lifecycle and write real master records on apply.

"Zero writes" in this design therefore means: zero writes to any business table (accounts, journals, parties, items, stock, numbering, tax, balances) and zero schema changes. The pilot's own footprint options:
- P1 (proposed): stateless analysis. A NEW read-only endpoint on the same shared services reads the bytes in memory through the bounded reader and returns a report; it stores no ciphertext, no batch and no staged rows. Its only write is the standard authenticated audit event (actor, company, file SHA-256, size, outcome code; never content), which must be confirmed as possible without a batch subject (otherwise a schema or audit-contract decision is needed). What P1 can show: structure, fingerprint, inferred column types, duplicate-key and null counts, mapping preview, row-level validation that does not need stored state, dependency and gap report. What P1 cannot show: the plan hash and anything that depends on stored staged rows or a stored mapping. A resumed session re-uploads. This is a backend slice and needs explicit approval of its implementation plan before code; it needs no table and no migration if the audit point holds.
- P2: reuse an ordinary import batch for the five registered categories. UNSAFE as an isolated pilot: a P2 batch is indistinguishable from a routine batch, so a user holding the submit, approve and apply permissions could carry it through the existing lifecycle and write real master records, defeating the "no destination write" isolation. A pilot-only, non-applicable marker would need a schema change (P3). P2 is therefore NOT available unless such a marker is separately approved by the owner; until then it is disabled.
- P3: a new persisted analysis record or batch marker. Needs a company-database migration and is NOT proposed; it requires explicit owner approval (CLAUDE.md database rule).

Default until approval: the pilot is not built. If the owner approves the backend slice, P1 is the only option consistent with the isolation rule.

The independent implementation plan for R5-C3 must follow P1 (or an owner-approved marker under P3) and justify it; any option needing a schema change stops and asks.

## 5. Server-side enforcement

Every rule here is enforced by the API and services; the frontend only reflects it, and Web and Tauri get identical results.
- RBAC: permissions are re-read from the system database on each call. An analysis needs `company.imports.view` and `company.imports.upload` plus the category adapter's own view/upload permission (so the pilot can never reveal what the caller could not reach directly). Any additional permission for migration capability follows the permission-catalog process and is not invented here (T9).
- Company isolation: the company id comes from the authenticated context, never from the request body; batches, templates and reports are company-scoped; the framework answers an inaccessible batch with `forbidden`, never `not found` (no existence oracle), and the pilot keeps that.
- Audit: every analysis, refusal, template use and report export appends an audit event with actor and company; content and personal data are not logged.
- Licence limits: the import framework contains NO licence or entitlement check today, so any such check is new work for R5-C3. T8 is OWNER-RESERVED and not decided. Genuinely closed default: the pilot analysis stays disabled (capability flag off, server-side) until the owner answers T8; this document adopts no part of the T8 recommendation, including whether Trial companies may analyse. Whether migrated items would ever count under D-215 is not addressed. No applying stage exists, so no transaction counter is touched.
- Concurrency and abuse: request body limit as the upload endpoint; size, row, column and processing-time limits from `ImportOptions` (it has no rate limit; any rate limiting would be new work or come from the API host); If-Match revisions for any mutable state (mapping selection).
- Export of reports respects the existing export permission and masks personal fields.

## 6. Failure, idempotency, restart

- Idempotency: analysing the same bytes is deterministic; the same file SHA-256, adapter version and mapping yield the same report (and plan hash, where a persisted batch exists). Under P1 a repeat is simply recomputed with no side effect except an additional audit event.
- Failure: parser limit exceeded, bad encoding, formula/active content, timeout or unknown structure returns a stable machine code and a safe message (no file content); nothing is partially recorded because nothing business-related is written.
- Restart: the wizard state (selected category, sheet, mapping choices) is client draft state only, kept per the browser-storage rule as a per-viewer convenience; a restart or session loss means re-upload and re-analyse. No half-finished server job exists to recover.
- Staleness: a change in file bytes, structure, mapping, adapter version or baseline invalidates the displayed report; the UI shows it as stale and requires re-analysis rather than reusing it (as the existing plan hash does).
- Restart safety of later phases (step checkpoints, stage retries, restore preflight, interruption before/after commit) is out of scope and recorded as future acceptance scenarios only (section 9).

## 7. Data safety and database safety

- Synthetic data only, in every test, fixture, screenshot and review artefact. No customer file, production data or real personal data is committed or used.
- No change to port 5432. No schema migration, table, column or generated name is added without explicit owner approval; destructive or integration tests run only on the isolated 5433 cluster.
- Uploaded originals, if ever stored (only under an approved P2/P3), stay encrypted with the existing retention and purge defaults; they never enter the repository, logs, screenshots or error messages. T10 (long retention, legal hold) is not decided.
- No overwrite, merge, delete or "fix up" of any existing record; no write to numbering sequences; no auto posting; no direct connection to another system's database.
- A source snapshot hash and the adapter/mapping versions are shown in the report so a later phase can freeze them; the pilot freezes nothing.

## 8. UI constraints

One shared React + TypeScript implementation on the approved UI-1 design system and the UI/UX Design Specification v1.0, delivered unchanged by Web and Tauri; platform adapters only for file selection and secure storage where genuinely required, behaviour-equivalent.
- Shared components only (`Tabs`/step indicator, `DataTable`, `Pagination`, the existing import panels); compact field sizes; no per-screen colours or one-off CSS; step state, filters and focus preserved when switching.
- Arabic RTL and English LTR with identical function: logical properties, mirrored arrows, locale-aware numerals and dates, bilingual messages in the catalogs (no hard-coded strings), technical identifiers shown LTR inside RTL.
- Accessibility: keyboard operation, visible and unobscured focus, screen-reader names, state never conveyed by colour alone, a summary of errors that links to the control.
- Vendor neutrality: no competing product name, logo, trademark or implied compatibility in labels, help text, fixtures, screenshots, tests or documents; the static neutral-wording guard (`tools/verify/check-qa.js` and the catalog test) stays green.
- Entry point: inside the Data Import Center only, hidden unless the pilot capability is enabled by configuration that defaults off; File > Migrate remains disabled and unlisted.
- Visual and localization QA per `docs/VISUAL-LOCALIZATION-QA.md` applies to the implementation PR, not to this document.

## 9. Test strategy (synthetic data only)

For the later R5-C3 implementation (not run for this documentation change):
- Backend unit and API tests: bounded-reader refusals (oversized, zip bomb, formula and macro content, bad encoding, row/column/worksheet limits, timeout); analysis determinism; unknown-structure refusal; every permission combination (missing generic or adapter permission denies; denial leaks nothing); cross-company isolation; licence state matrix; audit event written per analysis; export masking.
- Zero-write proof: PostgreSQL integration tests on the isolated 5433 cluster comparing row counts and checksums of every business table before and after an analysis, and asserting no sequence advanced and no schema object changed; a negative control proving the check fails when a write is injected.
- Frontend: component and interaction tests in AR RTL and EN LTR; no Submit/Approve/Apply control rendered; stale-report handling; draft preserved across steps; typecheck, production build, Tauri compilation check, whole Playwright smoke suite, `check-qa.js`; screenshots in both locales at 1920x1080, 1366x768 and 960x600 opened and inspected.
- Future-phase acceptance scenarios recorded for when execution is ever authorized (not tested now): opening snapshot plus reference history, effective-history overlap, split or partial deliveries, currencies, unsupported formats, failed restore preflight, interruption before and after commit, material reconciliation failure.
- Independent full-diff review per the merge policy; accounting and jurisdiction-tax review is separate from software tests and no sign-off is claimed unless it exists.

## 10. Phase 3.27 interface (informational)

ROADMAP 3.27 requires opening-balance adapters (draft journals through normal approval), opening receivables/payables, opening stock, optional full history, reusable templates and final import approval, with acceptance "no duplicate documents or balances on re-run; reconciliation to source totals". This pilot supplies only the structure analysis, fingerprint and gap report that such a phase would consume. It creates no adapter, no open-item record, no inventory movement and no posting path.

## 11. Owner-decision dependencies

Legend: DEFAULT = fail-closed behaviour until the owner answers. "Not decided here" marks owner-reserved items.

| Design choice | Depends on | Status and fail-closed default |
|---|---|---|
| Accepted source files (canonical templates only; unknown formats refused) | T1 | Option A is the default; B (reviewed profiles) not enabled. |
| Cutover banner/context shown but not stored or frozen | T2 | No cutover is recorded by the pilot; options A/B/C open. |
| Pilot is analysis only; no replay or history | T3 | Effective history not available; reference-only history not stored. |
| Reconciliation presentation: control totals shown as information, no tolerance applied | T4, T5 | No reconciliation acceptance exists; the open-item record and migration inventory movement are owner-reserved parts of T4 and not designed here. |
| Tax: pilot reports tax columns as data only, no tax treatment | T6 | NOT DECIDED HERE (owner-reserved; needs qualified tax reviewer). Tax-bearing categories are not processed; options A/B/C remain open. |
| Source references shown and kept as text, no write to numbering | T7 | Display only; uniqueness rule and open-item identity not implemented. |
| Licence behaviour (the framework has no entitlement check today) | T8 | NOT DECIDED HERE (owner-reserved, commercial). Fail-closed default: the pilot analysis is disabled until T8 is answered; no part of the T8 recommendation is adopted. Options A/B/C remain open. |
| Permissions (existing import permissions only, no new migration permission) | T9 | Existing independent-approver rule unchanged; separate roles for apply/accept are not needed because nothing applies. |
| Evidence retention (P1 stores nothing; P2 uses existing defaults) | T10 | Existing defaults; long retention and legal hold not decided. |
| Restore precondition and recovery | T11 | Not required for a read-only analysis; becomes mandatory before any applying stage. |
| Post-cutover correction | T12 | Not applicable to the pilot. |
| P1/P2/P3 persistence choice | none of the 12; P1 needs approval of a backend slice, P2 and P3 need an approved schema marker | P1 only; P2 disabled; P3 not proposed. |

Answers are recorded once in the owner-decision register (`docs/INTEGRATION-STATUS.md`) and `docs/DECISIONS.md`.

## 12. Open questions for the owner and the next steps

- T6 and T8 need their own explicit owner answers; this document takes no position on either.
- Is a stateless analysis (P1: one new read-only endpoint on the shared services, no stored original, no plan hash) acceptable, or is a pilot-only batch marker (schema change) wanted instead? Until answered no pilot code is written.
- Next slice R5-C3: an implementation plan (endpoints, permissions, tests, persistence option) before any code, as CLAUDE.md requires.

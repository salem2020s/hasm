# Preview 17 QA reconciliation (Local lead, 2026-12-19)

Sources (external owner references, NOT in the repository, read in full on 2026-12-19): the revised Arabic QA report (45 observations, revision 2) and the Functional Agent prompt (revision 2). The UI Agent prompt named by the owner was not present in the shared folder; the frontend side is cross-referenced against Cloud's `docs/evidence/design/UI19-BACKEND-HANDOFF-2026-12-19.md` (origin/claude/adoring-keller-0esvwk @ 160942769, 17 rows H-1..H-17).

This is an ownership and state register, not a claim that anything is fixed. Owner tests TC-020..TC-030 are not marked passed. A status is final only with test evidence in the owning agent's evidence file; no Preview 17 fix is claimed before an authorized retest. No Preview 18 build.

Ownership: Local = backend, accounting, server exports, installer/setup source; Cloud = frontend design and implementation (D-682). Agents: A3 = backend QA (`local/qa-p17-backend`), A4 = recovery and UI19 backend rows (`local/recovery-2026-12-19`), Cloud = `claude/adoring-keller-0esvwk`.

Statuses: CONFIRMED_PREVIEW, NEEDS_REPRODUCTION, ALREADY_FIXED, FIXED_VALIDATED, BLOCKED, OWNER_DECISION_REQUIRED, DEFERRED; plus IN_PROGRESS / QUEUED for assignment state.

## Functional (Local primary)

| QA | Topic | UI19 row | Owner | State | Notes / remaining |
|---|---|---|---|---|---|
| QA-001 | setup script "Index was outside the bounds" | - | A4 | FIX IN SOURCE (a6a9f6fcf), review pending | Root cause: strict-mode indexing of an empty process query before Hasm.Api started; orphan API on abort. Script tests pass under Windows PowerShell 5.1. NOT VERIFIED: clean+repeat provisioning end to end, PowerShell 7. Follow-up: same pattern at four psql reads in upgrade-hasm.ps1 (fail-closed, unhelpful message). |
| QA-002 | installer branding | - | Local, QUEUED | CONFIRMED_PREVIEW | NSIS config carries only the app icon; no HASM header/sidebar/installer icon resources. Source-only change; no installer build. Installer branches have an open Cloud decision (recovery survey, H). |
| QA-003 | server dialog vs guide | - | Local, QUEUED | NEEDS_REPRODUCTION | Compare Standalone/Server paths with the guide; never drop a required prompt. |
| QA-004 | Trial one company; no auto-created company | - | A3 | IN_PROGRESS | CompanyCount=2 was test seeding. No company-creation API exists today (see QA-028); the limit has to be enforced on the real creation path, UI and direct API. |
| QA-009 | MFA otpauth link | - | A3 | IN_PROGRESS | handler/no handler, manual fallback, correct/incorrect code; no secret in logs. |
| QA-015 | MFA required semantics | - | A3 | IN_PROGRESS | Verification question, not a proven bypass. |
| QA-017 | currency list title, base-currency guard | - | A3 (server), Cloud (title/states) | IN_PROGRESS | No invented Trial currency limit. |
| QA-022 | canceled drafts out of the default list | - | A3 | IN_PROGRESS | Default list excludes canceled, All/Canceled filter; physical purge OWNER_DECISION_REQUIRED. |
| QA-026 | aggregated TB fails on missing base currency | H-3 | A3 | IN_PROGRESS | Specific error codes as the contract for Cloud; name only the authorized offending company. |
| QA-028 | central company management | - | Local, QUEUED | CONFIRMED_PREVIEW (missing functionality) | Only `GET /companies` exists; no create/edit/disable/reactivate API. Likely needs new permission codes (PermissionCatalog is protected) and provisioning design: a consolidated owner request will be prepared before implementation. Permanent deletion: OWNER_DECISION_REQUIRED (retention, backup, confirmation policy). Never delete existing companies. |
| QA-029 | blank XLSX import templates | - | Local, QUEUED | CONFIRMED_PREVIEW (missing functionality) | Existing "import templates" are saved column mappings, not downloadable blank workbooks. Derive headers from the real parser per import type; round trip through the real parser. |
| QA-030 | export completion contract | - | Cloud (feedback) + Local (desktop save adapter if missing), QUEUED | NEEDS_REPRODUCTION | Report the real resolved path only after a successful write (desktop); web reports download initiation only. |
| QA-031 | PDF layout | - | Local, QUEUED | CONFIRMED_PREVIEW | Renderer: `PrintPdfRenderer`. Widths, padding, landscape, RTL, unbroken dates/entry numbers, repeated headers; inspect real multi-page files. |
| QA-032 | raw UUIDs in report/export headers | H-2 | A4 | IN_PROGRESS | Account code + localized name in account-statement headers (leaf and parent) and company display names in aggregation, authorized scope only. |
| QA-038 | localized reversal description, reciprocal links | H-10 | A4 | IN_PROGRESS | Machine marker + original/reversal ids; posted text never rewritten. |

## Shared (Cloud primary; Local supplies contracts)

| QA | UI19 row | Local part | Owner | State |
|---|---|---|---|---|
| QA-005 | H-6 | verify per-company authorization of the inbox count; test | A4 | IN_PROGRESS |
| QA-007 | H-14 | none unless the native picker contract is wrong | Cloud / Windows check | NEEDS_REPRODUCTION on Windows |
| QA-011 | H-1 | real version, buildId, channel in health (build stamping may need a protected-workflow request) | A4 | IN_PROGRESS |
| QA-018 / 021 / 025 | H-16 | preserve canonical date/decimal types; verify CashVouchers `amount` parses as exact decimal | A4 (check) | IN_PROGRESS |
| QA-020 | H-7 | safe actor display name + deleted-user flag without access.members.view | A4 | IN_PROGRESS |
| QA-027 | H-15 | lookups only where none exists | A4 | IN_PROGRESS |
| QA-033 | H-4 | OWNER-DECIDED (D-684); server exports follow the option and match the screen; every report with the checkbox | A4 (backend/exports), Cloud (screen) | IN_PROGRESS, not implementation-complete |
| QA-036 | - | none (frontend routes) | Cloud | - |
| QA-037 | - | verify server reversal immutability and repeat-reversal guard | A3, QUEUED | NEEDS_REPRODUCTION |
| QA-039 | H-8 | adjustments-of-entry query / children list | A4 | IN_PROGRESS |
| QA-040 | H-9 | per-row posting account in the GL export; selected-account metadata | A4 | IN_PROGRESS |
| QA-S02 | H-12 | chart-template contents endpoint | A4 | IN_PROGRESS |
| QA-S03 | - | direct-API negative tests for unbalanced submit/post | A3, QUEUED | NEEDS_REPRODUCTION (rejection not proven in the manual session) |
| QA-S04 | - | verify the control-account/subledger policy against approved decisions; no GL policy change | Local, QUEUED | NEEDS_REPRODUCTION; any policy change OWNER_DECISION_REQUIRED |

## Frontend only (Cloud; nothing for Local)

QA-006, 008, 010 (H-13), 012, 013, 014, 016, 019, 023, 024, 034 (H-5), 035 (H-17), 041, S01 (H-11). Cloud reports several of these closed in source pending its visual checklist; Local does not duplicate them.

## Accounting baseline preserved

Synthetic Al-Amal fixture: closing cash 12,800,000; AP 800,000; capital 10,000,000; revenue 3,200,000; net profit 3,100,000; equity 13,100,000; total assets 13,900,000; debit and credit totals 15,900,000 each. Every backend change in this register keeps these figures; owner TC-020 is not marked passed.

## Classification in the owner's categories (owner update 2026-12-19)

The two revised documents were re-checked (same files as read above: identical size and timestamp). Categories: IMPLEMENTED AND VERIFIED, IMPLEMENTED — VALIDATION PENDING, PARTIALLY IMPLEMENTED, IMPLEMENTATION MISMATCH, NOT IMPLEMENTED, FRONTEND DEPENDENCY, NEEDS WINDOWS PREVIEW VERIFICATION, GENUINE OWNER DECISION REQUIRED. An item's category moves only with test evidence in the owning agent's evidence file.

| QA | Category (today) | Evidence / reason |
|---|---|---|
| QA-001 | IMPLEMENTED — VALIDATION PENDING; NEEDS WINDOWS PREVIEW VERIFICATION | a6a9f6fcf; script tests pass on Windows PowerShell 5.1; end-to-end provisioning not run; independent review pending |
| QA-002 | NOT IMPLEMENTED | tauri.conf.json bundles only the app icon for NSIS |
| QA-003 | NEEDS WINDOWS PREVIEW VERIFICATION | guide versus the real Standalone/Server sequence |
| QA-004 | IMPLEMENTATION MISMATCH (workflow) | Trial limit must hold on the real creation path, but no company-creation API exists; test seeding (CompanyCount=2) differs from onboarding. A3 |
| QA-009 | NEEDS WINDOWS PREVIEW VERIFICATION; backend part under A3 | dead otpauth click: handler versus fallback |
| QA-015 | IMPLEMENTED — VALIDATION PENDING (A3 verifying) | verification question, not a proven bypass |
| QA-017 | PARTIALLY IMPLEMENTED | server base-currency lock implemented and tested (`base_currency_locked`, JournalAccessTests); list title and states are a FRONTEND DEPENDENCY; Trial currency entitlement under verification (A3) |
| QA-022 | NOT IMPLEMENTED (default-list exclusion) + GENUINE OWNER DECISION REQUIRED (physical purge) | A3 |
| QA-026 | IMPLEMENTATION MISMATCH | a generic error without the offending authorized company; specific codes (H-3). A3 |
| QA-028 | NOT IMPLEMENTED + GENUINE OWNER DECISION REQUIRED (permanent deletion) | only `GET /companies`; new permission codes would be a protected change: a consolidated owner request comes before implementation |
| QA-029 | IMPLEMENTATION MISMATCH | existing "import templates" are saved column mappings; the owner needs downloadable blank XLSX per import type |
| QA-030 | FRONTEND DEPENDENCY; NEEDS WINDOWS PREVIEW VERIFICATION | desktop save adapter to be checked |
| QA-031 | NOT IMPLEMENTED (layout fix) | PrintPdfRenderer; generate and inspect real multi-page files |
| QA-032 | IMPLEMENTATION MISMATCH | export payload carries ids, not authorized code/name (account header; company in aggregation). A4 |
| QA-038 | NOT IMPLEMENTED (marker and reciprocal ids) | A4 |
| QA-005 | FRONTEND DEPENDENCY; server isolation check A4 | |
| QA-007 | NEEDS WINDOWS PREVIEW VERIFICATION | jsdom proves only the event path |
| QA-011 | PARTIALLY IMPLEMENTED | health returns the assembly version (1.0.0) only; buildId and channel missing. A4 |
| QA-018 / 021 / 025 | FRONTEND DEPENDENCY | server keeps canonical date and decimal; CashVouchers amount check A4 |
| QA-020 | PARTIALLY IMPLEMENTED | names need access.members.view today. A4 |
| QA-027 | PARTIALLY IMPLEMENTED | several report filters have no lookup endpoint. A4 |
| QA-033 | IMPLEMENTATION MISMATCH (owner decided, D-684) | the existing checkbox does not hide zero rows and groups; server exports to follow the option. A4 + Cloud |
| QA-036 | FRONTEND DEPENDENCY | |
| QA-037 | PARTIALLY IMPLEMENTED | server repeat-reversal guard implemented and tested (`already_reversed`, JournalTests:615; endpoint race test); the context dialog and preview are a FRONTEND DEPENDENCY |
| QA-039 | PARTIALLY IMPLEMENTED | entry carries `adjustsId`; no "adjustments of this entry" query. A4 |
| QA-040 | PARTIALLY IMPLEMENTED | on-screen aggregation is correct; the export has no posting-account column. A4 |
| QA-S02 | NOT IMPLEMENTED (template contents endpoint) | A4 |
| QA-S03 | IMPLEMENTED — VALIDATION PENDING | service-level refusal tested (`entry_not_balanced`, JournalTests:170/394); a direct HTTP test is added only if missing |
| QA-S04 | NEEDS WINDOWS PREVIEW VERIFICATION / policy check | no GL policy change without an owner decision |
| Frontend-only (14) | FRONTEND DEPENDENCY | Cloud |

Misunderstandings the revision corrected: QA-032 covers the account header, not only company names; QA-029 is blank downloadable workbooks, not mapping templates; QA-033 is a malfunctioning reversible checkbox (no policy question left); QA-001 indexing was a hypothesis in the report and is now a diagnosed root cause; QA-004 must not be "fixed" by deleting seeded companies.

## Update: Agent 3 delivery (local/qa-p17-backend @ ed33693c5, not yet independently reviewed or integrated)

| QA | Category now | Contract for Cloud / remaining |
|---|---|---|
| QA-004 | IMPLEMENTED — VALIDATION PENDING (registration layer) | One-company limit enforced atomically in `CompanyRegistry.RegisterPendingWithinLimitAsync` (8 concurrent attempts: exactly one registered; LOCAL PG EVIDENCE); `register-company` exits `company_limit_reached`; explicit `--test-fixture-limit 2|3` labels a test fixture. REQUEST TO CLOUD: `src/frontend/e2e-fullstack/harness/orchestrate.mjs` second `register-company` call must pass `--test-fixture-limit 2` (Cloud is actively editing that file; QA-004 integrates together with that change). Local: setup script passes the flag when `-CompanyCount` > 1, after QA-001 is integrated. No company-creation API exists (QA-028), so the UI/API acceptance path waits for it. |
| QA-009 | IMPLEMENTED — VALIDATION PENDING (backend contract) | `POST /api/v1/auth/mfa/enrol/begin` adds `manualEntry` (issuer, account, secret, grouped key, type, algorithm, digits, period). Cloud: local QR generation, manual key block always visible, never an `otpauth://` link as the only path, no secret in logs/storage. NEEDS WINDOWS PREVIEW VERIFICATION. |
| QA-015 | GENUINE OWNER DECISION REQUIRED | Behaviour follows recorded decisions D-165 (c) and D-161: a mandatory user in state `none` still gets a password-only session; 6 PG tests pin today's behaviour. |
| QA-017 | IMPLEMENTED AND VERIFIED (GL lock, LOCAL EVIDENCE) + GENUINE OWNER DECISION REQUIRED | The base-currency lock sees the general ledger only; stock movements and opening balances do not lock it today. |
| QA-022 | IMPLEMENTED — VALIDATION PENDING | `GET /company/journal` default hides cancelled; `status=cancelled` and `status=all`; `total` follows the filter. Cloud: All/Cancelled filter. Physical purge, retention and licence counting: GENUINE OWNER DECISION REQUIRED. |
| QA-026 | IMPLEMENTED — VALIDATION PENDING | 409 `base_currency_not_set` / `mixed_base_currency` with `fields` `company:<id>` for authorized offending companies only; 400 `invalid_range`. Full code table for Cloud (H-3): `docs/evidence/qa-p17/QA-026.md` on that branch. |

Next (A3, local/qa-p17-backend-2): HTTP-level guard tests for QA-S03/QA-037 if missing, an `invalid_range` test, QA-029 blank XLSX templates derived from the real parsers.

## Update: Agent 4 UI19 backend delivery (local/recovery-2026-12-19 @ da5e522f4; not yet independently reviewed or integrated; full contracts in `docs/evidence/qa-p17/UI19-BACKEND-RECONCILIATION-2026-12-19.md` on that branch)

| Row / QA | Category now | Contract for Cloud |
|---|---|---|
| H-1 / QA-011 | PARTIALLY IMPLEMENTED | `GET /api/v1/health` returns `version`, `buildId`, `channel` (fallback `"unknown"`). Build stamping touches delivery tooling / protected workflow: one consolidated owner request. |
| H-2 / QA-032 | IMPLEMENTED — VALIDATION PENDING | aggregation rows `nameAr`, `nameEn` (authorized companies only); account-statement export header "code — localized name". |
| H-6 / QA-005 | IMPLEMENTED AND VERIFIED (existing PG test NC_T_04_10) | inbox count is company-scoped. |
| H-7 / QA-020 | IMPLEMENTED — VALIDATION PENDING | `GET /api/v1/access/actors?ids=` (1-100) -> `{actors:[{userId, displayName, deleted}]}`; active membership suffices; out-of-company ids -> null name, deleted=true. |
| H-8 / QA-039 | IMPLEMENTED — VALIDATION PENDING | journal list filters `adjustsId`, `reversesId`. |
| H-9 / QA-040 | IMPLEMENTED — VALIDATION PENDING | GL export column `postingAccount` (code — name), default on for parent selections. |
| H-10 / QA-038 | IMPLEMENTED — VALIDATION PENDING | journal detail `reversal {originalId, originalNumber, descriptionGenerated}` and `reversedByIds`; stored text untouched. |
| H-12 / QA-S02 | IMPLEMENTED — VALIDATION PENDING | `GET /api/v1/company/accounts/templates/{key}` (accounts.view; 403 forbidden, 404 template_not_found). |
| H-15 / QA-027 | IMPLEMENTED AND VERIFIED for existing lookups; templateId BLOCKED | lookups exist for warehouse, bankAccount, bankSession, document, account; recurring templates are inert with no table. |
| H-16 | IMPLEMENTED AND VERIFIED | CashVouchers `amount` is decimal; number and string inputs exact (0.1, 1234567890123.4567, "0.30"). |
| H-4 / QA-033 (D-684) | IMPLEMENTED — VALIDATION PENDING (statements backend) | `GET /api/v1/company/statements/{kind}?hideZero=true|false` for JSON and exports, one shared filter; absent keeps old output; totals untouched. REQUEST TO CLOUD: pass `hideZero` from `FinancialStatements.tsx` and `LedgerReports.tsx` and request exports with the same value. The trial balance keeps its existing `includeZero`. |

Remaining (A4): PG tests for H-7/H-8/H-10, QA-033 edge-case unit tests, final full Hasm.Api.Tests run. Lead: FinancialStatementTests registry 13 -> 14 (DP-02) at integration.

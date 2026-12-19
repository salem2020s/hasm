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

# HASM API reference (Release 1, source-verified)

Status: produced by LW-BATCH1 / LW-M15 (T-ADM-004). Documentation only. Every fact is read from the code and cites `path:line`; where the code is silent the text says `NOT DETERMINABLE FROM CODE`.

## How to read
- One file per route group under `docs/api-reference/<module>/<group>.md`. Modules: `ledger`, `cash`, `inventory`, `parties`, `commercial`, `documents`, `company`.
- Each file starts with a machine-checked route table, one row per route:
  `| METHOD | /api/v1/... | permission code(s) and scope | success status and body | error codes with status | notes |`.
  The conformance tests (`tests/integration/Hasm.Api.Tests/Lw15/`) check that every row names a route that exists in the real endpoint table, that no route is documented twice, and that every permission code exists in `PermissionCatalog`. A further check (intake review M-4) compares the permission documented for a route with the code its HANDLER text checks directly (`if (... IsAllowedAsync/HoldsAsync/Has ...)`); it covers only handlers that name a code in a guard (17 routes at the time of writing) and CANNOT verify routes whose permission is enforced inside a service (the large majority): for those the permission column is documentation read from source, not machine-proven. Undocumented routes are only counted (COVERAGE.md).
- Shared behaviour is documented once in [CONVENTIONS.md](CONVENTIONS.md) and not repeated per route.
- A new group file follows [TEMPLATE.md](TEMPLATE.md).

A generated alphabetical index of all documented routes is in [ROUTE-INDEX.md](ROUTE-INDEX.md) (script: `docs/evidence/lw-batch1/lw-m15/tools/gen-route-index.js`).

## Status vocabulary
| Status | Meaning |
|---|---|
| WIRED | mapped in the production composition and reachable |
| GATED | mapped but answers a refusal (for example 501 or a `*_not_enabled` code) until a gate is open |
| INERT | code exists but is not mapped by `Program.cs` (not listed in route tables) |

## Existing per-feature contracts (linked, not rewritten)
`docs/api-contracts/`: aggregation, allocation-read, bank-reconciliation, bank-reconciliation-report, cheque-report, cheques-receivables-read, commercial-reconciliation, credit-limit-and-notes-read, daily-transaction-report, data-migration-templates, document-flow, document-movement-report, expiry-correction, inter-branch-clearing-balance, licence-status, notification-center, numbering-register, operational-reports, print-sources-commercial, print-sources-operations, print-templates, privileged-access-approval, purchase-accounting, purchase-documents, receivables-statement, recurring-documents, report-designer, sales-documents, security-notices, stock-valuation-export, tracking-reassignment, tracking-reports.

## Not covered
Purchase* routes (owned by the purchasing track), frontend behaviour, Windows/Linux operations, anything not mapped on this branch. No secret, token, credential or realistic personal value appears anywhere in this reference.

# Q-L42 STATUS (D-595 company-selection endpoints)

| Field | Value |
|---|---|
| Work item | Q-L42 (L-5, D-677 / D-595) |
| Responsible agent | Local agent A |
| Working branch | local/q-l42-company-selection (from integration head 5af7bf42d) |
| Status | ACTIVE |

## Gap list (what existed, what was missing)
| Piece | State at the start |
|---|---|
| Limit evaluation (`LicenceLimits.Companies`, `LicenceStateDerivation`, `UnlicensedOverLimit`) | EXISTS (L4a), inert |
| Pure option A rules (`OverLimitSelection.Evaluate*`, `IsAcceptableSelection`, `WriteScope.Check`, `LicenceWriteScopeGate`, codes `company_not_writable_over_limit`, `over_limit_selection_invalid`) | EXISTS (L4b), inert, unwired; fail closed on an empty selection |
| Status projection notice `companies_over_limit` | EXISTS (`LicenceStatusProjection`), no endpoint |
| Read-only state and always-allowed reads, reports, exports, backup | EXISTS (`LicenceEnforcementPolicy`, D-577 Q-4) |
| Selection storage | MISSING: only a migration request line (`MIGRATION-REQUEST-1.md` item 2) without revision, idempotency record or audit link |
| Contract and endpoints (read state, record selection, explicit confirmation, idempotency, audit, optimistic concurrency) | MISSING (`docs/api-contracts/licence-status.md`: no endpoint exists) |
| A store-backed `IOverLimitSelectionSource` for the gate | MISSING (only a test double) |
| `system.license.manage` permission | NOT in the catalogue; not invented (installation-administrator policy used) |

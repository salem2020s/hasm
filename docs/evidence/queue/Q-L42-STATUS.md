# Q-L42 STATUS (D-595 company-selection endpoints)

| Field | Value |
|---|---|
| Work item | Q-L42 (L-5, D-677 / D-595) |
| Responsible agent | Local agent A |
| Working branch | local/q-l42-company-selection (from integration head 5af7bf42d) |
| Status | DELIVERED (awaiting security and licensing Opus review) |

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

## What was built (inert; D-569 stays closed)
- `Hasm.Infrastructure/CompanySelection/CompanySelection.cs` (neutral namespace; it does not reference the licensing namespace, so the licensing wiring pins stay intact): contract records, ports `ICompanySelectionFacts` (licence limit and registry) and `ICompanySelectionStore` (optimistic revision, idempotency key plus request hash, audit callback in the same atomic step), `CompanySelectionService` (`ICompanySelectionApi`), `CompanySelectionSnapshotCache`, `OverLimitRules`.
- `Hasm.Infrastructure/Licensing/Gate/CompanySelectionGateSource.cs`: an `IOverLimitSelectionSource` fed by the stored selection, so `LicenceWriteScopeGate` honours it server-side; no snapshot means it throws and the gate refuses (fail closed).
- `Hasm.Api/Licensing/CompanySelectionEndpoints.cs`: `GET` and `PUT /api/v1/admin/license/company-selection` (identity-administrator policy, MFA-verified session; the PUT needs the fresh proof, If-Match, Idempotency-Key, 16 KiB body); mapped in `Program.cs`; answers 503 `company_selection_unavailable` while no host registers the service. Contract: `docs/api-contracts/company-selection.md`.
- Pins updated (exact lists extended, nothing weakened): `AllowedGateFiles` in `EntitlementVerifierTests` and the Gate folder count 4 to 5 in `LicenceStateTests`.
- Reused codes: `over_limit_selection_invalid`, `company_not_writable_over_limit`, `precondition_required`, `revision_conflict`, `idempotency_key_invalid`, `idempotency_key_reused`, `forbidden`, `invalid_request`. New codes (each a literal of this contract only): `company_selection_unavailable`, `company_selection_not_required`, `selection_confirmation_required` (no catalogue exists for admin licence codes; the translations belong to the future licence screen, request below).
- No permission code invented; PermissionCatalog, presets, PrivilegedAccess, protected files, migrations, `backend.yml` untouched. Migration request: `docs/evidence/queue/Q-L42-MIGRATION-REQUEST.md` (no migration file).

## Tests (real results)
- `CompanySelectionTests` (14 facts): states, fail closed, explicit confirmation, key, precondition, invalid selections, not required, replay and key reuse, revision conflict, audit before/after, cleaning of deleted companies, lowered limit, gate admits only selected companies and never refuses reads, fail closed without a snapshot, within-limit admits all, parity with `OverLimitSelection.IsAcceptableSelection` (400 random cases), no licensing reference and no host registration.
- `CompanySelectionEndpointsTests` (4 facts): exactly GET and PUT, administrator policy, fresh proof on the PUT only, 401 anonymous on both, nothing registered in the real host, no invented permission code or extra verb.
- Mutation probes (each reverted; the build was touched afterwards): 11 mutants of the service and gate source, all killed: confirmation, empty selection, revision precondition, not-required, deleted-company cleaning (first survived, test case added then killed), invalid-state, licensed flag, gate fail-open, snapshot publish (two forms).
- Whole unit project `dotnet test tests/unit/Hasm.Infrastructure.Tests`: 8619 passed, 0 failed, 9 skipped (Windows-only). (A first full run found one pin failing: comments of the new neutral file named a licensing type; reworded, rerun green.)
- Unit: `dotnet test tests/unit/Hasm.Infrastructure.Tests` filtered to `CompanySelectionTests|LicenceStateTests|EntitlementVerifierTests|LicenceCountedActionGateTests`: 162 passed, 0 failed; with `InstallationIdentityTests` 207 passed. Api: `Hasm.Api.Tests` filtered to `CompanySelectionEndpointsTests|EndpointAuthorizationInventoryTests|AuthWithoutDatabaseTests`: 25 passed, 0 failed.

## NOT RUN
- PostgreSQL tests (`scripts/test-pg/local-pg-test.sh`): none exist or apply; the SQL store needs the authorized migration first. The class to write with it is named in the migration request (`SqlCompanySelectionStorePgTests`, expected counts to be written first).
- Authenticated HTTP flows of the two routes (needs a session fixture and a registered service): the service logic is covered at unit level, the routes only for mapping, policies and 401.
- The whole `Hasm.Api.Tests` project (needs databases for most classes; only the three classes above were run).
- Frontend (no screen), hosted CI, Windows.

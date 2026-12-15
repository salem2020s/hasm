> RENUMBERED 2026-12-15 (owner accepted in principle; D-671): in the authorization package r9 this item is company **0083** (was provisional 0085). Hashes of files in this directory are of the OLD numbering and are void for authorization; the final bytes are under `../tail1/` (`../OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r9.md`).

# Stage persistence M4b (provisional company 0085): candidate artifacts, status and protected-change list

Status 2026-12-15 (revision 4, after the delta reviews of de4260c6 and 7769521c; revision 3 followed the first review of 440bcccf): CANDIDATE ONLY. Not authorized, not applied, **never run against PostgreSQL**, tests not compiled or run, not independently reviewed. Numbering provisional (0085). Design: `DESIGN.md` (Revision 2 at the top). Open owner questions: Q1/Q2 (Q-MIG-009 profile defaults and first-version provisioning; the schema supports both answers, nothing is seeded).

## Artifacts (SHA-256, taken at commit time of this file)
| File | SHA-256 |
|---|---|
| `company-0085-migration-stage.cjs.draft` (generator input, seed `hasm.company.migration-stage.v1:`) | 020c93c848775195a5a2588c41261a9521278dea8dbe9320c103232cae436911 |
| `0085_company_migration_stage.sql.candidate` (generated; byte-identical to `--write` output) | 2563f57f335159f0afd44de596e1fd669b7d328788fb5547ab94c45070bab2f2 |
| `CompanySchema.MigrationStage.cs.candidate` (generated dictionary) | 1f6ed8e1289b292da2ec50ab8810795c483e83055ff5425c5c535c0a2a3a9ed2 |
| `CompanyRuntimePrivileges.entries.cs.candidate` (entries for `Tables` and `ColumnUpdates`) | 0d1802a2f26a26d4d882dddf835313975a7decb1c4be352b070b8ac2d1584593 |
| `MigrationStagePersistenceSchemaTests.cs.draft` (unit/parity, 8 facts, no Skip; parses the generated SQL) | 76cee9785142fb8f6e7b3af4521d90b79f24bbdab5ab81691061dbe28b256b19 |
| `MigrationStagePersistenceTests.cs.draft` (PostgreSQL facts: 17 `[PostgresFact]` + 1 `[PostgresRoleFact]`, no Skip) | 0e66b83ae7edabb8e9aa4448f376cda2afd6b7ea70e4699c82e2cc377ee5fc2b |

Generation evidence: the generator ran from a scratch copy (lib and a copy of `CompanyDatabase`/`SystemDatabase` sources in the session scratchpad; nothing added under `tools/schema` in the repository): `--write` then `--check` printed "migration_stage schema files match the generator"; the SQL has balanced parentheses and an even number of `$$`; no collision with existing opaque names (the generator aborts on one). This is NOT a PostgreSQL parse: syntax and behaviour are NOT VERIFIED.

## Reviewer focus (known risks of unrun SQL)
1. plpgsql bodies, `%ROWTYPE` use, the deferred constraint trigger (`FnCommit`), `txid_current()` linkage (0071 pattern), CHECK expressions (`CkShape`, `CkDuties`), partial unique indexes.
2. Event insert is the FIRST statement of a transition, the stage UPDATE the second, in one transaction (documented in the guards; the tests follow it).
3. Origin 2 is refused entirely (`profile_bootstrap_not_enabled`); fixed advisory lock key -9005555585014814909 serialises stage creation and version insertion (DESIGN Revision 3); both lock paths refuse every isolation level but READ COMMITTED (`profile_lock_needs_read_committed`, DESIGN Revision 4, with the lock-order rule for the wiring slice).
4. Apply gate: event guard (f_a6a517f8) refuses Action 4/5 and ToState 4/5; stage guard (f_519e2ebd) refuses any change of the apply/accept columns and any UPDATE from state >= 4; activation must replace BOTH.
5. Parity: unit draft compares edges, duty pairs and minimum users with the pure machine; DB behaviour parity is the PostgreSQL drafts (not run).

## Protected changes needed to adopt this (LIST ONLY; none made, owner authorization of the exact hash required)
`tools/schema/company-0085-migration-stage.cjs` (from the .draft) + `--check` step in `.github/workflows/backend.yml`; `src/.../Migrations/0085_company_migration_stage.sql`; `CompanySchema.MigrationStage.cs`; `CompanyRuntimePrivileges.cs` entries; backend.yml PostgreSQL expected-count registry (+17 PostgresFact and +1 PostgresRoleFact, DP-02 raise-only, counts from source discovery) and pinned migration/table counts (`CompanyConfigurationUnitTests`-style pins, schema-derivation pins); `docs/INTEGRATION-STATUS.md` allocation row and final number (any renumbering voids the hashes above); later activation migration (`ApprovedFunctionReplacements`, grants for apply/accept columns) is a separate authorization (D-214).

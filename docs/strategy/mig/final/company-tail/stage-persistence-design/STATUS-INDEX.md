# Stage persistence M4b (provisional company 0085): candidate artifacts, status and protected-change list

Status 2026-12-15: CANDIDATE ONLY. Not authorized, not applied, **never run against PostgreSQL**, tests not compiled or run, not independently reviewed. Numbering provisional (0085). Design: `DESIGN.md` (Revision 2 at the top). Open owner questions: Q1/Q2 (Q-MIG-009 profile defaults and first-version provisioning; the schema supports both answers, nothing is seeded).

## Artifacts (SHA-256, taken at commit time of this file)
| File | SHA-256 |
|---|---|
| `company-0085-migration-stage.cjs.draft` (generator input, seed `hasm.company.migration-stage.v1:`) | 29c6b667008e2f70e7ce2b495f124a7862db7d95ded50e98a43eb2901d4f6d57 |
| `0085_company_migration_stage.sql.candidate` (generated; byte-identical to `--write` output) | e8407612f08ae89219f0ed504e9b3f96e1f7cd011c892f3d1890cae20a5dcc29 |
| `CompanySchema.MigrationStage.cs.candidate` (generated dictionary) | 1f6ed8e1289b292da2ec50ab8810795c483e83055ff5425c5c535c0a2a3a9ed2 |
| `CompanyRuntimePrivileges.entries.cs.candidate` (entries for `Tables` and `ColumnUpdates`) | 0d1802a2f26a26d4d882dddf835313975a7decb1c4be352b070b8ac2d1584593 |
| `MigrationStagePersistenceSchemaTests.cs.draft` (unit/parity, 6 facts, no Skip) | a0f411abd710f4c677c0a0a2f4fa70c34e6d368e06e47afdd2db5307d3319213 |
| `MigrationStagePersistenceTests.cs.draft` (PostgreSQL facts, 16, no Skip) | 3e9902bd4451787f6f91e700b540a6c2921885e5df3946964eda8ade0d57f2c5 |

Generation evidence: the generator ran from a scratch copy (lib and a copy of `CompanyDatabase`/`SystemDatabase` sources in the session scratchpad; nothing added under `tools/schema` in the repository): `--write` then `--check` printed "migration_stage schema files match the generator"; the SQL has balanced parentheses and an even number of `$$`; no collision with existing opaque names (the generator aborts on one). This is NOT a PostgreSQL parse: syntax and behaviour are NOT VERIFIED.

## Reviewer focus (known risks of unrun SQL)
1. plpgsql bodies, `%ROWTYPE` use, the deferred constraint trigger (`FnCommit`), `txid_current()` linkage (0071 pattern), CHECK expressions (`CkShape`, `CkDuties`), partial unique indexes.
2. Event insert is the FIRST statement of a transition, the stage UPDATE the second, in one transaction (documented in the guards; the tests follow it).
3. Safety addition not in the written design: origin 2 only as `SeqNo = 1` (see DESIGN Revision 2).
4. Apply gate: event guard refuses Action 4/5 and ToState 4/5; stage guard refuses any change of the apply/accept columns and any UPDATE from state >= 4.
5. Parity: unit draft compares edges, duty pairs and minimum users with the pure machine; DB behaviour parity is the PostgreSQL drafts (not run).

## Protected changes needed to adopt this (LIST ONLY; none made, owner authorization of the exact hash required)
`tools/schema/company-0085-migration-stage.cjs` (from the .draft) + `--check` step in `.github/workflows/backend.yml`; `src/.../Migrations/0085_company_migration_stage.sql`; `CompanySchema.MigrationStage.cs`; `CompanyRuntimePrivileges.cs` entries; backend.yml PostgreSQL expected-count registry (+16 facts, DP-02 raise-only, counts from source discovery) and pinned migration/table counts (`CompanyConfigurationUnitTests`-style pins, schema-derivation pins); `docs/INTEGRATION-STATUS.md` allocation row and final number (any renumbering voids the hashes above); later activation migration (`ApprovedFunctionReplacements`, grants for apply/accept columns) is a separate authorization (D-214).

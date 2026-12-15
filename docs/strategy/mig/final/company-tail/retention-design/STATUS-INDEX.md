# Migration evidence retention M8 (provisional company 0086): candidate artifacts, status and protected-change list

Status 2026-12-15 (revision 1): CANDIDATE ONLY. Not authorized, not applied, **never run against PostgreSQL**, tests not compiled or run, not independently reviewed. Numbering provisional (0086; a renumber voids every hash below). Design: `DESIGN.md`. Open OWNER questions: DESIGN section 8 (OQ-1 retention periods per jurisdiction, OQ-2 legal-hold semantics, OQ-3 whether any purge may exist, OQ-4 key custody policy, OQ-5 scan/quota); the schema encodes none of them (no period, no seed, no purge path).

## Artifacts (SHA-256, listed at the commit that carries them; recompute with sha256sum)
| File | SHA-256 |
|---|---|
| `company-0086-migration-evidence.cjs.draft` | 7966775786f988764e77a1f5ec021a80a56cfc27052f157da37d3889c5243602 |
| `0086_company_migration_evidence.sql.candidate` | 7f54b5fb08e2d64603fe24531877498d77345f37f2d493531dcc002d6fe7a5c0 |
| `CompanySchema.MigrationEvidence.cs.candidate` | 8497d3317c9b5f7bb5d1ca1766951a30584f57edd85318eef6fb6fec38146449 |
| `CompanyRuntimePrivileges.entries.cs.candidate` | b5621531942a8f168db981cacf5058197d2df8aed3e4d897b278d2105c9403c5 |
| `MigrationEvidenceSchemaTests.cs.draft` | 0c1291d659d2d9281bc2bb899b37afb515eef7468cc10a18426a3ac62885da8e |
| `MigrationEvidenceTests.cs.draft` | b801d348cc403023a3d6f4790a1aa46cb46c29f72a2423171ab4ef8d0b78359d |

Generation evidence: the generator ran from a scratch copy (lib, a copy of `Hasm.Infrastructure/CompanyDatabase` and `SystemDatabase` sources and the 0085 candidate dictionary and SQL placed as installed files; nothing added under `tools/schema` in the repository): `--write` then `--check` printed "migration_evidence schema files match the generator"; the SQL has 77 opening and 77 closing parentheses, 10 `$$` (5 functions), 2 tables, 7 triggers, no `SECURITY DEFINER`, no seed, no period or interval word; no collision with existing opaque names (the generator aborts on one). This is NOT a PostgreSQL parse: syntax and behaviour are NOT VERIFIED.

## Counts (from source of the candidates)
2 tables; 5 functions; 7 triggers; unit facts 5; PostgreSQL facts 11 `[PostgresFact]` + 1 `[PostgresRoleFact]` = 12 (DP-02 registry raise: +5 unit, +12 PostgreSQL; counts to be re-taken by source discovery at adoption).

## Protected changes needed to adopt this (LIST ONLY; none made; owner authorization of the exact hash required)
`tools/schema/company-0086-migration-evidence.cjs` (from the `.draft`) + `--check` step in `.github/workflows/backend.yml`; `src/.../Migrations/0086_company_migration_evidence.sql`; `CompanySchema.MigrationEvidence.cs`; `CompanyRuntimePrivileges.cs` entries (`Tables` SELECT+INSERT, no `ColumnUpdates`); backend.yml PostgreSQL expected-count registry lines and header total, company migration count pin and schema-derivation pins; `docs/INTEGRATION-STATUS.md` allocation row. Prerequisite: 0085 installed first.

## Not verified
Everything executed by PostgreSQL or .NET: SQL syntax and behaviour, the tuple-lock race claim, `FOR SHARE`/`FOR NO KEY UPDATE` privileges for the runtime role, the refusal texts asserted by the tests, compilation of both test drafts and the privilege entries, registry counts. No independent security or database review exists.

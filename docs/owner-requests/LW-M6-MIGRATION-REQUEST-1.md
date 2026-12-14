# MIGRATION-REQUEST-1: report designer persistence (company database, policy section 1.5)

Local never authors migrations. This is the specification for Cloud. Class A candidate (new tables only, no data change, no existing table touched). Needs a company migration number (next free) and the runtime grants.

## `ReportDesign` (header; the only mutable row)
| Column | Type | Rule |
|---|---|---|
| id | uuid PK | |
| owner_user_id | uuid NOT NULL | the creating user; never changes |
| name_ar, name_en | text NOT NULL | 1..120 characters, no control/format characters (validated by the application; CHECK length) |
| base_definition_id | text NOT NULL | never changes (guard) |
| visibility | smallint NOT NULL CHECK (1,2) | 1 private, 2 company |
| disabled | boolean NOT NULL DEFAULT false | |
| current_version | integer NOT NULL CHECK (>= 1) | FK-like to the max `ReportDesignVersion.number` |
| revision | integer NOT NULL CHECK (>= 1) | +1 on every change (optimistic concurrency, ETag) |
| created_at_utc, updated_at_utc | timestamptz NOT NULL | |

Guard: UPDATE may change only visibility, disabled, current_version, names (with a new version), revision, updated_at_utc; `id`, `owner_user_id`, `base_definition_id`, `created_at_utc` are immutable; DELETE and TRUNCATE refused (a design is disabled, never deleted).

## `ReportDesignVersion` (immutable; INSERT only, exactly like the print-template version table of migration 0075)
| Column | Type | Rule |
|---|---|---|
| design_id | uuid NOT NULL REFERENCES `ReportDesign` | |
| number | integer NOT NULL | contiguous from 1 per design (guard: number = previous + 1) PK (design_id, number) |
| schema_version | integer NOT NULL CHECK (= 1 today) | |
| body_json | text NOT NULL | canonical JSON, CHECK octet_length <= 65536 |
| sha256 | char(64) NOT NULL | lowercase hex of SHA-256(body_json); guard recomputes and refuses a mismatch |
| author_user_id | uuid NOT NULL | |
| created_at_utc | timestamptz NOT NULL | |

Guard rules: no UPDATE, DELETE or TRUNCATE (like 0075); a version row may be inserted only together with the header's `current_version`/`revision` update in one transaction (the store does both in `CompanyAuditedTransactions`).

## Runtime grants
The runtime role gets `SELECT, INSERT` on `ReportDesignVersion`, `SELECT, INSERT, UPDATE` on `ReportDesign` (no DELETE/TRUNCATE), added to the runtime privilege completeness list (see `CompanyRuntimePrivilegesCompletenessTests`).

## Store and audit
`IReportDesignStore` (in `Reporting/Designer/ReportDesignStore.cs`) is the seam: every method is scoped by company (the company database is per company already, so a foreign company's id is simply absent). The production store must write `IReportDesignAudit` events in the same transaction: proposed event ids 1114 DesignSaved, 1115 DesignVersionAdded, 1116 DesignShared/Unshared, 1117 DesignDisabled/Enabled (1114..1119 are unused in `src/backend` on this checkout; ids are Cloud's to allocate). Registering a real `IReportDesignStore` and `IReportDesignAudit` is the ONLY switch: the endpoints then stop answering 501.

## Tests to add with the migration
Schema-derivation test (names/tokens like the other `*SchemaDerivationTests`), guard tests (immutability, contiguity, hash mismatch, no delete), cross-company PostgreSQL test with two real companies (NOT VERIFIED by LW-M6, see P5/RESULTS.md).

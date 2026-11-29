# Phase 3.13 S3d2 / S3g / S3h - implementation plan (planning only)

Status: PLAN, documentation only. No migration, code or activation. Written 2026-11-29 on `origin/main` `1e9bf3e5`. Source: `docs/PHASE-3.13-D272-INVARIANT-DESIGN.md` (sections 5-6), D-272, D-273 (OQ-1..OQ-7 approved as recommended).

## Finding: S3d2 has no migration-free part
`docs/PHASE-3.13.md` defines S3d2 as "pre-approval relation or reservation; a NEW company migration slice" (D-272 (4), (7)). The design maps it to **S3g (migration) + S3h (code)**. A no-migration S3d2 does not exist: the approval-time race cannot be refused without a relation that exists before approval. So nothing was implemented; S3d stays inert and nothing may be activated.

## Gate before writing the migration (per CLAUDE.md)
One migration PR at a time; Opus database-safety review (C1) of the new guards; independent full-diff review; migration number = next free at merge (company: 0045 today; system 0043); generator `tools/schema/company-<n>-execution-integrity.cjs` with `--check`; register in `MigrationGuard` (no replacement of merged functions, no DROP); registry test count raised by exactly the slice's tests (est. +18..+26).

## S3g (one additive company migration), order of work
1. Decision entry D-274 (S3g shape: OQ-1 delivery-first G5; OQ-3 as approved: decide whether G7 is in or out per D-273 text before writing SQL; if unclear, owner-blocker, G7 excluded).
2. `CommercialDocument.PhysicalRole` smallint (0..3, CHECK role 2 => Mode 2), immutable trigger; `CommercialTypeRole` append-only table (PK DocType; first insert fixes role, PK serialises concurrent firsts).
3. `CommercialLineSource` (pre-approval relation: target doc, target line no, source line id, kind 1/2/3, quantity > 0, <=10 decimals, creator, time; UNIQUE target+line+source+kind; draft-only write/delete via FOR SHARE on target status; not a reservation, ignored by derived quantities).
4. Guards (new functions/triggers only, READ COMMITTED only, locks in id order): G0 same item+unit; G1 one event line per document line = line quantity; G2 no link between two executing documents, separate invoice source must be executing, return source executing; G3 non-executing source cap across executing targets; G4 invoicing bound I+q+R<=E; G5 deferred commit-time event completeness (I1/I2/I5); G6 stock-reversal refusal for commercial-owned stock documents; G7 only if mode policy approved.
5. Tests first (invariants): derivation tests, direct-SQL guard tests under owner and runtime roles, duplicate/missing/partial/reversal/H-1 cases of design 6.4, migration-on-existing-data test, production gate (no role other than 0, no effect registered). PostgreSQL tests only on isolated port 5433, never 5432.
6. Nothing wired: no registry role changes, no activation.

## S3h (code, no migration, after S3g)
Registry roles + composition validation (F-5); `sources` in draft API with stable refusal codes; `DocumentLinkService.CreateInWorkAsync` in-transaction entry point (shared with 3.15 S3; C1 database-safety review); approval lock order with pre-lock phase; `StockPostingService.ReverseAsync` refusal; delivered quantity derivation (sum of kind-1 event lines per line; no production query exists yet); real race test (delivery vs direct invoice, 16-way) replacing the trivial S3d race test; property test (>=200 seeded sequences) with I0..I8 and stock reconciliation. Est. +30..+44 tests.

## Not decided here / owner items
Owner package of D-272 (a)-(d) is answered via D-273 as recommended; any deviation (e.g. OQ-3 policy shape) stays an owner item. Activation of any type remains forbidden until S3g and S3h merge and AC-1..AC-3 of the design hold.

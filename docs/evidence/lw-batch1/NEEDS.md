# LW-BATCH1 NEEDS

| # | milestone | blocker | detail | done instead |
|---|---|---|---|---|
| N-1 | all code milestones | RESOLVED: NuGet packages restored by the owner | build and tests ran offline with --no-restore (see VALIDATION.md) | - |
| N-2 | LW-M17 M-A | profitability report (REPORTING-REQUIREMENTS item 7) | posted COGS and registered sales documents absent, D-214 closed, BATCH-1-PLAN 4.1 AFTER label (PHASE-3.23.md slice f) | enumerated in lw-m17/M-A/RESULTS.md, no code |
| N-3 | LW-M16 M-B.. | no LEAD-UNLOCK naming a report screen | see lw-m16/CLOUD-REQUESTS.md C-5 | M-A audit only |
| N-4 | LW-M17 M-C | every open 4.6 row needs 4.5 wiring, an owner decision or a file outside the allowed paths | see lw-m17/M-C/RESULTS.md | analysis only |
| N-5 | LW-M17 M-D | S8 part waits for the owner's Notification Center scope; tracking-reassignment source needs an existing-service change | see lw-m17/M-D/RESULTS.md | negative-stock obligation alert source |
| N-6 | LW-M18 M-A | ten of the 28 3.13 sub-slices are not named anywhere in the repository | see lw-m18/CDF-ENUMERATION.md rows 19-28 | enumerated 18 with evidence; CLOUD-REQUESTS C-1 |
| N-7 | LW-M18 M-B | RESOLVED 2026-12-15: lead unlock (Q-QA-004 confirmed by Claude Cloud) recorded | - | lw-m18/T-QA-003-INVARIANTS-MATRIX.md; gaps G-1..G-8 listed there need production seams or PG tests outside Local's paths |
| N-8 | LW-M19 M-A | no production source for the analysis context (base currency minor units, multi-currency entitlement) and no production `IAllocatableDocumentTypes`; permission `company.migration.analyze` and 0049 are owner/Cloud (OQ-2, exact-hash) | `IMigrationContextProvider` has no implementation: the runner answers `migration_context_not_available` | readers (PG-tested), runner, inert endpoint, contract |
| N-9 | LW-M20 M-C, M-D, M-E..G | M-C needs the lead's recorded start; M-D needs P-12 (LW-M15 integrated, not yet); M-E..G need the Linux confirmation (Q-LNX-001/002) and directory reservation (P-21); no LEAD-UNLOCK recorded | gates quoted from assignment section LW-M20 | M-A refresh copy and M-B gap spec (lw-m20/) |
| N-10 | LW-M19 M-B/M-C | production adapters need Class B schema (MIGRATION-REQUEST-1/2) and Cloud costing guard; owner questions PHASE-3.18-OPEN-QUESTIONS and Q-R1..Q-R9 | see lw-m19/MIGRATION-REQUEST-1.md, -2.md | inert in-memory services with unit tests |
| N-11 | LW-M21..M25 | every milestone's first step needs a Cloud prerequisite not in the base and no named amendment of BATCH-1-PLAN 4.1 or LEAD-UNLOCK exists: no permission codes (P-01: `PermissionCatalog.cs` has no `company.allocations`, `company.migration.analyze`, `company.reservations`, `company.fx`), no company migration after 0075 (`tools/schema` ends at 0075; 0076..0080 absent: P-05), LW-M14 route groups not mapped (P-03), D-214 closed | assignment sections LW-M21..LW-M25 "Cloud dependencies" | nothing built; ports-only work needs the lead's named amendment |
| N-12 | LW-M26, LW-M27 | each screen starts only when its backend package is on the launch base: designers need LW-M21 M-B and LW-M25 M-B, bank reconciliation LW-M25 M-C, recurring LW-M25 M-A, allocation LW-M21 M-D, purchasing/sales LW-M22, cheque LW-M23 M-C, FX after the 3.18 (c)-(f) contract is on the base (LW-M19 M-B is delivered here but not integrated), inter-branch LW-M23 M-F, cheque alerts after LW-M17 M-D (delivered here, not integrated); frontend packages (`npm ci --offline`) also unverified | assignment LW-M26/M27 Method | nothing built |
| N-13 | LW-M28, LW-M29 | LW-M28 needs P-13 (D-214 gates opened in a test composition, T-ACC-002/008); LW-M29 tasks start only on a lead instruction naming the task and its trigger; none recorded | assignment LW-M28/LW-M29 | nothing built |
| N-14 | LW-M18 M-A remainder | contracts/catalog notes/sealed-document batches for the NOT-complete 3.13 rows 8 and 10 are gated by OQ-A, D-471, D-529 and the 5k prerequisites (see CDF-ENUMERATION.md) | lw-m18/CDF-ENUMERATION.md line 29 | nothing built |

Frontend packages (`npm ci --offline`) are not verified yet; needed only for LW-M16/26/27 (FRONTEND-VALIDATION-REQUEST rules apply).

Information-only findings for Cloud or the owner are in `docs/evidence/lw-batch1/lw-m15/CLOUD-REQUESTS.md`.

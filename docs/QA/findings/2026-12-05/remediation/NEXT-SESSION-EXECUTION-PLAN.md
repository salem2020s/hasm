# Next-session execution plan (audit remediation)

Documentation only; nothing here is approved or started. The findings are auditor reading-only (no tests run); only F-120, F-121, F-221 have a validation report. Every defect package therefore STARTS with a failing regression test that reproduces the finding (that is the independent verification); a package whose test cannot reproduce it is closed as "not reproducible" and the finding is corrected in `AUDIT-SUMMARY.md`.

## Ground rules for the next session
- Resume per `docs/RESTART-HANDOFF.md` first (open PRs 525-529, WIP S1b with its migration 0054 / D-440 renumber). The audit work does NOT replace that backlog: merge the pending PRs first or run them in parallel slots.
- Standing policy: at most 3 agents concurrently including the lead unless the owner raises it that day; Sonnet for implementation, Opus for the independent review of accounting/security changes; independent full-diff review per PR; exact-head green CI; tests never weakened; protected files untouched without the owner instruction.
- Migrations: main is company 0053 / system 0044; S1b claims 0054; any package below needing a migration takes the next free number at merge time (0055+), allocated in `docs/INTEGRATION-STATUS.md`. A merged migration is permanent.
- Backend-only PRs skip the frontend `errorCodes.test.ts` (known gap): every new backend error code needs its AR/EN message in the same PR.
- Record routine decisions in `docs/DECISIONS.md`; owner decisions ONCE in the INTEGRATION-STATUS register (see `OWNER-DECISIONS-REQUIRED.md`).

## Work classes
**A. Immediate defect corrections (no owner decision; start with failing test)**
| Package | Findings | Effort | Migration | Notes |
|---|---|---|---|---|
| PKG-UX-01 | F-160 | XS | no | one-line regex + registry parity test |
| PKG-SEC-02 | F-371 | XS-S | no | set `last_edited_by` in SetPricesAsync/SaveHeaderAsync; live feature, do early |
| PKG-SEC-05 | F-100 (+ stocktake sites) | XS | no | uniform 404 |
| PKG-FIN-01 | F-330, F-331 | M | yes (trigger, 0055+) | exact-date rule for closing/opening reversals; default date server-side fixes the buttons; "before original" part waits for OD-FIN-A |
| PKG-FIN-02 | F-332 | S | no | block carry-forward on base residual |
| PKG-FIN-05a | F-333 | XS-S | no | refuse base-currency change once rates exist |
| PKG-FIN-07 | F-351, F-352 (diagnostics) | S-M | no | same-period repair rule; cancelled stock-reversal journal shows Failed |
| PKG-FIN-08a | F-310 | S | no | early refusal when the two rounding policies disagree |
| PKG-DOC-01 | F-161, F-221 snippet, F-415 | XS | no | doc line list in PERFORMANCE-TESTS-UX-PLAN / WINDOWS plan appendix B |
| PKG-WIN-01 | F-410, F-411, F-415, F-414 wording | XS | no | docs only; README-FIRST draft in WINDOWS plan appendix A |
| PKG-WIN-09 | F-202 | XS | no | OrdinalIgnoreCase |

**B. Needs verification/measurement before design is final**
PKG-PERF-00 (measurement harness) then PKG-PERF-01 (F-180), -02 (F-182), -03 (F-184), -04 (F-181); PKG-TEST-01 (F-141), PKG-TEST-02a-c (F-140, capped runtime: e2e-fullstack job ~40 min), PKG-SEC-08 (F-142), PKG-SEC-06 (F-240), PKG-SEC-07 (F-200, needs a real Windows run).

**C. Defect packages that wait for an owner decision (keep fail-closed/disabled meanwhile)**
PKG-FIN-06 (F-120, F-352 refusal: OD-FIN-B; the obligation-account guard and edit logging can ship under D-048), PKG-FIN-04 (F-121/F-350: guard is routine, reclassification is OD-FIN-C; sequence AFTER S1b), PKG-FIN-08b (OD-FIN-E), PKG-FIN-09 (F-311: OD-FIN-D), PKG-SEC-01 (F-370: Phase 1 no schema; Phase 2 migration = OD-SoD-3; rule choice OD-SoD-1), PKG-SEC-03 (F-390: OD-SoD-2/4), PKG-SEC-04 (F-391 = OD-ADM-1; F-392/F-393 routine), PKG-FIN-05b (quote currency on rates: later migration).

**D. Planned/roadmap features (keep in existing phases; add roadmap records only)**
F-221 admin UI (OD-UI-1), F-222, F-220, F-332 full FX (Phase 3.18), F-350 method conversion (Phase 3.8D), F-413 Windows service (Phase 4.5).

**E. Nonessential improvements**
F-183 (record only), F-313 (PKG-FIN-10), F-162 (PKG-UX-02), F-392/F-393 hardening, F-201/F-WIN-08 (protected files: owner instruction).

## Recommended sequence and parallelism
Wave 0 (day 1, three slots: lead + 2 Sonnet implementers; all small, mutually independent files):
 1. PKG-SEC-02 + PKG-SEC-05 (backend, one PR each or combined).  2. PKG-UX-01 + PKG-WIN-09 + PKG-DOC-01/WIN-01 (frontend/docs; separate PRs).  3. Start PKG-FIN-01 with Opus review lined up.
Wave 1 (after Wave 0 merges):
 - FIN-01 → FIN-03 (F-312; waits for FIN-01; never alongside PERF-02, same SQL).
 - In parallel with FIN-01: FIN-02, FIN-05a, FIN-08a (all service-level, different files) — at most two at once.
 - FIN-07 independent of FIN-01 (stock service files).
Wave 2: S1b merged → FIN-04; SEC-01 Phase 1 (after OD-SoD-1); WIN-02 → WIN-03 → WIN-04 → WIN-05 (sequential, same scripts; WIN-06 with WIN-05). PERF-00 may run any time in a spare slot (no production code).
Wave 3 (after owner answers): FIN-06, FIN-08b, FIN-09, SEC-01 Phase 2, SEC-03, SEC-04, UI-ACCESS slices.
Shared-file conflicts to avoid in parallel: `JournalService.cs` (FIN-01, FIN-06, SEC-01), `FiscalYearClosingService.cs` (FIN-01, FIN-02), `LedgerReportService.cs`/ledger SQL (FIN-03, PERF-02), `scripts/windows-preview/setup-*.ps1` (WIN-02..05), inventory accounting/costing mapping (FIN-04 vs S1b).

## Per-package gate checklist (every PR)
Failing reproduction test first; unit + PostgreSQL integration (+ concurrency test where the finding involves races); AR/EN error texts; INTEGRATION-STATUS/DECISIONS updates; independent Opus full-diff review for FIN-*/SEC-*; exact-head `verify-head`; no workflow/protected edits; for UI changes the visual/localization QA gates.

## What the owner must do to unblock Wave 3
Answer the items in `OWNER-DECISIONS-REQUIRED.md` (A-D, F). Items marked OD-PROT/OWNER-WIN-CI need one consolidated instruction for protected workflow files.

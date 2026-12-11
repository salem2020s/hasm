# Batch plan (Local-First batches of compatible phases, no fixed count; owner update 2026-12-10)

Proposal by the lead, grouped by dependency, accounting boundary, migration need and reviewability (not numerical order). Source: docs/ROADMAP.md rows, docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md, docs/PHASES-3.16-3.27-EXECUTION-PLAN.md (branch feature/plans-3.16-3.27). Owner-blocked parts are split out and stay fail-closed; they never hold a batch. Batches in the same Wave run in parallel (max five agents incl. lead); a later Wave starts when its dependencies are merged.

| Batch | Phases | Why together | Separate PR still required for | Wave |
|---|---|---|---|---|
| B1 Close-out commercial/cash | 3.13 remainder (S4d-8 R2-R7, O2 display), 3.14 remainder (PA-1,2,4,5,8; PA-3/PA-7 draft only) | same approval/posting seams; unblocks 3.16 | any migration (0067+: PA-3, S5-class), D-214/PR 736 activation | 1 |
| B2 Purchasing + attachments | 3.15 S5-S12, 3.12 remainder (quota/malware, retention) | purchasing documents use attachments; both mostly inert | S5 migration (exact-SQL authorization, PR 734) | 1 |
| B3 Inventory completion | 3.8C, 3.8D, 3.8E remainders | one costing/lot domain, independent of B1/B2 | revaluation/method change (Opus accounting review) | 1 |
| B4 Sales + AR/AP core | 3.16 (S1-S4), 3.17 P-FX, P-TERMS, R1, R2 | sales documents feed open items; shared read model | 3.16 S1 migration, 3.17 R3 allocation (Class B) | 2 (after B1) |
| B5 Settlement accounting | 3.17 R3-R6 + Block B, 3.18 FX, 3.19 Cheques | allocation, FX and cheque lifecycle share one ledger boundary | each posting slice: Opus Critical review, own PR if large | 3 (after B4) |
| B6 Cash/bank follow-ups | 3.20 Bank reconciliation, 3.21 Recurring, 3.22 Inter-branch | all consume 3.17 open items, independent files | 3.22 posting migration | 3 |
| B7 Reporting | 3.23 operational reports, 3.24 multi-company, 3.25 report designer | read models/UI over finished ledgers; no posting | none expected | 4 |
| B8 Documents + legacy | 3.26 print designer, 3.27 opening balances (blocked: R5-OD3..OD5) | 3.27 split out until owner answers; 3.26 proceeds alone | 3.27 always its own PR | 4 |
| B9 Platform trust | 4.1 S5-S8, 4.2 licensing (S0/S1 design and pure verifier start now; S2-S6 after 3.17; docs/PHASE-4.2.md), 4.3 slice 7/cutover | identity, license and backup share security boundaries | licensing/migrations (4.2 S2 system, S3 company: exact-SQL authorization), security fixes | 2 (4.2 S2+ after B4) |
| B10 Delivery | 4.4 signed updates, 4.5 installer E2-E11, 4.6 diagnostics (S1 redaction, S3 audit export start now; docs/PHASE-4.6.md), 4.7 offline drafts (S0-S2 backend start now, S3-S4 Codex; docs/PHASE-4.7.md) | packaging/ops, no accounting | signing/release actions (owner) | 3 (4.6 S1/S3, 4.7 S0-S2 may start earlier) |
| B11 Finish | 4.8, 5.1, 5.2, 5.3 | verification and acceptance, need everything | 5.3 acceptance is owner-reserved | 5 |

Completion criteria per batch: docs/SESSION-ROTATION.md section 18 item 2. Metrics per batch: docs/WORKFLOW-METRICS.md. Class A/B migration marks and slot order: see the execution plan; the owner's SQL authorization remains required for every migration.

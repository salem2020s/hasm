# Batch 0 Supplement — Dependency unlock matrix (143 baseline tasks)

Snapshot: 2026-12-15, Cloud integration commit c4b3ac94b99bc8a87a6807b0433eef14dd2e7aed. Prepared by ChatGPT for owner review. Documentation only; no authorization, production activation, protected change, new migration, professional opinion or test result is asserted. The canonical register, recorded owner decisions and stricter binding conditions prevail. Never treat this supplement as a new authority or override. Later exact-head records supersede this snapshot.

Source: [docs/strategy/REMAINING-WORK-INVENTORY.md](https://github.com/salem2020s/hasm/blob/c4b3ac94b99bc8a87a6807b0433eef14dd2e7aed/docs/strategy/REMAINING-WORK-INVENTORY.md). Baseline rows are historical, NOT current completion claims. This is a complete index of the 143 inventory rows, not a fresh code audit of each. Use the actual integration tree and Local STATE/NEEDS to verify execution status before assignment. Q references are extracted literally; ranges and DP/OD references require reading the source row. No dependency is silently cleared.

| Task | Baseline state | Dependencies | Decisions / questions (source field) | Owner requirement | Routing |
|---|---|---|---|---|---|
| T-CDF-001 | 7 tech-blocked | none | Q-CDF-006 (OQ-A/D-471/ODP-10 re-confirmation); Q-ACC-013 (D-527) | Y: 5k exact-body review | Check live prerequisites; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-CDF-002 | 7 tech-blocked | CDF-001:F | Q-CDF-008 (activation criteria) | Y: activation instruction | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-CDF-003 | 8 owner-blocked | CDF-001:A | Q-ACC-015 - V-12 mechanism (D-471, P1-3); Q-TAX-002 (rounding policy) | Y: mechanism choice | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-CDF-004 | 6 startable | none | Q-CDF-015, Q-CDF-013 - NC S8 scope (OWNER-2026-12-11-NOTIFICATION-CENTER needs_review) | N | Check live prerequisites; execute only dependency-ready scope |
| T-CDF-005 | 6 startable | none | Q-CDF-001, Q-CDF-002, Q-CDF-003 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-CDF-006 | 7 tech-blocked | CDF-002:ACT, PUR-002:F, SAL-003:F | Q-SAL-001 (Q-S11 activation of quotation/order); Q-PUR-012 | Y: activation instruction | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-001 | 2 wired-gated | CASH-002:F | DP-11; Q-ACC-001 (staged activation order) | Y: explicit activation instruction | Check live prerequisites; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-ACC-002 | 2 wired-gated | CDF-002:ACT, ACC-001:ACT | DP-11 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-003 | 3 inert/unwired | PUR-002:ACT, ACC-002:ACT | DP-11; DP-07 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-004 | 3 inert/unwired | SAL-003:ACT, ACC-002:ACT | DP-11 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-005 | 3 inert/unwired | AR-002:ACT, ACC-001:ACT | DP-11 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-006 | 3 inert/unwired | CASH-004:ACT | DP-11; DP-22 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-007 | 3 inert/unwired | AR-006:ACT | DP-11; DP-07 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-008 | 7 tech-blocked | ACC-001:ACT, ACC-007:ACT | DP-11 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ACC-009 | 8 owner-blocked | none | DP-22; Q-ACC-017, Q-ACC-016 (specialist and sources) | Y: owner arranges specialist | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-ACC-010 | 6 startable | none | Q-SEC-003, Q-SEC-009 (D-600 retention basis); DP-25 | Y: activation | Check live prerequisites; individual authorization where applicable; collect evidence; preserve gate; execute only dependency-ready scope |
| T-INV-001 | 8 owner-blocked | none | DP-08; Q-INV-001 (OQ-1 mapping shape) | Y: OQ-1 answer | Check live prerequisites; collect evidence; execute only dependency-ready scope |
| T-INV-002 | 7 tech-blocked | SAL-002:F, SAL-004:F | Q-INV-003 - OQ-5 (lead decision) | N | Check live prerequisites; execute only dependency-ready scope |
| T-INV-003 | 6 startable | none | Q-INV-005, Q-INV-006, Q-INV-002 (D-257 contract) | Y: schema if any | Check live prerequisites; prepare exact migration; collect evidence; execute only dependency-ready scope |
| T-INV-004 | 2 wired-gated | ACC-002:ACT | DP-11 | Y: activation | Check live prerequisites; execute only dependency-ready scope |
| T-INV-005 | 8 owner-blocked | none | DP-09; Q-INV-010 - journal writer contract (D-214) | Y: contract | Check live prerequisites; execute only dependency-ready scope |
| T-INV-006 | 7 tech-blocked | INV-005:T | DP-09 | N | Check live prerequisites; execute only dependency-ready scope |
| T-INV-007 | 7 tech-blocked | INV-005:T, INV-006:T | DP-09; Q-INV-007, Q-INV-008 (runtime INSERT grant) | Y: grant, activation | Check live prerequisites; prepare exact migration; individual authorization where applicable; execute only dependency-ready scope |
| T-INV-008 | 8 owner-blocked | INV-007:F | DP-09; Q-INV-008 (RQ-1..16) | Y | Check live prerequisites; execute only dependency-ready scope |
| T-INV-009 | 8 owner-blocked | INV-007:F, SEC-001:S | DP-09; DP-20 | Y: protected diff | Check live prerequisites; execute only dependency-ready scope |
| T-INV-010 | 7 tech-blocked | ACC-002:A | Q-INV-015 | N | Check live prerequisites; execute only dependency-ready scope |
| T-PUR-001 | 5 in progress | none | DP-06; DP-15; Q-PUR-001, Q-PUR-002, Q-PUR-003, Q-PUR-004, Q-PUR-005, Q-PUR-006, Q-PUR-007, Q-PUR-008 (Q-CP4a-1..7) | Y: exact-SQL hash | Check live prerequisites; prepare exact migration; individual authorization where applicable; collect evidence; preserve gate; execute only dependency-ready scope |
| T-PUR-002 | 7 tech-blocked | PUR-001:D, TAX-001:A | DP-06; DP-07; Q-PUR-009, Q-PUR-010, Q-PUR-011, Q-PUR-013 | Y: policies | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-TAX-001 | 8 owner-blocked | none | DP-06 Q-CP4a-6; DP-22; Q-TAX-001, Q-TAX-002 | Y: evidence | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-SAL-001 | 7 tech-blocked | PUR-001:F, CDF-005:F | Q-SAL-001 (Q-S11/S13/S14); Q-SAL-009 (Q-PT-1..5) | Y: decisions | Check live prerequisites; execute only dependency-ready scope |
| T-SAL-002 | 7 tech-blocked | SAL-001:F | Q-SAL-007, Q-SAL-008 | N | Check live prerequisites; execute only dependency-ready scope |
| T-SAL-003 | 7 tech-blocked | SAL-001:F | Q-SAL-001 (Q-S11) | Y | Check live prerequisites; execute only dependency-ready scope |
| T-SAL-004 | 8 owner-blocked (R-1, Q-SAL-004) | SAL-001:F | Q-SAL-004 (D3 APPROVED by the owner 2026-12-14, D-634: tracked-item sales, deliveries and returns are in Release 1; the D-530 refusal is an interim restriction) | Y: activation gates and per-company activation (not the scope) | Check live prerequisites; collect evidence; execute only dependency-ready scope |
| T-AR-001 | 6 startable | ADM-001:Q | DP-01; Q-AR-002 (allocation codes) | Y: codes | Check live prerequisites; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-AR-002 | 7 tech-blocked | AR-001:F, FX-001:D | DP-11; Q-AR-001, Q-AR-004 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-AR-003 | 6 startable | SAL-001:F | Q-AR-006, Q-AR-009 (Q-PT-4) | Y | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-AR-004 | 6 startable | none | Q-AR-005, Q-AR-006 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-AR-005 | 8 owner-blocked | none | DP-07; Q-ACC-009 (P11 status) | Y | Check live prerequisites; execute only dependency-ready scope |
| T-AR-006 | 7 tech-blocked | AR-005:A | DP-11 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-AR-007 | 7 tech-blocked | AR-005:F | Q-ACC-010, Q-ACC-011 | N | Check live prerequisites; collect evidence; execute only dependency-ready scope |
| T-FX-001 | 6 startable | none | Q-FX-002, Q-FX-009 - rate source evidence (Q-FX-1..3 answered 2026-12-11 per ODR-2026-12-13); DP-22 | Y: exact SQL | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-FX-002 | 7 tech-blocked | FX-001:D, AR-002:A | Q-FX-007 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-FX-003 | 7 tech-blocked | FX-002:A | Q-FX-004, Q-FX-005 | Y | Check live prerequisites; collect evidence; execute only dependency-ready scope |
| T-FX-004 | 7 tech-blocked | FX-003:A | Q-FX-011, Q-ACC-021 | Y | Check live prerequisites; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-CASH-001 | 6 startable | none | Q-CASH-002 (PA-3 authorization) | Y: exact SQL | Check live prerequisites; prepare exact migration; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-CASH-002 | 6 startable | CASH-001:D | Q-CASH-001 (PA-1/4/8) | Y: PA owner items | Check live prerequisites; execute only dependency-ready scope |
| T-CASH-003 | 6 startable | AR-003:F | Q-CASH-007 (Q-CHQ-4 permission codes) | Y: codes | Check live prerequisites; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-CASH-004 | 8 owner-blocked | CASH-003:F | DP-22; Q-CASH-009, Q-ACC-016 (R-01) | Y: evidence | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-CASH-005 | 3 inert/unwired | CASH-003:F, CASH-008:D | Q-CASH-004, Q-CASH-005, Q-CASH-006, Q-CASH-007 | Y | Check live prerequisites; individual authorization where applicable; collect evidence; preserve gate; execute only dependency-ready scope |
| T-CASH-006 | 7 tech-blocked | CASH-007:T | DP-02 N-320-2..5; Q-CASH-012, Q-CASH-011 (V-37) | Y: 0074 activation | Check live prerequisites; prepare exact migration; preserve gate; execute only dependency-ready scope |
| T-CASH-007 | 2 wired-gated | ADM-001:Q | DP-02 | Y | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-CASH-008 | 8 owner-blocked (exact-hash authorization) | ADM-002:D | Q-CASH-004, Q-CASH-005 (RP-04 practice/legal validation), Q-CASH-006 (stop-payment legality, PROF) | Y: exact SQL hashes | Check live prerequisites; prepare exact migration; collect evidence; execute only dependency-ready scope |
| T-MIG-001 | 6 startable | none | DP-04; DP-05; DP-14 | Y: OQ-1/2 + exact SQL | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-MIG-002 | 8 owner-blocked | MIG-001:D | DP-05 | Y | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-MIG-003 | 8 owner-blocked | MIG-002:F, AR-002:A | DP-04; Q-MIG-004, Q-MIG-001 (D-578) | Y | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-MIG-004 | 8 owner-blocked | MIG-002:F | Q-MIG-004, Q-MIG-006 (D-578) | Y | Check live prerequisites; collect evidence; execute only dependency-ready scope |
| T-MIG-005 | 7 tech-blocked | MIG-002:F | Q-MIG-004 | N | Check live prerequisites; execute only dependency-ready scope |
| T-MIG-006 | 7 tech-blocked | MIG-002:F, ACC-010:F | Q-MIG-004, Q-SEC-003 | Y | Check live prerequisites; prepare exact migration; collect evidence; preserve gate; execute only dependency-ready scope |
| T-MIG-007 | 7 tech-blocked | LIC-003:F | Q-LIC-007 | N | Check live prerequisites; execute only dependency-ready scope |
| T-MIG-008 | 8 owner-blocked | MIG-003:F, MIG-004:F, MIG-005:F, MIG-006:F, MIG-007:F | DP-11; Q-MIG-009, Q-MIG-008 | Y | Check live prerequisites; individual authorization where applicable; execute only dependency-ready scope |
| T-MIG-009 | 3 inert/unwired | MIG-002:F | DP-05 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-ADM-001 | 8 owner-blocked | none | DP-01; DP-02; DP-03; DP-05 | Y: per-code decisions + preset hash | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-ADM-002 | 8 owner-blocked | none | DP-12; DP-13; DP-14; DP-15; DP-16; DP-17 | Y: each hash | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-ADM-003 | 7 tech-blocked | ADM-001:Q | DP-01 | N | Check live prerequisites; execute only dependency-ready scope |
| T-ADM-007 | 4 complete (MERGED, see RECONCILIATION-LOG C-01) | none | none | N | Check live prerequisites; execute only dependency-ready scope |
| T-ADM-008 | 4 complete-unmerged | none | Q-ADM-011 | Y: owner Windows/WSL run | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-ADM-004 | 6 startable | none | DP-24 n/a | N | Check live prerequisites; execute only dependency-ready scope |
| T-ADM-005 | 6 startable | none | Q-ADM-006, Q-ADM-007 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-ADM-006 | 2 wired-gated | WIN-002:T | Q-ADM-006, Q-ADM-007 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-RPT-001 | 7 tech-blocked | AR-004:F, SAL-001:F | Q-RPT-001 | N | Check live prerequisites; execute only dependency-ready scope |
| T-RPT-002 | 6 startable | none | Q-RPT-001, Q-RPT-002 | N | Check live prerequisites; execute only dependency-ready scope |
| T-RPT-003 | 2 wired-gated | ADM-001:Q | DP-02; DP-03 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-RPT-004 | 8 owner-blocked | ADM-001:Q | DP-01 | Y: DP-01 codes | Check live prerequisites; execute only dependency-ready scope |
| T-RPT-005 | 8 owner-blocked | FX-001:F | Q-FX-008; Q-RPT-009 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-RPT-006 | 7 tech-blocked | ADM-001:Q, ADM-002:D | DP-03; DP-17 | Y: exact SQL | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-RPT-007 | 8 owner-blocked (D1 decided 2026-12-14; target conditional on specialist confirmation of IAS 8 applicability, V-13) | RPT-001:F, RPT-002:F, ACC-009:Q | Q-ACC-004 (R-1) | Y: V-13 specialist confirmation | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-PRT-001 | 7 tech-blocked | ADM-001:Q | DP-02 N-326; Q-PRT-001, Q-PRT-005, Q-PRT-007 | Y | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-PRT-002 | 6 startable | ADM-002:D | DP-02 N-321-1/2; DP-17; Q-CDF-010, Q-CDF-011, Q-CDF-012 (AR-34) | Y: exact SQL | Check live prerequisites; prepare exact migration; collect evidence; execute only dependency-ready scope |
| T-PRT-003 | 7 tech-blocked | PRT-001:P | Q-RPT-006, Q-RPT-007 | N | Check live prerequisites; individual authorization where applicable; execute only dependency-ready scope |
| T-QA-001 | 6 startable | RPT-004:T | Q-QA-004 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-QA-002 | 7 tech-blocked | ACC-008:V | Q-QA-004 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-QA-003 | 7 tech-blocked | none | Q-QA-004 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-QA-004 | 6 startable | QA-005:T, ACC-004:V | DP-24 | Y: environment | Check live prerequisites; execute only dependency-ready scope |
| T-QA-005 | 6 startable | none | Q-QA-004 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-QA-006 | 7 tech-blocked | BKP-001:V | Q-QA-004 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-QA-007 | 7 tech-blocked | WIN-005:F, LIC-003:F, ADM-004:F | Q-QA-005 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-QA-008 | 6 startable | none | Q-QA-003 | N | Check live prerequisites; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-QA-009 | 7 tech-blocked | QA-007:F, SEC-002:V, ACC-008:V, QA-001:V, QA-002:V, QA-003:V, QA-006:V, QA-004:V, QA-008:V, WIN-009:V, LNX-006:V, ACC-009:V, BKP-003:V, QA-011:V | DP-22; DP-25 | Y: final acceptance | Check live prerequisites; execute only dependency-ready scope |
| T-QA-010 | 7 tech-blocked | none | Q-QA-003 | N | Check live prerequisites; individual authorization where applicable; preserve gate; execute only dependency-ready scope |
| T-QA-011 | 8 owner-blocked | UI-001:V | Q-UI-001, Q-UI-002, Q-QA-008 | Y: owner/humans | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-IDN-001 | 8 owner-blocked | ADM-002:D, SEC-001:S | DP-12; Q-IDN-001 (S5 option) | Y: DP-12 + exact SQL + protected diff | Check live prerequisites; prepare exact migration; individual authorization where applicable; execute only dependency-ready scope |
| T-IDN-002 | 6 startable | none | Q-IDN-005 | N | Check live prerequisites; execute only dependency-ready scope |
| T-IDN-003 | 6 startable | none | Q-IDN-005, Q-SEC-007 | N | Check live prerequisites; execute only dependency-ready scope |
| T-IDN-004 | 6 startable | none | Q-BKP-002, Q-SEC-007 | N | Check live prerequisites; individual authorization where applicable; execute only dependency-ready scope |
| T-IDN-005 | out of Release 1 (D-080 (7)); DO NOT START unless the owner reverses Q-IDN-003 | none | Q-IDN-003 (AD in Release 1 scope?) | N (decided, D-080) | OUT OF R1; do not start |
| T-IDN-006 | 2 wired-gated | ADM-002:D | DP-12 D-3/D-597 | Y: exact GRANT | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-SEC-001 | 8 owner-blocked | none | DP-20 | Y: protected diffs, label | Check live prerequisites; execute only dependency-ready scope |
| T-SEC-002 | 7 tech-blocked | LIC-001:S, LIC-006:S, IDN-001:S, ACC-008:V | Q-QA-009 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-SEC-003 | 2 wired-gated | WIN-006:T | Q-QA-009, Q-SEC-005 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-SEC-004 | 8 owner-blocked | none | DP-25 | Y: owner | Check live prerequisites; execute only dependency-ready scope |
| T-SEC-005 | 6 startable | none | Q-SEC-001, Q-SEC-002 | N | Check live prerequisites; individual authorization where applicable; collect evidence; preserve gate; execute only dependency-ready scope |
| T-SEC-006 | 8 owner-blocked | none | DP-18 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-LIC-001 | 6 startable | none | DP-13; DP-21 | N | Check live prerequisites; execute only dependency-ready scope |
| T-LIC-002 | 8 owner-blocked | LIC-001:S, ADM-002:D | DP-13 | Y: exact SQL | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-LIC-003 | 7 tech-blocked | LIC-002:D, ACC-001:F | DP-10; DP-13 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-LIC-004 | 8 owner-blocked | none | DP-21 | Y: hosting+custody | Check live prerequisites; execute only dependency-ready scope |
| T-LIC-005 | 7 tech-blocked | LIC-003:F | Q-LIC-008 | N | Check live prerequisites; execute only dependency-ready scope |
| T-LIC-006 | 3 inert/unwired | LIC-001:S | DP-19 | Y: protected workflow patches | Check live prerequisites; execute only dependency-ready scope |
| T-BKP-001 | 3 inert/unwired | ADM-002:D | DP-16; DP-25 | Y: exact SQL + activation | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-BKP-002 | 3 inert/unwired | IDN-001:F | DP-16; DP-25 | Y | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-BKP-003 | 2 wired-gated | BKP-001:V, WIN-009:V | DP-25 | Y: REL-ACC | Check live prerequisites; execute only dependency-ready scope |
| T-UPD-001 | 8 owner-blocked | none | DP-21 | Y: key custody | Check live prerequisites; execute only dependency-ready scope |
| T-UPD-002 | 7 tech-blocked | WIN-005:T | Q-UPD-004 | N | Check live prerequisites; execute only dependency-ready scope |
| T-UPD-003 | 7 tech-blocked | UPD-002:P | Q-UPD-003, Q-UPD-004 | N | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-WIN-001 | 6 startable | WIN-010:Q | DP-23; Q-WIN-002, Q-SEC-007 | Y: E4-S1 answers | Check live prerequisites; individual authorization where applicable; execute only dependency-ready scope |
| T-WIN-002 | 7 tech-blocked | WIN-001:F | DP-23 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-WIN-003 | 7 tech-blocked | WIN-002:F | DP-23 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-WIN-004 | 7 tech-blocked | WIN-002:F, LIC-003:F | Q-WIN-003 | N | Check live prerequisites; execute only dependency-ready scope |
| T-WIN-005 | 7 tech-blocked | UPD-001:F, WIN-003:F | DP-21; DP-23 | Y: certificate | Check live prerequisites; execute only dependency-ready scope |
| T-WIN-006 | 3 inert/unwired | WIN-002:F | DP-23 | N | Check live prerequisites; execute only dependency-ready scope |
| T-WIN-007 | 6 startable | none | Q-DSK-002 | N | Check live prerequisites; execute only dependency-ready scope |
| T-WIN-008 | 4 complete-unmerged | SEC-006:ACT | DP-18 | Y: DP-18 hash + owner Windows run | Check live prerequisites; execute only dependency-ready scope |
| T-WIN-009 | 8 owner-blocked | WIN-005:V, WIN-008:V | DP-24; Q-WIN-005 | Y: owner VM | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-WIN-011 | 7 tech-blocked | WIN-003:F, WIN-006:F | DP-23; Q-WIN-004, Q-WIN-005 (server models scope) | Y | Check live prerequisites; preserve gate; execute only dependency-ready scope |
| T-WIN-010 | 8 owner-blocked | none | DP-23 | Y | Check live prerequisites; execute only dependency-ready scope |
| T-LNX-001 | 6 startable (implementation scope accepted: Q-LNX-001/002, R3; T-LNX-006 environment stays an owner item) | none | DP-24; Q-LNX-001 (scope) | N | Check live prerequisites; execute only dependency-ready scope |
| T-LNX-002 | 6 startable | LNX-001:F | Q-LNX-002, Q-SEC-005, Q-SEC-006 | N | Check live prerequisites; execute only dependency-ready scope |
| T-LNX-003 | 6 startable | LNX-001:F | Q-LNX-003 | N | Check live prerequisites; execute only dependency-ready scope |
| T-LNX-004 | 6 startable | LNX-001:F | Q-LNX-004, Q-BKP-005 | N | Check live prerequisites; execute only dependency-ready scope |
| T-LNX-005 | 7 tech-blocked | LNX-002:F, UPD-002:F | Q-LNX-002, Q-LNX-003 | N | Check live prerequisites; execute only dependency-ready scope |
| T-LNX-006 | 8 owner-blocked | LNX-005:V | DP-24 | Y: environment | Check live prerequisites; execute only dependency-ready scope |
| T-DSK-001 | 7 tech-blocked | AR-002:F, ADM-002:D | Q-DSK-001 (4.7-Q1) | Y | Check live prerequisites; prepare exact migration; execute only dependency-ready scope |
| T-DSK-002 | 7 tech-blocked | DSK-001:P | Q-DSK-001 | N | Check live prerequisites; execute only dependency-ready scope |
| T-DSK-003 | 7 tech-blocked | DSK-002:F | Q-DSK-001 | N | Check live prerequisites; execute only dependency-ready scope |
| T-UI-001 | 6 startable | none | Q-UI-005 (CV-REF baseline status) | Y: pins via owner label | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-UI-002 | 7 tech-blocked | RPT-004:FB, RPT-001:FB, UI-009:F | Q-RPT-001, Q-UI-001 | N | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-UI-003 | 7 tech-blocked | RPT-006:FB, PRT-001:FB, UI-009:F | Q-RPT-007, Q-UI-001 | N | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-UI-004 | 7 tech-blocked | CASH-006:FB, PRT-002:FB, AR-001:FB, UI-009:F | Q-CASH-010, Q-UI-001 | N | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-UI-005 | 7 tech-blocked | PUR-002:FB, SAL-003:FB, CASH-005:FB, UI-009:F, SAL-004:FB | Q-SAL-001, Q-UI-001 | N | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-UI-006 | 7 tech-blocked | FX-003:FB, CASH-004:FB, AR-007:FB, UI-009:F | Q-FX-008, Q-UI-001 | N | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-UI-007 | 7 tech-blocked | LIC-003:FB, UPD-003:FB, IDN-006:FB, MIG-008:FB, UI-009:F | Q-LIC-005, Q-UI-001 | N | Check live prerequisites; collect evidence; preserve gate; execute only dependency-ready scope |
| T-UI-008 | 7 tech-blocked | UI-009:F, ADM-001:FB | Sitting A (preset content); D-254; D-096 | Y: preset content (Sitting A) | Check live prerequisites; execute only dependency-ready scope |
| T-UI-009 | 6 startable | none | none | N | Check live prerequisites; execute only dependency-ready scope |

## Immediate Local blocker routing (from owner-provided transcript ending 53594e6b7; later local state not accessible)
| Item | Required action | Responsibility |
|---|---|---|
| N-15 / M22 | S6 clearing register generated, reviewed, validated and authorized; isolated portions per named amendments only | Cloud / owner exact bytes |
| N-18 / M16 | Document movement group fields derived from actual endpoint/DTO, contract plus fixtures | Cloud |
| N-19 / M27 | Shared notification shell, permission-scoped counts, no leaked detail | Cloud |
| N-20 / M26 | Verify SP packages and gated contracts; designer/recurring/reconciliation UI prerequisites | Cloud |
| N-21 / M28–29 | Existing D214 test-only composition, exact supported gates; do not confuse test-only with production | Local / Cloud |
| N-22, N-25, N-26 | Recheck genuinely executable ports vs missing prerequisites; no scope expansion | Local / lead |
| N-23 / M24 | Stage/history schema and earlier settlement prerequisites; no invented schema | Cloud |
| N-24 / M25 | Recurring persistence, close/reopen and FX contracts; latest integration not necessarily in V2 | Cloud |
| Frontend failures | Intake Local text/error-code registries, independently reproduce timeout | Cloud |

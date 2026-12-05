# Remediation index (audit 2026-12-05)

Documentation-only planning. Nothing is approved or implemented. Findings are auditor reading-only and unvalidated except F-120/F-121/F-221 (V-files, reading only). Authoritative classification and totals: `CONSOLIDATION.md` (45 findings: 2 High / 28 Medium / 15 Low after F-221 lowered; 26 confirmed defects, 6 suspected, 13 improvements).

## Documents
| File | Content |
|---|---|
| `CONSOLIDATION.md` | all findings: corrected class, roadmap/SRS/decision cross-references, 12 root-cause clusters, summary discrepancies, spot-check results |
| `FINANCIAL-INTEGRITY-PLAN.md` | PKG-FIN-01..10 (F-330/331/332/333/310/311/312/313/120/121/350/351/352) |
| `SECURITY-AND-PERMISSIONS-PLAN.md` | PKG-SEC-01..08, PKG-DOC-01, PKG-UI-ACCESS (F-370/371/390/391/392/393/100/240/221/200/142) |
| `WINDOWS-ONBOARDING-PLAN.md` | PKG-WIN-01..09 + unified launcher design, error catalogue, appendices with draft docs text (F-410..416, 200, 201, 202) |
| `PERFORMANCE-TESTS-UX-PLAN.md` | PKG-UX-01..04, PKG-DOC-01, PKG-TEST-01/02, PKG-PERF-00..05 (F-140/141/160/161/162/180-184/220/222) |
| `NEXT-SESSION-EXECUTION-PLAN.md` | classes (immediate / verify first / owner-blocked / roadmap / nonessential), waves, parallelism and conflict map |
| `OWNER-DECISIONS-REQUIRED.md` | all open decisions with recommendations (none approved) |

## Finding → package → class
Class: IMM = immediate correction (start with failing test); VER = verify/measure first; OWN = blocked on owner decision; ROAD = stays in existing roadmap phase; IMP = nonessential. Effort in parentheses.
| Finding | Package | Class | Effort | Priority |
|---|---|---|---|---|
| F-330 | PKG-FIN-01 | IMM (+OWN for "before original": OD-FIN-A) | M | 1 |
| F-331 | PKG-FIN-01 | IMM | M | 1 |
| F-410 | PKG-WIN-01 (docs), PKG-WIN-05 (launcher) | IMM | XS / L | 1 (owner friction today) |
| F-371 | PKG-SEC-02 | IMM | XS-S | 1 (feature is live) |
| F-312 | PKG-FIN-03 | IMM after FIN-01 | S | 2 |
| F-332 | PKG-FIN-02 | IMM (ROAD for full FX, 3.18) | S | 2 |
| F-333 | PKG-FIN-05a (+05b later) | IMM | XS-S / M | 2 |
| F-351, F-352 diagnostics | PKG-FIN-07 | IMM | S-M | 2 |
| F-310 | PKG-FIN-08a (+08b OWN: OD-FIN-E) | IMM | S | 2 |
| F-121, F-350 | PKG-FIN-04 | IMM guard (reclassification OWN: OD-FIN-C); after S1b; F-350 partly ROAD 3.8D | M | 2 |
| F-120, F-352 refusal | PKG-FIN-06 | OWN (OD-FIN-B); obligation-account guard + edit logging IMM | M | 2 |
| F-370 | PKG-SEC-01 | Phase 1 IMM (rule per OD-SoD-1), Phase 2 OWN (OD-SoD-3 migration) | M | 2 |
| F-390 | PKG-SEC-03 | OWN (OD-SoD-2/4) | M | 3 |
| F-311 | PKG-FIN-09 | OWN (OD-FIN-D) | M | 3 |
| F-411, F-412 | PKG-WIN-02, -04 | IMM (known partly Phase 4.5) | M each | 2 |
| F-413, F-414 | PKG-WIN-03 | IMM preview tooling; service hosting ROAD 4.5 | M-L | 3 |
| F-415 | PKG-WIN-01, -06 | IMM docs | XS / S-M | 2 |
| F-416 | PKG-WIN-05 | proposal (bundles F-410..415; not a separate defect) | L | 3 |
| F-221 | PKG-DOC-01 snippet (IMM), PKG-UI-ACCESS (OWN: OD-UI-1, ROAD) | ROAD | XS / L-XL | 3 |
| F-222, F-220 | PKG-UX-03, PKG-UX-04 | ROAD (needs roadmap placement) | S / M | 3 |
| F-160 | PKG-UX-01 | IMM | XS | 1 (trivial) |
| F-161 | PKG-DOC-01 | IMM docs | XS | 2 |
| F-162 | PKG-UX-02 | IMP | XS-S | 4 |
| F-100 | PKG-SEC-05 | IMM (wider: stocktake sites too) | XS | 3 |
| F-240 | PKG-SEC-06 | VER | S | 4 |
| F-200 | PKG-SEC-07 / PKG-WIN-07 | VER (needs Windows run); fail closed | S | 3 |
| F-142 | PKG-SEC-08 | VER (tests only) | M | 4 |
| F-140, F-141 | PKG-TEST-02a-c, PKG-TEST-01 | VER (tests; capped runtime) | L / S | 3 |
| F-180 | PKG-PERF-01 | VER → IMM | M | 3 |
| F-181 | PKG-PERF-04 | OWN (OD-PERF-2) after measuring | M | 4 |
| F-182, F-184 | PKG-PERF-02, -03 | VER (measure first; OD-PERF-1 for index) | M | 4 |
| F-183 | PKG-PERF-05 | IMP (record only) | XS | 5 |
| F-313 | PKG-FIN-10 | IMP | S | 4 |
| F-391 | PKG-SEC-04 | OWN (OD-ADM-1) | S | 3 |
| F-392, F-393 | PKG-SEC-04 | IMM/IMP hardening | S | 4 |
| F-201 | PKG-WIN-08 | OWN (protected workflows: OD-PROT-1) | XS | 4 |
| F-202 | PKG-WIN-09 | IMM | XS | 4 |

## Honest limits
No test, build or benchmark was run by any auditor or planner; no Windows machine was available; `pwsh` absent in the audit environment. Effort sizes are planning estimates. The "Priority" column is the lead's suggestion for the next lead session to confirm, not an owner decision.

# LB-MASTER-02-FULL cost estimate (Cloud preparation, 2026-12-16)

PLANNING ESTIMATE, NOT A LIMIT. Local cannot see its own spend; only the owner console shows it. Planning target given by the owner: about USD 15-17.

## 1. Facts used (repository evidence or the lead's brief)
| fact | value | source |
|---|---|---|
| LB-MASTER-01C Part A (A1-A9 plus wiring request) | USD 3.6229 session cost at S1 | lead brief; S1 handover (Part A items 10, full unit run 7821, PostgreSQL 11 + 7 + 4 facts) |
| earlier cumulative Local cost (owner console) | 13.69 (initial MASTER-01, about 46 slices incl. SQL stores and 6 PostgreSQL classes), 15.84, 19.40, 21.61 | `docs/local-worker/next-b/LB-MASTER-01C-ASSIGNMENT.md` section 4.9 |
| increments of the correction rounds | about 2.15, 3.56, 2.21 | same |
| Part A + Part B total (owner message) | USD 5.9096, so Part B (3 small unit adapter slices) cost about USD 2.29, about 0.76 per slice | owner message 2026-12-16 |

Derived: the initial delivery cost about USD 0.30 per slice (fresh builds, many PostgreSQL classes); Part A cost about USD 0.36 per item including two PostgreSQL-heavy items (A1, A7).

## 2. Cost per slice class (calibrated on Part A; ranges, not points)
| class | meaning | range USD | count here |
|---|---|---|---|
| S | one small adapter or seam, 5-8 unit tests, one mutation proof; or the evidence slice | 0.20-0.40 | 6 (REC-01a, REC-02, PUR-06, SAL-01, SAL-02, QA-08) |
| M | one production component with several sources, or one PostgreSQL class of 4-8 facts with strict gate and fix-and-rerun | 0.35-0.60 | 21 |
| L | PostgreSQL class with a heavy fixture (real CommercialDocumentService, real producers and exporters) or a production component with an unproven source | 0.55-0.95 | 5 (PUR-01a, REC-05, RPT-05, PUR-07, SAL-07) |
| per-phase upkeep | STATE/NEEDS/PROGRESS/METRICS, reading each phase's sources once | 0.10-0.20 x 7 | 0.7-1.4 |

Total: slices 11.3-19.75 plus upkeep 0.7-1.4 = **USD 12.0-21.2, central about 16.2**. The central value lands in the owner's 15-17 target as a result of the sizing, not as an adjustment to it. NOT included: review-correction rounds (history 2.2-3.6 each) and any work beyond the 32 slices.

Back-test on Part A with the same classes (A1, A7 = L; A6, A8, A9 = M; A2, A3, A4, A5, wiring = S): 3.15-5.70 against the actual 3.62, the lower third of the range. One data point: it shows the classes are not set too low; it does not prove they are right.

## 3. By stage
| stage | slices | range | central |
|---|---|---|---|
| 1 production + unit tests | 12 (5 S, 6 M, 1 L) | 4.0-7.2 incl. upkeep share | about 5.5 |
| 2 PostgreSQL compositions | 12 (8 M, 4 L) | 5.0-8.6 | about 6.8 |
| 3 invariants and evidence | 8 (7 M, 1 S) | 2.7-4.6 | about 3.6 |
| upkeep (all phases) | 7 | 0.7-1.4 | about 1.0 |

S1 (mandatory) falls after Stage 1 plus M2-RPT-05: cumulative about 6-8 for this package, so the owner decides with measured PostgreSQL fixture cost before the larger Stage 2 and 3 spend.

## 3b. Owner update: target USD 13-15 (remaining balance about 17.55)
Part B is a new data point: three small pure-unit adapters cost about 0.76 each, ABOVE my S/M classes (0.20-0.60). Re-weighted with that anchor the 12 production slices cost about 0.5-0.8 each (6-9.5), so the full 32-slice package is most likely **USD 15-21 (central about 17.5)**, i.e. above the 13-15 target and below the 17.55 balance only at the lower half. This is a range, not a limit. To fit 13-15 honestly, the lead/owner can (a) stop at S1/S2 (Stage 1 plus the no-dependency PostgreSQL slices is about 8-12), or (b) drop the seven QA invariant classes to a later package (about -3 to -4.5; the admission still needs P-QA, so at least M2-QA-01 and M2-QA-02 stay). No slice was removed here because the owner asked for 30+; the S1 checkpoint is where the decision is made with measured cost.

## 4. What remains uncertain
1. PostgreSQL fixture cost: the compositions need real `CommercialDocumentService` types, a test-only type registration, real report producers/exporters. Part A PostgreSQL classes used simpler fixtures; an L slice can double. Most likely overrun source.
2. Unknown sources: M2-PUR-01a (ledger balance, pending entries) and M2-PUR-03 (facts through existing services only) may need discovery; a refused source becomes a NEEDS row and the cost shrinks.
3. Protected scan tests: a new file that trips one costs a rewrite round; the assignment lists the tokens to avoid.
4. Review-correction rounds: not in the range; plan USD 2-4 each.
5. No Part B cost exists, so the S/M classes for pure unit adapters have the weakest anchor.
6. Console costs are cumulative and include earlier sessions; use the increments the S1/S2 handovers record.

## 5. Reading the estimate
Slice count is not the cost driver: the 12 PostgreSQL compositions and 7 invariant classes carry about 60 percent of the cost. A smaller first spend is Stage 1 plus the PostgreSQL slices with no Stage 1 dependency (RPT-05/06, RES-05/06, FXS-05, SAL-08), about USD 6-11; the admission still has to be the full seven-phase shape.

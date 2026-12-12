# Phase 3.18 readiness (2026-12-12, base origin/main c8e69ec0)

Outcome: NO further slice is eligible for local implementation without new SQL, an owner decision or a protected file. No code was written (no invented work). Sources: `docs/PHASE-3.18.md`, D-565, `docs/OWNER-DECISIONS-FINAL-2026-12-10.md` (Q-FX-1..3), `docs/PHASE-3.18-OPEN-QUESTIONS.md`.

| Slice | State | Exact blocker |
|---|---|---|
| (a) plan | Merged | none |
| (b) pure arithmetic `FxDifferenceArithmetic` (Settle, ReleaseCarrying, RemeasurementDifference, SumComponents) + `ExchangeRateValidator` | Merged inert (PR #740); 9+ unit tests exist | none; nothing left to add without new policy |
| (c) rate kind (spot/closing/estimated), source label, independent confirmation | Blocked | needs a company migration (Class B, exact-SQL authorization ODP-01); Q-FX-2 (one rate per currency/date) unanswered; legal rate source PENDING-EVIDENCE |
| (d) realized difference on allocation approval / un-allocation, FX account mapping, voucher sealed rate | Blocked | migration Class B; D-214 (cash/bank posting) closed; 3.17 R3 (0070) not merged/authorized; P13 (advances) open; new permission codes AUTH |
| (e) period-end remeasurement run (classification, run key, delta entries, F17 counting hook) | Blocked | migration Class B; account classification attribute needs SQL; delta-vs-reversal (F8) and monetary classification (F7) are plan proposals, not owner-approved, and the brief forbids inventing revaluation rules; OD-12 for counting; AUTH permissions |
| (f) year end / carry-forward, replace D-459 / `foreign_currency_balances` guard | Blocked | AUTH for the exact guard diff (D-528 ODP-20); Q-FX-1 (rounding residual clearing) open |
| (g) screens | Blocked | depends on (c)-(f) APIs; UI track |
| Triangulation / cross-rate settlement | Not approved | D-472 P10: refused as "not supported until 3.18"; no approved requirement for triangulation |
| Inverse-rate handling | Not approved | no approved rule on inverse quoting or rate precision beyond `ExchangeRateValidator`; would be an invented rule |
| Rounding-residual classification/clearing (F5) | Blocked | Q-FX-1 owner decision; D-459 keeps blocking |
| GRNI FX receipts (D-565) | Stays refused | needs 3.18 posting policy ((d)/(e)) |
| Hyperinflation, functional currency != base, OCI/hedge | Out of scope | Q-FX-3 (default: refused) |

SQL: none drafted. A draft would only restate the plan's Class B objects, which need the owner's rate-source (Q-FX-2) and classification decisions first; no `docs/drafts/*.sql.draft` was created.

Unblocking order for the owner: Q-FX-2 and Q-FX-1 answers, ODP-01 exact-SQL authorization for (c), D-214 opening, then (d)/(e).

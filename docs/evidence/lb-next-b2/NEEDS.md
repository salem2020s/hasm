# NEEDS (LB-NEXT-2)

No local blocker exists: every LOCAL-owned acceptance item is implemented and tested.

| id | exact blocker | evidence path | owner | next action |
|---|---|---|---|---|
| - | none | - | - | - |

## Cloud-owned follow-ups (not local blockers; nothing here prevents a local acceptance test)
- PENDING-CLOUD: SqlRecurringTemplateStore (0079), SqlReportDesignStore (0077), SqlReservationStore (0078), SqlFxRateSourceStore (0081) and the PostgreSQL part of the supplier-clearing register (0076). Not in this admission; a later admission must list the exact paths and an authorized development base.
- Wiring of the warehouse deactivation guard: n3b/REQUEST-warehouse-deactivation-wiring.md.
- Sales override permission code (B2-SAL-4): the validator takes the code string from the caller; Cloud creates the permission and audit event if the gate is ever enabled.
- Owner questions kept fail-closed by design: OQ-B2-1 (auto-approve/auto-post conditions of recurring templates, refused with recurring_auto_approve_not_decided / recurring_auto_post_not_decided) and OQ-B2-2 (clearing treatment of FX rounding residuals, fx_residual_treatment_not_decided).
- Deferred and unwritten: receipt-correction P11-2, Receivables allocation seam, margin enforcement (OR-12/OR-13), endpoint contracts, DI wiring.
- Cloud independent review (Opus for P-RES, P-FXS, P-PUR, P-REC policy), hosted CI, merge, activation.

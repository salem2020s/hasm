# Text corrections that could not be applied in place (N-11) - LOCAL EVIDENCE

The runtime refuses every edit of the pre-existing records `docs/evidence/lb-next/{STATE,NEEDS,PLAN,PROGRESS,FINAL,METRICS}.md` and `n1..n7/*` (even though `docs/evidence/lb-next/**` is admitted: the existing files are not in `edit_existing`). New files under subdirectories can be created. This file carries the replacement texts; the owner/Cloud can apply them, or allow those paths.

| record | replace | with |
|---|---|---|
| FINAL.md F8 row | "supplier-scoped callers get zeroed amounts and pending count; company-wide callers keep them" | "a supplier-scoped caller gets NO company close verdict at all (Close null, CloseDisclosed false; R-N4 superseded the zeroed amounts); only an independently authorized all-suppliers caller keeps the full verdict" |
| FINAL.md R-B3 row and the summary of `A_lot_fact_of_a_foreign_item_sharing_the_lot_code_never_satisfies_the_line` | "EQUIVALENT MUTANT" | "NON-EQUIVALENT mutant, fail-closed only: the ambiguity guard runs after the item filter, so without the filter duplicate foreign-item facts refuse a valid request; pinned by Duplicate_foreign_item_facts_are_filtered_before_the_ambiguity_guard_and_do_not_refuse_the_real_line" |
| n6/PROGRESS.md M-SAL-03 | `CheckInvoiceLine` | `CheckInvoiceLineAsync` |
| n6/PROGRESS.md M-SAL-05 | `ValidateTrackedDelivery` | `ValidateTrackedDeliveryAsync` |
| n1/PROGRESS.md M-REC-05 | PARTIAL | DONE after A7 (see m1b/A7.md); the "factory compares the snapshot hash" fallback is NOT the guarantee, the unit-lock boundary is |

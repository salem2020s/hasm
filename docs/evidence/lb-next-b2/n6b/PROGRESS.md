# n6b P-SAL progress (LOCAL EVIDENCE)
Commit 88483aea1. `Hasm.Infrastructure.Tests.Sales` namespace: 111 passed, 0 skipped, 0 failed.

- SAL-1 QuotationConversionPlanner: quotation_not_approved, quotation_number_missing, quotation_has_no_lines, quantity_not_positive, quotation_incomplete; plan carries reference text only, no price, no link.
- SAL-2 SalesFulfilmentProgress: delivered_exceeds_ordered, invoiced_exceeds_ordered, invoiced_exceeds_delivered, quantity_not_positive; tolerance 0, never clamped; property test over random splits.
- SAL-3 SalesInvoiceQuantityBound: invoice_exceeds_delivered_uninvoiced, sales_invoice_revenue_shape_not_supported (shape 2 closed), invoiced_exceeds_delivered; direct mode not bounded.
- SAL-4 SalesOverrideRecord: gate off by default (sales_override_not_enabled); reason, different approver and changed value required; in-memory append-only log. No permission code created: the code string comes from the caller (Cloud follow-up in NEEDS.md).
- SAL-5 SalesRepresentativeSeal: sales_representative_sealed. TECHNICAL DECISION: only Draft may change the representative; any other status fails closed. No commission/target member (reflection test).
- SAL-6 SalesReturnProportionalPlan: half away from zero, exact remainder to the final return, 1000 random splits sum exactly; sales_return_cost_not_provable, sales_return_amounts_invalid, sales_return_share_exceeds_remaining; reuses SalesReturnEligibilityCheck.
- SAL-7 SalesUnsupportedFeatureGuard: payment_mode_not_supported, invoice_level_adjustment_not_supported, retrospective_adjustment_not_supported, payment_mode_invalid; credit passes; tracked lines are not refused (D-634 D3, D-640).

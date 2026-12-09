# Phase 3.13 S4d-6a: rounding-reachability report (OQ-2, D-353 M1)

Status: MEASUREMENT for the owner package of OQ-2 and D-353 open item (b) (decision D-375). It decides nothing. Source of the numbers: `ReconciliationReachability` (test-only) run by `CommercialReconciliationPlannerTests.Reachability_report_cumulative_method_never_over_releases_and_never_strands_while_per_link_does`; the counts below are pinned in that test, so a change of the planners or of the enumeration fails it until this report is re-read.

## Scenario space (exhaustive inside the stated bounds)
One order line of quantity Q = 1..6, gross G and discount D (0..G) in whole minor units (integer arithmetic is identical at every scale; minor units 0 and 2 differ only in formatting). Deliveries in every composition of Q (each delivery line recognized by `CommercialRevenuePlanner` as a DELIVERY event on the approved original terms: OQ-1); invoices in every composition of Q (invoice amounts = the D-204 planner amounts as INVOICE events); links = EVERY non-negative matrix with row sums = invoice quantities and column sums = delivery quantities; invoices approved in order, the links of an invoice in delivery order. Band 1: G = 1..12 (small amounts: the rounding stress case). Band 2: G = 100..103 (about one currency unit at 2 minor units).

## Release methods compared
* CUMULATIVE (production, OQ-2 a): a link releases round(net x c1 / qty) - round(net x c0 / qty) of its delivery line.
* PER-LINK (rejected, review PR 438 M3; exists only in the test helper): each link releases round(net x q / qty).

"Invoice mismatch" = the amount released for an invoice differs from the D-204 amount of that invoice: under literal Q1 (refuse unreconciled differences) such an invoice is permanently unapprovable.

| Measure | Band 1 cumulative | Band 1 per-link | Band 2 cumulative | Band 2 per-link |
|---|---|---|---|---|
| Scenarios | 2,596,324 | same | 16,246,712 | same |
| Scenarios with an invoice mismatch | 1,422,208 (54.8%) | 1,572,431 (60.6%) | 10,750,722 (66.2%) | 11,574,615 (71.2%) |
| Mismatched invoices | 3,161,213 | 3,127,340 | 24,907,353 | 24,538,265 |
| Scenarios where a delivery line's release exceeds its recognized net at some point | 0 | 832,383 | 0 | 5,811,152 |
| Scenarios where the final release differs from the recognized net (stranded or over-released unbilled) | 0 | 909,812 | 0 | 6,345,680 |
| Scenarios with a link releasing an amount of ZERO | 1,725,143 | 1,535,534 | 868,250 | 759,373 |

## Reading
1. The cumulative method satisfies I2 in every scenario: never above the recognized net, exact at the final link (0 and 0). The per-link method does not (qty 5 / net 3, four 1-unit links release 4 > 3 and more). The design choice is confirmed.
2. NEITHER method makes every invoice approvable when deliveries and invoices are split differently: the D-204 invoice amount is rounded per invoice event, the release per delivery line. Whenever the two splits differ, the amounts can differ by a minor unit and literal Q1 refuses the invoice. Identical splits (every invoice line linked to one whole delivery line) never mismatch (same arithmetic). This is the OQ-2 (b) question for the owner: refuse (literal Q1, the default) or accept a defined one-minor-unit rounding difference through a rule that moves the residual; the planner refuses (`accounting_reconciliation_mismatch`) and invents no tolerance.
3. Zero-amount links are common with cumulative rounding (qty 5 / net 3: 1, 0, 1, 0, 1). Design 3.4 item 2 has the database line guard refuse a zero amount: that must be changed in 6c to allow amount >= 0 (quantity > 0), otherwise those scenarios are unapprovable at the database (reported as a design conflict, D-375 (d)).

## Permanently Pending deliveries under the OQ-1 allocation (D-353 M1)
The revenue planner refuses an event as `accounting_residual_negative` when rounding makes a discount share exceed the gross share (or a running bound fail). The refused delivery stays Pending forever (no journal, no recognition record), and so does every later delivery of the same line.

| Band | Delivery compositions | Refused (permanently Pending) | of which refused on a NON-final event |
|---|---|---|---|
| 1 (G 1..12, all D) | 5,670 | 399 | 399 |
| 2 (G 100..103, all D) | 25,830 | 124 | 124 |

Every refusal in the measured space happens on a non-final event (a final event takes the residual, which the running bounds keep valid). The same arithmetic refuses the same compositions as INVOICE events (D-204 itself), so those invoices are unapprovable independently of reconciliation. Scenarios skipped for this reason: band 1 721,719 (delivery side) and 332,177 (invoice side); band 2 246,504 and 135,564.

## Limits of the measurement
One order line (no multi-line interaction), quantities 1..6 as whole units, enumeration of ALL link matrices but one approval order (invoices in index order), tax 0, base currency, no returns. Amount bands are small by construction; the mismatch share is a worst-case rounding stress, not a production frequency. Real data may contain far fewer split deliveries.

## OR-2 (i) measurement of options A, B and C (backlog A-1, 2026-12-09)
Pinned by `RevenueRoundingMeasurementTests` (exact integer arithmetic, round half away from zero, same band 1: Q 1..6, G 1..12, D 0..G, 5,670 delivery compositions). The planner variant B (`RevenueRounding.CumulativeGrossAndDiscount`, inert: no caller selects it, the seam default is A) is cross-checked against an independent integer oracle in every composition.

| Option | Refused (permanently Pending) | of which non-final |
|---|---|---|
| A per-event (production) | 399 | 399 |
| B cumulative gross and discount separately | 168 | 168 |
| C cumulative net only | 0 (non-negativity property only; the gross/discount split is NOT designed, D-351, so C is not implemented) | 0 |

The "168 of 5,670" figure of the PR 630 reviewer is CONFIRMED and the 399 is re-measured. NEW FINDING: B is not a subset of A. Of the 168 compositions B refuses, 88 are also refused by A and 80 are planned by A (B moves the refusal; net 399 - 168 = 231 fewer refused, but 80 newly refused). Totals per line, final-event exactness and no over-allocation hold for B in every composition that is planned. B does not remove the need for the recovery path (OR-3). Activation stays with S4d-8.

S4d-8 note (open, fails closed): variant B must apply to a line from its FIRST event. A line whose earlier events were planned per-event (A) and later events cumulatively (B) is not covered by the measurement: the prior gross and discount handed in are those of A, so B's cumulative rounding absorbs the difference into the next event (the final event stays exact), and a negative or over-bound part is refused, never posted. S4d-8 must select the variant per line at its first event and keep it for the line.

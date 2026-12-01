# Phase 3.13 S4d0: tax-recognition rule matrix (design proposal)

Status: PROPOSAL (team, 2026-12-01). Docs only: no code, no migration, nothing activated. Slice S4d0 of `docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md`. Part A is already fixed (approved decisions); Part B is a proposal that needs ONE owner confirmation (section B3); Part C is the test plan for the later implementation. Until the owner confirms, S4a keeps refusing every declared tax policy (`tax_scenario_unsupported`, D-325) and S4d refuses to post any document that carries tax.

## A. What is already fixed (not re-asked)

* D-322 (owner, 2026-12-01): tax recognition is an INDEPENDENT, explicit, versioned, independently approved policy per company and document type, closed set {invoice approval, delivery approval}, "only where the applicable tax rules allow it"; unsupported tax scenarios FAIL CLOSED; invoice approval is not hard-coded; revenue, tax, inventory movement and receivable stay distinct events (D-202).
* D-325 (S4a, built, inert): one wide mapping row per document type with `TaxTrigger` 0 (no policy), 1 (invoice), 2 (delivery); a value above 0 needs the output-tax account; every value above 0 is refused today by the service and the DB guard. The per-tax-code mapping and the purchase kinds (tax input) are later additive migrations (S4d0/S4d, S4e).
* D-204 (owner, approved): partial-invoice snapshots are CALCULATED FROM THE INVOICED QUANTITY using the approved original terms and the configured tax rounding method, with deterministic residual allocation to the final invoice so the set reconciles without double charging.
* S4 design table: S4d0 must exist AND the document type must have an approved tax policy before S4d posts a taxed document; gross, discount, net and tax snapshots are always kept (D-322).
* Existing tax model (code, read only): a tax has versioned rates, each with a treatment (Standard, ZeroRated, Exempt, NotApplicable); rules resolve a tax per (document type, operation, item class, party class, validity dates, optional treatment override, priority, optional compound base on earlier taxes); price-inclusive lines are supported (per-line rounding only); the snapshot seals components, rounding policy and version. The model has NO field for jurisdiction, tax authority, point-of-supply (tax point) rule, withholding, reverse charge, deferred or cash-basis behaviour. Anything depending on such facts is not representable and therefore cannot be judged supported.

## B. Proposal

### B1. Principle
A tax scenario is SUPPORTED for a tax-recognition trigger only if every element of the scenario is in an explicit allow-list below and the owner has confirmed the scope (B3). Everything else is refused at submit and approval (`tax_scenario_unsupported`) and, defensively, at effect time (posting refused, pending reason `tax_scenario_unsupported`, no partial posting). No default, no seed, no per-document override. The matrix is code-owned data (a closed table), not company-editable, so a company cannot declare a scenario supported.

### B2. Proposed matrix (every cell is a proposal until B3 is answered)

Scope note: commercial documents are tax-EXCLUSIVE today (`QuoteDocumentAsync` always passes `PriceIncludesTax = false`, discount 0), so inclusive-price lines are NOT PRODUCED and are out of scope: inclusive is refused as not applicable until a path exists. Two check levels (B4): MAPPING-level (trigger combination, no document) and DOCUMENT-level (sealed tax snapshot of a document). 'One distinct tax code' is defined per DOCUMENT: the Standard-treatment codes with a non-zero rate on all lines of one document must be one code; lines with ZeroRated, Exempt or NotApplicable treatment do not count (they carry no tax amount) but are reported. Documents of one type that use different codes are refused at document level, because the S4a row holds ONE output-tax account per type, until the per-tax-code mapping migration (R4).

Judged per document line from its sealed tax snapshot, and per document type of the mapping row:

| Scenario element | Invoice-based (1) | Delivery-based (2) | Otherwise |
|---|---|---|---|
| Sales output tax, treatment Standard, non-compound, tax-exclusive price | Supported | Supported only when the revenue trigger is also delivery (R2) | n/a |
| Treatment ZeroRated / Exempt / NotApplicable (amount 0, base kept for reporting) | Supported (no tax journal line; base reported) | Same condition as Standard | n/a |
| Compound tax (IncludesInBase) | REFUSED (no approved rule on base timing) | REFUSED | fail closed |
| More than one distinct non-zero Standard tax code in one document, or different codes across documents of one type (definition above) | REFUSED until the per-tax-code mapping migration exists (R4) | REFUSED | fail closed |
| Sales return / credit note of an effected document | Follows the trigger recorded with the ORIGINAL effect; its own snapshot elements are still judged against this matrix (R5), only the TRIGGER is not re-judged | Same | refused when the original has no recorded recognition (consequence: a return of a delivered, not yet invoiced line under invoice-based tax is refused) |
| Purchase input tax | OUT OF SCOPE of S4d0 (S4e, D-313 P1 already decides the journal); refused here | Same | fail closed |
| Withholding, reverse charge, import, cash-basis or deferred tax, authority-specific tax-point rules | REFUSED (not representable; SRS or owner rule needed) | REFUSED | fail closed |
| Rate or validity changes between the two events | Rate and treatment are those SEALED in the document snapshot at approval; the trigger only decides WHEN the sealed amount is posted | Same | n/a |

Rules:
* R1 (invoice-based): output tax is posted at invoice approval from the sealed snapshot amount; allowed with either revenue trigger.
* R2 (delivery-based): tax is posted at delivery approval only when revenue is ALSO delivery-based for that type (tax follows revenue). A tax trigger that differs from the revenue trigger in the direction tax-before-revenue (delivery tax with invoice revenue) is REFUSED because it books tax without a revenue or receivable basis.
* R3 (partial events), aligned with D-204: the base of every recognition is the snapshot of the document that carries the event. Invoice-based: each (partial) invoice posts the tax of ITS OWN snapshot, calculated from the invoiced quantity with the configured rounding, the residual going to the final invoice (D-204); nothing is pro-rated from the order snapshot. Delivery-based: NO approved decision fixes the allocation for partial deliveries; the PROPOSAL is the same method (each delivery document's own snapshot from the delivered quantity, configured rounding, deterministic residual on the final delivery); it is a NEW accounting rule and is owner question OQ-6. Until OQ-6 is answered, delivery-based tax is not activated. Whether delivery documents of the separate mode carry their own priced tax snapshot is NOT VERIFIED and must be checked by the implementation slice; if they do not, delivery-based tax is refused for that mode.
* R4 (accounts): the output-tax account comes from the S4a row (one per document type). Per-tax-code accounts are a later additive migration, outside the first activation.
* R5 (effect time): the judgment is repeated at effect time from the snapshot; any element outside the allow-list refuses the posting before any state change.

### B3. Single owner question list (answer once; recommendation first)

| # | Question | Recommended answer |
|---|---|---|
| OQ-1 | Confirm the first supported scope is ONLY: sales output tax; Standard, ZeroRated, Exempt, NotApplicable; non-compound; one distinct tax code per document type; rates sealed at approval; returns following the original document? | Yes. Everything else stays refused until its own SRS rule exists. Until OQ-4 is answered affirmatively per trigger, that trigger is NOT supported (B2 cells are conditional on OQ-4). |
| OQ-2 | Delivery-based tax allowed only together with delivery-based revenue (R2)? | Yes. Tax without a matching revenue recognition has no accounting basis. |
| OQ-3 | Invoice-based tax allowed with either revenue trigger (R1)? | Yes. |
| OQ-4 | AFFIRMATIVE confirmation (the D-322 condition "only where the applicable tax rules allow it"): do you confirm that the tax rules applicable to your company allow output tax to be recognised at invoice approval, and separately at delivery approval? Answer per trigger; the model holds no jurisdiction data and absence of a known rule is NOT treated as permission. | Confirm each trigger only after checking the applicable rule; a trigger that is not confirmed stays refused and not activated. |
| OQ-6 | Partial deliveries under delivery-based tax: allocate by each delivery document's own snapshot from the delivered quantity, configured rounding, residual on the final delivery (the D-204 method applied to deliveries)? | Yes, for consistency with D-204; otherwise delivery-based tax stays not activated. |
| OQ-5 | Compound taxes, withholding, reverse charge, purchase input tax and cash-basis tax stay out of the first activation and need their own design? | Yes. |

No other owner decision is expected beyond OQ-1 to OQ-6; mapping, accounts, rounding and snapshots follow D-322, D-325 and the existing tax engine. When the owner answers, the answer is recorded ONCE in the owner-decision register of `docs/INTEGRATION-STATUS.md`; until then everything stays fail closed. This document adds no decision row: the team decides nothing here.

### B4. Implementation shape for S4d0 (after B3; routine, reversible)
A code-owned closed table (`TaxRecognitionMatrix`) with two pure functions. `JudgeMapping(revenue trigger, tax trigger)` has no document and no snapshot, so it judges only the trigger combination (R2) and the owner-confirmed triggers (OQ-4); it runs in the S4a service at create, edit, submit and approval, replacing the blanket refusal only for combinations the matrix allows. `JudgeDocument(tax trigger, sealed tax snapshot, original-effect record for returns)` judges compound, multiple codes, treatments, currency and returns; it runs at document submit, approval and the S4d effect from the sealed snapshot values only (no live tax references: an unknown or inactive tax is caught by the resolver when the snapshot is produced at submit, not at effect time). Foreign-currency taxed documents are refused in the first activation (the tax model has no currency handling). The S4a database guard keeps its refusal until an additive activation migration, reviewed on its own, permits values 1 and 2 together with the output-tax account. Reason codes: `tax_scenario_unsupported` (generic), `tax_trigger_requires_revenue_trigger` (R2), `tax_multiple_codes_unsupported` (R4), `tax_compound_unsupported`, with Arabic and English texts in the existing `ca.error.*` parity set.

## C. Test plan (for the later implementation)

1. Table-driven unit tests, one row per matrix cell with its expected result. The expected table is WRITTEN BY HAND in the test file, independently of the production matrix (never generated from it); a completeness test only checks that every production cell has a hand-written expectation, and a mismatch in either direction fails.
2. Full cross product {Standard, ZeroRated, Exempt, NotApplicable} x tax trigger {0, 1, 2} x revenue trigger {1, 2}: R1 and R2.
3. Compound tax refused; two distinct tax codes on one type refused; unknown or inactive tax refused at submit by the resolver (not at effect time); a rate changed after approval does not change the recognised amount.
4. Partial deliveries and invoices: recognised tax equals the sealed total, remainder on the last event, no double recognition at unbilled reconciliation; per-line and per-document rounding, each invoice's amount computed from its own invoiced quantity per D-204; inclusive-price lines cannot be tested (commercial documents are tax-exclusive today) and are only asserted refused or not applicable.
5. Returns follow the original trigger; an original without a recorded recognition refuses.
6. Fail-closed regression: every combination outside the table is refused at create, edit, submit, approval and effect time; the S4a DB guard still refuses until the activation migration; a taxed document with no approved tax policy is not posted and shows as pending with its reason.
7. PostgreSQL integration (isolated 5433 cluster only): approval refusal and acceptance paths, immutability of approved versions, concurrency, company isolation, atomicity of the effect with a forced failure after the tax step, audit events.
8. AR/EN translation parity for the new reason codes; schema generator `--check` and pinned migration counts if the activation migration is added.

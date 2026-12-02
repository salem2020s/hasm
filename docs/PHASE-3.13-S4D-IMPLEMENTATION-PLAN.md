# Phase 3.13 S4d: sales effect, implementation plan (PROPOSAL)

Status: PROPOSAL (team, 2026-12-02), docs only. No code, no migration, no activation, no decision row (nothing here is decided). Slice S4d of `docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md`. It cuts S4d into small, dependency-ordered, independently reviewable slices S4d-1..S4d-8. Allocates NO migration numbers: every migration needs its own approval and the one-migration-PR-at-a-time rule applies (also against S4d3-5).

## 1. Approved (cited, not re-asked) versus proposed

APPROVED (read from the cited sources):
* D-322: revenue trigger {invoice approval, delivery approval} per company and document type, versioned, independently approved; delivery-based revenue needs the unbilled-receivable account; later invoicing reconciles with NO double revenue; tax is an independent policy; discount presentation gross or net with gross/discount/net/tax snapshots always kept; COGS equal to the issue counter posts no extra journal; the COGS timing conflict is refused fail closed until reviewed.
* D-325 (S4a): one wide mapping row per document type; every declared tax trigger refused today (service and DB guard); COGS account must equal the latest issue counter; `cogs_revenue_timing_unproven` NOT yet judged: S4d MUST refuse or re-judge every version approved before it exists, BEFORE any posting; COGS equality re-check at effect time is an S4d precondition.
* D-327 (S4b): event key `commdoc:<id>:accounting:revenue`; item date = DOCUMENT date and S4d must post on that date (or change the derivation with it); a Reversed journal keeps the key (no re-post under it; Cancelled releases it); the pairing of invoice and delivery events must resolve `accounting_trigger_unresolved`.
* D-331 (S4c): the AG-5 provider refuses a vacuous commercial section; possible hardening before S4d: require an approved mapping for every executing type (L1).
* D-342 / D-336 (S4d0): pure `TaxRecognitionMatrix` (`JudgeMapping`, `JudgeDocument`, `JudgeReconciliation`) exists, inert; owner approved OQ-1,2,3,5,6; OQ-4 as a company-specific, audited, administrator-confirmed trigger capability (no persistence exists). Wiring needs: `JudgeMapping` at effect time plus `JudgeDocument`, AR/EN texts for `tax_trigger_not_confirmed`, `tax_original_recognition_missing`, `tax_reconciliation_mismatch` and the four B4 codes.
* S4d3 design (D-336, OQ-1..7 approved): S4d3-3..6 depend on S4d (mode, role, pairing rule); S4d3-5 carries its own migrations.

PROPOSED here (team choices under D-048, reversible until a migration merges): the slice cut, the event-carrier (pairing) table of S4d-1, the journal shapes of S4d-2, the seam and its position in the approval transaction, the activation scope. Where an accounting rule is missing it is an open question (section 5), never assumed.

## 2. Existing structure this plugs into (read)

* Approval: `CommercialDocumentService.ApproveAsync` runs one transaction: period gate (`FiscalPeriodGate`, document date must be in an open period), re-pricing and fingerprint check, locks, optional approval-policy stages, status update to approved, links from sources, then the ONE physical-effect site (`ICommercialPhysicalEffect`, stock issue through `StockPostingService`, which creates a draft journal with `JournalService.CreateInWorkAsync(..., DocumentSource.Automatic, key)`). A refusal or exception aborts everything. Production registers no physical effect, so the track is dormant.
* PROPOSAL: the accounting effect is a second seam of the same shape (`ICommercialAccountingEffect`, called after the physical effect, in the same transaction, only for a type registered WITH an effect). Absent registration = nothing happens, and S4b keeps reporting pending (derived, nothing stored). Journals are created Draft (as 3.7B does); S4b already reads Draft/Pending/Approved as `accounting_effect_pending`.
* Cancel: `HasEffectsAsync` must also see the accounting journal key so an effected document stays non-cancellable (D-051).

## 3. Slice plan

All slices are inert until S4d-8. Common test rules: PostgreSQL integration only on the isolated 5433 cluster; table-driven expectations written by hand, never generated from production code; pinned registry counts raised, never lowered.

| Slice | Scope | Files likely touched | Migration | Tests |
|---|---|---|---|---|
| S4d-1 (FIRST, startable now) | Pure event-carrier resolver: from (type role, mode, revenue trigger, tax trigger, executing-source relation) returns which document carries revenue, unbilled reconciliation or nothing, or `unresolved`. Encodes the pairing table of section 4. No SQL, no wiring | new `CommercialAccounting/CommercialEventCarrier.cs`; unit tests | none | Unit: full cross product {role 1,2} x {direct, separate} x {rev 1,2} x {tax 0,1,2}; every `unresolved` cell asserted; hand-written table plus completeness test |
| S4d-2 | Pure revenue journal planner: from the sealed quote and tax snapshots plus mapping line returns balanced draft lines (receivable or unbilled receivable Dr; revenue, discount per presentation, output tax Cr), rounding per D-204 (residual to the final event), refusals (non-base currency, compound tax, missing accounts) | new `CommercialRevenuePlanner.cs` | none | Unit: balance property, gross versus net, zero-rated/exempt (no tax line, base kept), partial events sum to the original terms, residual on the last event, negative/overflow refusals; property tests on rounding |
| S4d-3 | Effect-time judgment service (read only, not wired): effective mapping lookup (highest approved version), COGS equality re-check against the latest issue counter (D-325), `cogs_revenue_timing_unproven` re-judge for EVERY approved version and at effect time (shape derived from mode and trigger), `TaxRecognitionMatrix.JudgeMapping` at effect time plus `JudgeDocument` from the sealed snapshot, vacuity hardening (D-331 L1). AR/EN `ca.error.*` texts for all new codes | new `CommercialEffectJudge.cs`; resources; parity test | none | Unit and PG: each refusal; a version approved before the timing refusal exists is refused at effect time; stale equality (inventory version changed after approval) refused; translation parity; tax trigger 0 with tax refused |
| S4d-4 | Direct-mode effect behind the seam, delivery-independent case first: `ICommercialAccountingEffect` registered only in the TEST composition; invoice-based revenue on a direct-mode invoice (issue and revenue in ONE approval, so no period timing issue; COGS equal to K so no extra journal). Draft journal under `commdoc:<id>:accounting:revenue` dated the document date; idempotent by key; wired after the physical effect; `HasEffectsAsync` extended | `CommercialDocumentService` (one call site), new effect class, `CommercialCompositionCheck` | none | PG: one draft journal per event; replay returns the same journal (no second entry); forced failure after the journal rolls back approval, number, stock, cost and audit (at every step); period boundaries (first/last day, adjacent period); Final Closed refused (approval gate), Soft Closed per existing gate; Reversed journal keeps key so no re-post; cancel refused after effect; S4b item leaves pending after Posted; immutability of an effected document (21.2) |
| S4d-5 | Delivery-based revenue (separate mode): revenue and unbilled receivable at delivery approval, same transaction as the delivery's stock issue; partial deliveries (each delivery's own snapshot, D-204 residual on the final) | effect class, planner use | none | PG: partial deliveries sum to the order terms; forced failure; replay; delivery date in a different period than the order; scenario 21.1 (delivery then invoice never re-posts delivered quantities) |
| S4d-6 | Unbilled reconciliation at invoicing (no double revenue), invoice partial allocation, pairing wired into the S4b derivation (`accounting_trigger_unresolved` resolved per S4d-1 table, a new event key kind for the reconciliation) | `CommercialAccountingPending` SQL (single definition), effect class | likely ONE small additive migration (record of recognised amount per delivery line and invoice link if it cannot be derived from journals and links); decided in this slice's design, separate approval | PG: invoice of a delivered quantity posts no revenue, only the reconciliation; partial invoice then final; invoice exceeding the unbilled amount refused; replay; S4b state before/after |
| S4d-7 | Tax wiring (needs OQ-4 persistence and the activation migration): company confirmation record per trigger (audited, administrator-confirmed), lifting the S4a service and DB refusal for tax values 1 and 2 only for combinations `JudgeMapping` allows, tax journal line, `JudgeReconciliation` against each invoice | S4a service and guard, new confirmation store, planner | ONE additive migration (confirmation record plus guard change); separate approval | PG: refusal and acceptance paths, immutability of approved versions, concurrency, isolation, forced failure after the tax step, audit events, mismatch refusal leaves nothing posted |
| S4d-8 | Activation: production composition registers the effect; first configuration approved by an independent person. The only slice that changes production behavior | composition root | none | full regression; pinned counts; independent full-diff review |

Order: 1 -> 2 -> 3 -> 4 -> 5 -> 6; 7 depends on 3 and 2 and may run in parallel with 5/6 only if their migrations are not open at the same time; 8 last. S4d-1 to S4d-5 need no migration.

## 4. Proposed event-carrier (pairing) table, S4d-1

| Type role, mode | Revenue trigger | Carrier of the revenue event | Result today and in S4d |
|---|---|---|---|
| Invoice, direct | 1 | the invoice (issue and revenue in one approval) | supported (S4d-4) |
| Delivery, separate | 2 | the delivery (issue and revenue in one approval) | supported (S4d-5); the later invoice carries only the unbilled reconciliation (S4d-6) |
| Invoice, separate | 1 | the invoice, but the delivery issue falls in a possibly different period | REFUSED `cogs_revenue_timing_unproven` until S4d3-3/-5 (D-322 conflict); delivery stays `accounting_trigger_unresolved` (blocks close, fail closed) |
| Invoice, direct | 2 | none (no delivery exists) | stays `accounting_trigger_unresolved` |
| Delivery, any | 1 | the paired invoice | stays unresolved until the invoice is approved and S4d3 shape 2 exists |

## 5. Open questions (recommended conservative default; owner flag per CLAUDE.md escalation rules)

| # | Question | Default until answered | Owner? |
|---|---|---|---|
| Q1 | Journal and event key of the unbilled reconciliation at invoicing (Dr receivable / Cr unbilled receivable for the invoiced quantity at the amount recognised at delivery): D-322 requires "no double revenue" but states no entries | Delivery-based activation (S4d-5/6) stays disabled; any amount difference between delivered and invoiced snapshots refused (as `JudgeReconciliation`) | YES, one confirmation: it is a new accounting posting rule |
| Q2 | Foreign-currency documents | Refused in the first activation (`accounting_currency_not_supported`), as the tax matrix does for taxed ones | No (scope limit, recorded in DECISIONS when built) |
| Q3 | Whether the receivable line carries the party dimension and how it relates to the 3.9B party control accounts | Use the mapping receivable account; add the party dimension only if the journal line model supports it; verified in S4d-2 | No unless it conflicts with 3.9B (then escalate) |
| Q4 | Auto-post or leave the journal Draft | Draft, as 3.7B (posted by an authorized poster; S4b already treats it as pending) | No |
| Q5 | Returns and credit notes of an effected document | Not built (no inbound physical effect; S3f, O-3); no effect and no accounting for returns in S4d; follows S4f/S4d3-6 | Existing open item O-3 |
| Q6 | Documents with a non-zero discount while the mapping lacks a discount account (gross) | Refused at the judge; net allowed per the approved presentation | No |
| Q7 | Tax on a taxed document before S4d-7 | Refused (D-325); document stays pending with its reason | No (already fail closed) |
| Q8 | Activation (S4d-8) of a production accounting effect | Not before independent review of everything and a first approved mapping | YES, recommended owner confirmation at activation |

## 6. Risks

1. Period timing: only same-approval carriers (direct invoice, delivery) are in scope; any widening before S4d3-3/-5 reopens the recorded D-322 conflict.
2. Double effect: an invoice of delivered quantities must never re-post revenue (21.1); keyed replay and the S4d-6 reconciliation are the guards; test every partial combination.
3. Date drift: the journal date must equal the document date used by S4b and the period gate; otherwise a document appears pending forever or posts into a closed period.
4. Reversed journals keep the key: a reversed effect cannot be re-posted under it; the recovery path (new key or re-creation operation) is undesigned and must not be improvised (S4d3-5 has a re-creation operation).
5. Migration collisions: S4d-6, S4d-7 and S4d3-5 all need migrations; sequence them one at a time, contiguous numbering, no number reuse.
6. Seam placement: a wrong position in the lock order (audit stream lock last) risks deadlocks; the call stays after the physical effect, reusing the existing locks.
7. Vacuous evidence: the AG-5 provider must not accept a track whose executing types have no approved mapping (D-331 L1).
8. Unjudged old versions: versions approved before the timing refusal exist; S4d-3 must re-judge at effect time, not trust approval.
9. Protected files: none of S4d-1..8 touches `tools/verify/**`, workflows or this CLAUDE.md; if one must, it needs the owner's instruction.

## 7. Interplay and dormancy

* S4d3-3 (judgments) needs the S4d-1 carrier table and S4d-3 judge; S4d3-4 extends the S4b SQL after S4d-6's pairing; S4d3-5 posts the reclass in the same transaction after S4d-4/5 and owns its migrations; S4d3-6 needs O-3. Until then a COGS account differing from the counter stays refused (`cogs_clearing_not_supported`).
* S4e (purchase) and S4f (residual allocation, return credits) are independent of S4d-1..4; S4f reuses the S4d-2 rounding and S4d-6 allocation; S4e shares the seam only.
* Dormant and fail closed until S4d-8: no production registration of the effect, no approved tax policy (S4a refusal and DB guard stay), unmapped types pending (derived), delivery-based revenue disabled pending Q1.

## 8. First slice that can start immediately

S4d-1 (pure event-carrier resolver, section 3): no migration, no owner decision, no wiring, no change to existing behavior; unit tests only (no PostgreSQL needed). Independent review is still required before merge. Slice S4d-2 can follow without a migration or an owner decision, but its journal shape for the unbilled case waits on Q1.

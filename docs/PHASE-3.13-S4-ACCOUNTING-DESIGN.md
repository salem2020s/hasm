# Phase 3.13 S4: commercial accounting track, design and owner-question package

Status: DESIGN ONLY (team, 2026-12-01, D-320). No code, no migration, nothing activated. Decisions cited are read from `docs/DECISIONS.md`; `docs/PHASE-3.13.md` is the plan. Proposals are marked PROPOSAL.

## 1. What the approved documents DEFINE

| # | Rule | Source |
|---|---|---|
| 1 | Inventory movement, revenue recognition, tax, receivable and COGS are DISTINCT accounting events. | D-202 |
| 2 | Mappings and recognition policies are versioned and company-specific; no seeded financial accounts; no universal legal recognition date. | D-202 |
| 3 | Until configuration is complete: an explicit accounting-pending state, affected period close blocked, never a false "posted". | D-202, D-216 |
| 4 | Execution state and accounting state are separate; never label an operation financially posted while its journal is pending. State names are a technical choice. | D-216 |
| 5 | Pending state is derived from facts, not a stored flag that can drift (1 pending, 2 no journal required, 3 posted, 4 failed, 5 reversed). | PHASE-3.13 section 2 table, 3.7C |
| 6 | One draft journal per event through the automatic path, key `commdoc:<id>:accounting:<event>`; if configuration or period state prevents it, a pending state with a stable reason code; a Final Closed period is never posted into; no second effect for quantities a delivery already posted. | PHASE-3.13 s.6.2; SRS 7.3 |
| 7 | Default reason code `accounting_configuration_missing`; a type with no mapping stays pending. | PHASE-3.13 Q4/Q5 default, D-202 |
| 8 | GRNI postings need approved company-specific mappings and later invoice reconciliation. | D-205, SRS 7 |
| 9 | Purchase: Dr Inventory / Cr GRNI at receipt; invoice Dr GRNI, Dr input tax / Cr supplier control; same mapping pattern (versioned, independently approved, no seed); invoice value differing from receipt valuation is refused (`invoice_value_differs_from_receipt`); rounding differences refused (`invoice_level_adjustment_not_supported`); every purchase invoice is a credit purchase in 3.15. | D-313 P1, P3-A, P7-A, P13 |
| 10 | Returns use the original price, tax and discount snapshots, proportional allocation, controlled rounding; original cost provenance, else refuse. | D-203 |
| 11 | Partial invoicing: snapshots from invoiced quantity with the configured tax rounding, deterministic residual on the final invoice, no double charge. | D-204 |
| 12 | S4 delivers one FX gate: cross-currency or cross-rate settlement or allocation refused `fx_settlement_not_supported`, same currency allowed; 3.17 must call it. | PHASE-3.13 s.6.2, tests |
| 13 | S4 tests: one draft journal per event; unconfigured mapping is pending and blocks close (scenario 21.4); Final Closed refused with a recorded reason; separate-mode invoice never re-posts delivered quantities (21.1); forced failure after the journal rolls everything back; physical reversal handled like 3.7C; immutability of an effected document (21.2). | PHASE-3.13 tests (line 153) |
| 14 | Existing building blocks: inventory accounting mapping (3.7A, versioned, immutable; receipt and issue counter accounts per item group), stock posting journal (3.7B), party-role control accounts (3.9B, asset for customers, liability for suppliers), period-close probe `pending_accounting_postings` (draft, pending approval or approved journals dated in the period) and `inventory_valuation_differences`; reconciliation report S4-R1 (D-318, `commercial_accounting` reported NOT BUILT; AG-5 cannot be evidenced until S4). | code, D-318 |

## 2. What is UNDEFINED (and why nothing can be built yet)

* U1 Which accounting events exist per commercial type and WHEN each is recognised (invoice approval, delivery approval, other). D-202 forbids assuming one date; PHASE-3.13 Q4 says no revenue or COGS rule is assumed. The pending state is derived ("an approved document of a type that requires event E and has no journal with its key"), so the definition of "requires" IS the recognition policy. Without it a probe has nothing to detect: building it now would invent the rule.
* U2 The meaning of "empty" for the commercial reconciliation (AG-5) follows from U1 (empty = no derived pending or failed effect in any state, for the policy's required events). Defined here only as a PROPOSAL (section 4, S4c).
* U3 Revenue with delivery before invoice (separate mode): whether an unbilled-receivable or accrued-revenue account class is allowed (section 5, Q-S4-1).
* U4 COGS versus the 3.7B issue journal: the stock posting already posts Dr issue counter account / Cr inventory. Whether that counter account IS the company's COGS account for sales issues, or a clearing account to be reclassified, is not stated (Q-S4-2).
* U5 Discount presentation (gross revenue plus discount account, or net revenue) (Q-S4-3). Plan Q5 lists discounts; D-202 does not answer it.
* U6 Return valuation on the accounting side (S3f2, O-3) and direct-mode purchase receipt valuation (O-5): already OPEN items of PHASE-3.13, not repeated.
* U7 Tax accounts per tax code and branch or item group dimension of the mapping: not defined; a technical shape under D-048 (PROPOSAL below), values stay company configuration.

## 3. Technical design (PROPOSAL, routine under D-048, reversible until the migration merges)

* Mapping schema (company 0049, one migration-carrying PR at a time): append-only versioned `CommercialAccountingVersion` (draft, submitted, approved by a person other than creator, last editor and submitter, DB-checked, content hash, audit per transition; the G7 / 0048 and 3.7A pattern), with `CommercialAccountingLine` rows keyed by (document type, event kind, optional tax code) to an account. Event kinds: revenue, receivable, tax output, tax input, COGS, GRNI, price variance (reserved, unused: P3-A refuses variances). Accounts validated against the live chart at approval (active, postable, class by event kind). A recognition policy row per type chooses the trigger from a closed set (section 5, Q-S4-1 fixes the set). No seed, no default. One effective approved version per company; documents already effected are never re-judged.
* Pending state: derived, never stored. A view-like query joins approved commercial documents/events to journal entries by the event key; missing or failed effects are reported with reason `accounting_configuration_missing`, `accounting_period_closed`, `accounting_effect_failed` (names are team choices). Posting boundary: the effect is created in the approval transaction (physical event and journal draft atomic) or recorded pending inside it.
* Probe: a new close probe domain implemented on the derived query, plus the S4-R1 `commercial_accounting` section replaced by the same query so both agree (one SQL definition).
* Permissions (new, in no preset, privileged): `company.commercialaccounting.configure` (draft), `company.commercialaccounting.approve`; view through the existing reconciliation view permission. Company scope, re-read on every call, branch grant refused.
* Errors need AR and EN translations (parity test scans service literals); audit event for every mapping transition; optimistic concurrency by revision on drafts; company isolation by the company database.
* Activation: none in any slice. Each flow stays dormant until its mapping version is approved (fail closed: no version means pending, never a guess).

## 4. Slice breakdown (dependency order; one migration PR at a time; company next free 0049)

| Slice | Scope | Migration | Needs | Tests (planned) | Activation gate |
|---|---|---|---|---|---|
| S4a | Mapping schema and service (versioned, approval, validation, audit, permissions, API; no UI) | company 0049 | D-202 (no per-event account list; this design proposes it), owner answers Q-S4-1..3 for the closed event/trigger set | PG: lifecycle, independence, chart validation, immutability, concurrency, isolation; unit: hash, translations parity; schema generator `--check`, pinned migration counts | none; posts nothing |
| S4b | Derived pending-state query plus pending close probe and reason codes; S4-R1 `commercial_accounting` section built on it | none (derived) | S4a | PG: each state, tampering with triggers off then restored, period boundary, no write in the report; probe registered | none; read only |
| S4c | AG-5 evidence provider (`IFlowModeEvidence`, lifts `both_modes_requires_reconciliation_evidence`): definition of empty = `Complete` and zero findings in physical, stock valuation and commercial sections | none | S4b, PR 353 | PG: both-mode approval refused until clean, accepted after; stale evidence refused | still owner-gated by the 'both' acknowledgement |
| S4d | Sales effect (separate and direct): revenue, receivable, tax, COGS journal drafts per event key, pending path, Final Closed refusal, atomicity with the physical effect | none or small | S4a, S4b, Q-S4-1..3 | `CommercialAccountingTests`, forced-failure atomicity at every step, scenario 21.1 and 21.2 | flow stays dormant until its mapping is approved |
| S4e | Purchase effect: receipt Dr Inventory / Cr GRNI, invoice reconciliation (D-313 P1/P3-A/P13) | none or small | S4a, S3e valuation (O-2, O-5 open) | PG incl. refusals | blocked on O-5 for direct mode |
| S4f | Partial invoicing residual allocation (D-204) and return credit snapshots (D-203) | none | S4d, S3f2 (O-3) | rounding property tests | blocked on O-3 for return valuation |
| S4g | FX settlement gate function (defined, rule 12) | none | none | unit `FxSettlementGateTests` | no caller until 3.17 |

S4g is the only piece fully defined without schema, but it is an unused pure function (no caller until 3.17), so building it now adds no evidence for AG-5; it is recorded as independent, low value and can be done at any time.

## 5. Owner questions (ONE consolidated package; only items the approved documents do not answer and that cannot be a configurable default)

* Q-S4-1 Recognition triggers. For a sales document in SEPARATE mode may the company policy choose revenue and receivable at (a) invoice approval only, (b) delivery approval only, or both options per company, and if (b), may an unbilled-receivable (accrued revenue) account class be mapped? Recommendation: allow (a) and (b) as a closed per-type choice in the versioned policy, require the account class for (b) to be mapped by the company, no default, nothing seeded. Output tax: Recommendation is that output tax is recognised at the invoice approval in every case (delivery approval under (b) recognises revenue and the receivable class only, never tax); in direct mode invoice approval is the only event. Owner may instead choose tax at delivery.
* Q-S4-2 COGS. Is the 3.7A issue counter account of a sales issue the company's COGS account (the 3.7B journal then already is COGS), or must COGS be a separate mapping with the counter account treated as a clearing account? Recommendation: a separate COGS mapping per type with two concrete configurations: (i) the COGS account equals the counter account, so the 3.7B issue journal is already COGS and no further journal is posted; (ii) the COGS account differs, so the counter account is a clearing account and a reclassification journal (Dr COGS / Cr counter account) is posted on the same issue event, atomically. Equality is checked when a mapping version is approved. In no configuration is a second inventory credit posted, so cost is booked once.
* Q-S4-3 Discounts. Gross revenue plus a discount (contra-revenue) account, or net revenue only? Recommendation: a configurable per-company choice recorded in the policy; net revenue when no discount account is mapped.
* Together with the existing OPEN O-2, O-3, O-5 of PHASE-3.13; no answer to them is assumed here.

If the owner answers "recommendation" to all three, S4a starts at once; until then the pending probe, mapping schema and every commercial effect are blocked, independent work (S4g, other phases) continues.

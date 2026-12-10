# Phase 3.17 - Receivables and payables (PLAN, docs only)

Status: **PLAN. Nothing is built by this document; no migration, code, test, decision ID, audit code, permission code or migration number is allocated** (the lead allocates IDs and blocks under D-048; migration numbers follow MERGE ORDER and are allocated by the lead at implementation in `docs/INTEGRATION-STATUS.md`, never reserved here). It plans the receivables and payables phase of `docs/ROADMAP.md` (3.17) on the pattern of `docs/PHASE-3.15.md`: Block A are slices that need nothing unbuilt, Block B is the posting work. Risk: **Critical**. Backlog item A-14 of `docs/ROADMAP-BACKLOG-2026-12-08.md`. Owner questions are COLLECTED in section 8, not answered; each has a fail-closed default and is OPEN.

How to read it (same tags as `docs/PHASE-3.16.md`): **[APPROVED: source]**, **[AS BUILT: file:line]** (read at `origin/main` `89b364c1`), **[TEAM]** (proposal under D-048, binds nobody until recorded), **[OWNER]** (section 8), **[NOT VERIFIED]**.

## 1. Sources and scope

* **ROADMAP 3.17 [APPROVED]** (exact approved scope SRS 10.1 to 10.4, 5.5, 7.1; Scenario 21.6): customer and supplier ledgers, allocation of vouchers to invoices (manual and suggested), advances, unallocated amounts, un-allocation with audit, credit/debit notes, ageing, statements, credit-limit enforcement, reconciliation of control accounts to subledgers, close probes. Acceptance: linking never creates a second entry; subledger equals control account; ageing correct; allocation across different currencies or rates refused (fail closed) until 3.18; the counting hook is called on posting. Tests: PostgreSQL allocation, duplicate prevention, retry, reconciliation, authorization. Migrations: company. Prerequisites: 3.15, 3.16. Risk Critical.
* **SRS [APPROVED]** (`docs/SRS.md`, Arabic): section 10: customer and supplier receivables, debt ageing, statements and credit limits, cash/bank/transfers/vouchers and credit/debit notices; allocation of a receipt or payment voucher to one or several invoices, partial settlement, several vouchers per invoice; manual allocation or automatic suggestion by due date WITH review before approval; advance payments, excess or unallocated amounts, credit notes and currency differences; un-allocation and re-allocation with permission and audit; **linking or re-linking never creates a duplicate receipt or payment entry**. Section 21 scenario 6: neither a voucher allocation, nor a bank statement match, nor a retry after a disconnection creates a duplicate receipt or entry. Section 5.5 and 7.1 as cited by the roadmap [the exact text of 5.5 was not re-read for this document: NOT VERIFIED; it is the SRS section on control accounts and the 7.1 bullet list of vouchers and numbering].
* **Owner decisions [APPROVED]** (`docs/DECISIONS.md`): D-211 (3.14: Q3 an unallocated receipt or payment needs an explicit counteraccount, the party is an optional reference, NO automatic receivable, payable or advance posting is invented; Q4 voucher approval creates a pending accounting entry, posting follows the approved journal workflow; Q6 no negative physical cashbox; Q7 transfers same branch and base currency); D-212 (independent approval mandatory for vouchers and transfers); D-214 (independent accounting and security review before financial posting is enabled: CLOSED gate); D-216 (separate execution and accounting states); D-202 and D-322 (versioned company mappings, distinct events, no seeded accounts, explicit pending state); D-350, D-351 (unbilled reconciliation, exactness, fail closed), D-203 and D-204 (returns and partial invoicing, which feed credit notes); D-215 (Trial counting); D-472 and `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (evidence-based accounting policy).
* **Playbook [reference only]** (`docs/ACCOUNTING-REFERENCE-PLAYBOOK.md`): AR-25 (customer/supplier advances: classification differs by case, a refundable deposit may be monetary; apply under approved allocation; test unused, refunded, partly used; same company and party; foreign currency AR-31), AR-26 (two invoices 100 + 80, receipt 60 allocated 40 + 20 gives residuals 60 + 60; a link to an already recorded payment creates no duplicate cash journal; age by contractual due date as of date; one-cent residuals, concurrent allocations, un-allocation history, negative or over allocation refused; aggregate subledger equals control account), AR-27 (impairment/write-off: ageing alone is not an ECL model, no unapproved write-offs, if outside Release 1 log a compliance gap, not scope), AR-28 (offset: presentation offsetting differs from a legally effective set-off; Syrian enforceability requires review).
* **Out of scope here:** foreign-currency settlement and exchange differences (3.18; fail closed until then); cheques (3.19); bank matching (3.20); inter-branch settlement (3.22); recurring documents (3.21); operational report suite (3.23, which builds on 3.17 data); opening balances (3.27, blocked on R5-OD3..OD5); Trial/licence counting definition (4.2); **impairment and write-off (AR-27) and customer/supplier offset (AR-28) are NOT in the ROADMAP 3.17 deliverable list** and are not planned as slices (Q-R8, Q-R9); dunning, collection workflow, interest on late payment and payment discounts (no approved source); payment plans (none).

## 2. What exists on `main` and is reused, and what does NOT exist

| Need | Mechanism on `main` | Use in 3.17 |
|---|---|---|
| Party master and terms | `PartyRoleInput(PaymentMode, TermDays, CreditLimit, ControlAccountId, RepresentativeId)`; customer control account must be an asset (`customer_account_must_be_asset`) and supplier control account a liability (`supplier_account_must_be_liability`) (`src/backend/Hasm.Infrastructure/Parties/PartyRoleService.cs:35, 248, 249`) | the control account of each party is the account reconciled to the subledger; missing control account refuses the receivable/payable effect |
| Credit limit | DATA only: "nothing is enforced against" it (`PartyRoleService.cs:32`; validation `:234`); 3.16 delivers an inert hook (PHASE-3.16 S4) | 3.17 supplies the enforcement (Block B, Q-R6) |
| Cash vouchers and transfers | `src/backend/Hasm.Infrastructure/Cash/`: `CashVoucherService`, `CashVoucherManagementService`, `CashTransferService`, `CashMovementReport`; vouchers WITHOUT posting (D-268, S2a), posting closed by D-214; the party is an optional reference (D-211 Q3) | allocation targets approved vouchers; posting stays behind D-214 |
| Commercial documents and links | `CommercialDocumentService`, `DocumentLinkService` (+ `.ShortClose`), the type registry; production registers only `purchase_order` (`src/backend/Hasm.Api/Company/CommercialEndpoints.cs:19`) | invoices, returns and notes are the allocation targets; their types are registered by 3.15 and 3.16 |
| Accounting track | `Commercial/PostedBusinessTransactionCounter.cs`; `CommercialAccounting/` (revenue and reconciliation planners and effects, `RevenueRecognitionRecordStore`, `CommercialAccountingPending`) | the counting hook and the derived pending state are reused; 3.17 adds posting events of its own |
| Journal and close | automatic journal path with unique source key, `FiscalPeriodGate`, `PendingJournalPeriodCloseProbe` (`Ledger/LedgerProbes.cs`); `LedgerReportService`, `LedgerReportComparison` | the control-account side of reconciliation and the close probes |
| Numbering and tax | `NumberingService`, `TaxSnapshots`; sealed tax and price snapshots on approved documents | credit/debit note snapshots proportional to the original (D-203) |
| Frontend | shared `CommercialDocuments.tsx`, shared `DataTable`/`Pagination`/`Combobox` in `packages/ui` (UI preflight rules) | statements, ageing and allocation screens; reports use the shared report components |

**What does NOT exist (verified by file listing and targeted search; deeper checks NOT VERIFIED):** no allocation, open-item, ageing, statement or customer/supplier ledger service or table; no credit/debit note document type; no credit-limit enforcement; no subledger-to-control reconciliation; no advance model; no sales or purchase posting activated. **Design fact [VERIFIED ABSENT]:** journal lines carry no party or subledger column (`CompanySchema.LedgerJournal.cs`, `Ledger/JournalModel.cs`; confirmed by the independent review of PR 656), so a per-party ledger cannot be derived from journal lines alone; section 4 states the options and Q-R1 asks.

## 3. Design principles (each proven by a test in section 9)

1. **Linking never creates an entry** (SRS 10, scenario 21.6): an allocation is a relation between two ALREADY recorded approved documents or events; it posts no receipt, payment or journal by itself; a retry returns the original allocation or refuses.
2. **Subledger equals control account** (ROADMAP acceptance): for every party-role control account and every as-of date, the derived open-item total equals the control-account ledger balance attributable to that party's documents, or the difference is shown as an explicit finding; the open-item view is DERIVED where possible, never a stored running balance (the 3.14 and 3.15 balance principle, D-159).
3. **Fail closed on currency** (ROADMAP): an allocation across different currencies is refused with a stable code until 3.18 (owner directive D-472, section 2a P10 of `docs/OWNER-DECISIONS-FINAL-2026-12-10.md`: equality of exchange rates across different transaction dates is NOT required and no tolerance applies, IAS 21.21-23, 28-29); no exchange-difference entry is invented. **`fx_settlement_not_supported` is NOT BUILT: it exists only as a design row (`docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md` row 12, `PHASE-3.13.md:103`, `PHASE-3.15.md:99`); a search of all `.cs` and `.ts` finds no code.** It is a named unbuilt prerequisite (P-FX, section 5).
4. **Independent approval, audit and permission** (SRS 4, 10, D-212): allocation approval, un-allocation and re-allocation each need their own permission and an audit event with reason; suggested allocation is reviewed before approval, never applied silently (SRS 10).
5. **Same company, same party, same direction** (a voucher with no party reference cannot be allocated: fail closed, D-211 Q3 makes the party optional): a customer voucher is allocated only to the same customer's receivable documents; a supplier payment only to the same supplier's payables; never across companies or parties (playbook AR-25/AR-26, SRS scenario 3).
6. **No over- or negative allocation:** the sum of allocations of a voucher never exceeds its amount; of an invoice never exceeds its open amount; negative amounts refused; concurrency proven with row locks or a PostgreSQL constraint (D-076 pattern).
7. **Deterministic ageing:** age by the contractual due date sealed at approval (invoice date plus the party `TermDays`); the sealing step is only PLANNED (`docs/PHASE-3.15.md:48`, [TEAM]) and is NOT built: nothing in `src/backend/Hasm.Infrastructure/Purchasing/` reads or seals `TermDays`, so it is a NAMED prerequisite (P-TERMS, below), as of a given date; buckets are configuration data of the report, not accounting rules.
8. **No hidden accounting rule:** advances, unallocated amounts, credit/debit notes, impairment, offset, interest and discounts need an approved source or stay refused/unsupported (section 8).
9. **Company-scoped, branch-authorised, RBAC-checked on the server; both clients use the same API** (SRS 19.4).
10. **Close protection:** pending 3.17 accounting blocks the period close through the existing probe pattern; the reconciliation difference is a close probe finding, not a silent adjustment.

## 4. Data model sketch (logical; physical names come from `tools/schema/company-00NN-*.cjs` with a `--check` step; columns only when a slice uses them, D-054)

* **Reuse, unchanged:** party, role, cash voucher, commercial document, link, journal, numbering tables.
* **Open item [TEAM]:** a DERIVED view over approved receivable/payable documents (sales and purchase invoices, credit/debit notes) giving the document amount, due date, party, currency, branch and the allocated total; not stored as a balance. The due date is sealed at approval of the document; where the document type does not seal it (the purchase-side sealing is planned in PHASE-3.15 but NOT built; the sales side is [NOT VERIFIED] and not planned; both are covered by prerequisite P-TERMS), 3.17 refuses to age that document rather than guess.
* **Allocation record [TEAM, rule OWNER Q-R2]:** append-only rows (voucher or credit note or advance, target document, amount in the document currency and base amount, actor, approver, source key, status active or unallocated, reason on un-allocation); un-allocation is a new row reversing the earlier one, never an UPDATE of history; PostgreSQL enforces the sum limits.
* **Subledger dimension [OPEN, Q-R1]:** options (1) derive the party ledger from documents and allocations only and reconcile to the control account by account (no journal change); (2) add a party reference to journal lines (a posted-record schema change, Critical, needs the owner and a migration approval and an immutable-journal review). Fail-closed recommended default: option 1, with the reconciliation reporting any control-account movement not attributable to a recorded document (a manual journal on a control account) as a finding.
* **Advance and unallocated amount [TEAM, rule OWNER Q-R3]:** a voucher or credit note with remaining amount is a derived open credit item; the accounting treatment (a separate account for customer advances versus the party control account) comes from a versioned company mapping, no seeded accounts (D-202 pattern).
* **Credit/debit notes:** documents linked to the original invoice (Returns/Amends link kind per Q-R4), with original snapshots proportional (D-203); their journal effect belongs to Block B.
* **Journal links:** the same (document, event, journal entry, source key) pattern; key shape is a TEAM name recorded by the first posting slice.

## 5. Slice decomposition (smallest verifiable first; each slice = implement, test, independent full-diff review, exact-head CI, merge)

3.17 depends on 3.15 and 3.16 because the invoices exist only after them. Block A therefore uses only what is built or what 3.15/3.16 Block A deliver (skeleton documents), keeps every posting effect off, and is read-only or record-only.

**Block A: needs nothing unbuilt from the accounting activation (3.13 S4d-8, 3.14 posting, D-214).** Block A is exercisable ONLY in the test composition: invoices and notes are registered in production by no slice before the posting slices (3.15 S3 and 3.16 S3 register in the TEST composition), so Block A is inert in production.

**Named unbuilt prerequisites (not built, owned by the slices named; R1 to R3 depend on them):** **P-TERMS** (a sealing step: the purchase and sales invoice types read the party `TermDays` and seal a due date at approval; planned only in PHASE-3.15.md:48; to be added as an explicit slice of 3.15 and of 3.16 Block A, or as the first 3.17 slice, the lead decides); **P-FX** (the single gate function that refuses allocation or settlement across currencies or rates; design row only; it is also the dependency of 3.16 S3/B3 and 3.15 S6; to be built once, as a small slice of 3.13 S4 follow-up or as the first part of R3).

| Slice | Depends on | Content | Migrations | Tests / registry impact |
|---|---|---|---|---|
| **R1 Party open-item read model (no effect)** | 3.15 S1 to S3, 3.16 S1 to S3, P-TERMS (ageing only; without it R1 lists documents with no due date) | the derived open-item view and a party ledger API over APPROVED documents of the registered receivable/payable types; READ ONLY; shows document, due date, currency, amount, status; refuses to age a document with no sealed due date; permissions `company.receivables.read` family (names at implementation; classification pins; none in any preset, administrator not widened) | none expected (a view) or company | about +8 |
| **R2 Ageing and statement reports** | R1 | ageing as of a date by configurable buckets, customer or supplier statement for a period; shared report components (`DataTable`, pagination, export per the report standard); AR and EN, numerals and dates locale-aware | none | about +6 plus frontend tests |
| **R3 Allocation records (no posting)** | R1, Q-R2, P-FX | allocation of an APPROVED voucher or credit note to approved target documents as a record with no journal, no voucher change, no cash effect; manual allocation and the pure suggestion function (oldest due first, per SRS 10 "حسب الاستحقاق"; reviewed before approval; deterministic tie-break by due date then document number); sum limits, same party (a voucher WITHOUT a party reference is refused for allocation, `allocation_voucher_party_missing`, TEAM name: its party is optional per D-211 Q3), same direction, same currency and rate (else refused by the P-FX gate, unbuilt); approval by an independent approver; un-allocation with permission, reason and audit; idempotency key per request | company | about +14 to +18; scenario 21.6 allocation half |
| **R4 Credit-limit enforcement seam** | R1, 3.16 S4, Q-R6 | replaces the inert 3.16 hook by an enforcement evaluated against the derived open items and the role `CreditLimit`; DEFAULT behaviour per Q-R6 (warn-only record, no refusal) until answered | none | about +6 |
| **R5 Credit and debit note skeletons** | R1, 3.16 S3, 3.15 S3, Q-R4 | registers `credit_note` and `debit_note` (or the returns types reused) in the TEST composition with link to the original and remaining-amount cap; no journal; production registers none (D-049) | none expected | about +6 |
| **R6 Screens** | the backend of each slice | party ledger and open items, allocation screen (voucher and target lists with the shared `Combobox`/search picker, review before approval), ageing and statement reports; Tabs standard; AR RTL, EN LTR; Web and Tauri identical; screenshots in both locales | none | frontend tests, typecheck, production build, Tauri compile check, `check-qa.js`, Playwright smoke |

**Block B: needs the accounting activation and the owner answers. Not started before those exist.**

| Slice | Depends on | Content | Migrations | Tests / registry impact |
|---|---|---|---|---|
| **B1 Activation prerequisites (owned by other phases)** | 3.13 S4d-8 and gates, 3.14 posting under D-214 review, 3.15 S5 to S8, 3.16 B2 to B4 | none of this is done by 3.17 | per those slices | none here |
| **B2 Voucher posting linkage** | B1, R3 | an approved receipt/payment voucher that is allocated posts through the approved 3.14 path ONCE; linking after the fact posts nothing (SRS 10); the allocation never changes the voucher's journal | company | about +10 |
| **B3 Advances and unallocated amounts** | B1, R3, Q-R3 | a voucher without allocation posts to the explicitly selected counteraccount (D-211 Q3) or, only if the owner approves a mapping, to an advance account; later application against an invoice per approved allocation (playbook AR-25 reference); unused, refunded and partly used advances tested | company | about +10 |
| **B4 Credit and debit notes (posting)** | R5, B1, Q-R4 | note approval posts the correction of the control account against sales returns/revenue or purchase returns per the approved mappings (original snapshots, D-203; no new rate); allocation of a note against its invoice (a settlement without cash, Q-R4) | company | about +10 |
| **B5 Control-account reconciliation and close probes** | R1, R3, B2 to B4 | derived reconciliation per party-role control account: subledger total equals the ledger balance or a finding is shown; a close probe (domain `receivables_reconciliation`, TEAM name) blocks the period close while a finding exists; no automatic repair of posted records (D-472 P1-12/P1-13) | none or company | about +8 |
| **B6 Credit-limit enforcement activation** | R4, B1, Q-R6 | the enforcement behaviour the owner chose, with an audited override permission if the owner approves one | company | about +6 |
| **B7 Counting hook and E2E hardening** | B2 to B6 | the posted-business-transaction counter called once per posted effect; isolation matrix; concurrency (two allocations of one voucher or one invoice at once, duplicate request retry, disconnect retry); the E2E scenarios of section 9 | none | about +8 |

Per-slice migration flags: R1 none or company; R2 none; R3 company; R4 none; R5 none; R6 none; B2 company; B3 company; B4 company; B5 none or company; B6 company; B7 none. ROADMAP says company only. **Migrations are STATED, none is allocated:** the next free company migration is allocated by the lead at implementation in merge order (company 0063 is the highest file in `tools/schema` at `89b364c1`); ONE migration-bearing PR integrates at a time; generated names never reused. A journal-line party dimension (Q-R1 option 2) would also be a guarded-schema change and is NOT planned.

## 6. State machines, rules, permissions

* **Allocation:** requested, approved (by an independent approver), active, unallocated (a reversing record). An allocation never edits a posted document or journal. Refused states carry stable reason codes (`allocation_exceeds_open_amount`, `allocation_party_mismatch`, the currency refusal code is the name planned for the unbuilt P-FX gate; all names are TEAM).
* **Suggestion:** pure function (SRS 10): oldest due date first, deterministic ties, partial last item; the result is a PROPOSAL shown for review; never applied without an explicit approval.
* **Accounting state:** the 3.13 derived state vocabulary (D-216, D-327); a pending 3.17 entry blocks period close.
* **Statements and ageing:** read-only, as-of date, base-currency totals and document-currency columns; a document with no sealed due date is listed as "no due date" not aged.
* **Credit-limit:** Q-R6.
* **Permissions:** receivables read, allocate, approve allocation, un-allocate, credit-note and advance families, each with branch scope; none in any preset and the administrator not widened (D-268); audit events (company stream codes allocated at implementation).

## 7. Reconciliation with existing owner decisions and the playbook (applied, not re-decided)

SRS 10 and scenario 21.6 define allocation, suggestion with review, un-allocation with audit and no duplicate entry; D-211 Q3 forbids an invented advance or receivable posting; D-214 keeps financial posting closed; D-350/D-351 keep the sales side fail closed on inexact amounts. Playbook AR-26 is consistent with the SRS and gives the arithmetic examples used in the tests. AR-25 (advances) is reference only: the classification of an advance (contract liability, supplier advance, refundable deposit) is a mapping and policy question (Q-R3). AR-27 and AR-28 are not in the approved 3.17 deliverables and are listed as questions, not slices.

## 8. Questions for the owner (COLLECTED, OPEN; each has a fail-closed recommended default; none is decided here)

| ID | Question | Source gap | Recommended default (fail closed) |
|---|---|---|---|
| Q-R1 | Per-party ledger: derive it from documents and allocations (reconciled to the control account), or add a party reference to journal lines? | `docs/SRS.md` 10 requires statements per party; no source says how the ledger is attributed; journal lines carry no party column (verified absent) | Derive from documents and allocations; no journal schema change; a control-account movement not attributable to a recorded document is a reconciliation finding. |
| Q-R2 | Allocation approval: who approves (independent of the allocator), is a threshold needed, may a voucher be allocated before its own approval? | SRS 10 requires permission and audit and review before approval; no approver rule | Independent approver always; only approved vouchers and documents; no threshold. |
| Q-R3 | Advances, unallocated excess and customer deposits: account classification, and when does an advance count as revenue or a refund liability? | D-211 Q3 (no invented advance posting); AR-25 (reference) | Explicit counteraccount only (D-211 Q3); no advance mapping until the owner approves one; unallocated amounts stay open credit items. |
| Q-R4 | Credit and debit notes: separate document types or reuse of the sales/purchase return types; do they settle an invoice without cash; who approves? | SRS 10 names "إشعارات دائن/مدين" but no rules | Notes link to the original and are capped by its remaining amount; they settle only through an approved allocation; no cash effect. |
| Q-R5 | Currency differences on settlement (SRS 10 names them) | 3.18 owns the rule; D-459/OD-FIN-F open items | Refuse (`fx_settlement_not_supported`) until 3.18; no difference entry. |
| Q-R6 | Credit-limit enforcement: warn, block or approval; base (open invoices, plus uninvoiced orders, plus post-dated cheques); override permission? | SRS lists limits; `CreditLimit` is data only | Record-and-warn without refusal until answered; no sale is blocked by an invented rule. |
| Q-R7 | Ageing buckets, aging basis (due date or invoice date) and statement layout | AR-26 states due date; buckets are not given | Due date; configurable buckets (default 0, 30, 60, 90 days is a display setting, not an accounting rule); statement layout is the report designer's (3.26). |
| Q-R8 | Impairment, write-off and bad-debt in Release 1 (AR-27) | not in the ROADMAP 3.17 deliverables; playbook says log a compliance gap if outside Release 1 | Out of scope; recorded as a compliance gap; no automatic write-off or loss allowance. |
| Q-R9 | Customer/supplier offset (AR-28) | not in the deliverables; legal enforceability needs review | Out of scope; no hidden netting; no AR/AP offset entry. |
| Q-R10 | Late-payment interest, early-payment discounts, dunning | no approved source | Out of scope. |
| Q-R11 | Whether the due date of sales and purchase invoices is sealed at approval (terms read from the party role) | sealing is only a plan line in PHASE-3.15.md:48, not built; the sales side is not planned | Prerequisite P-TERMS (sealing slice in 3.15 and 3.16 Block A, see section 5); until built R1/R2 list documents as "no due date" and age nothing. |

Consolidated owner package: send as ONE package. Q-R1 gates R1/B5, Q-R11 gates R1/R2 (P-TERMS), Q-R2 gates R3, Q-R3 gates B3, Q-R4 gates R5/B4, Q-R6 gates R4/B6; Q-R5, Q-R8 to Q-R10 are confirmations of out-of-scope defaults.

## 9. Mandatory tests per slice (names are proposals; PostgreSQL unless marked; no test may be weakened later; the CI registry rises by exactly the count of each slice)

* **R1:** open amount equals document amount minus active allocations; cross-company and cross-party isolation; unsealed due date refused for ageing; permissions default-deny.
* **R2:** ageing arithmetic on the playbook example (invoices 100 + 80, receipt 60 allocated 40 + 20, residuals 60 + 60 = 120) as a test of the model, the one-cent residual, as-of-date movement; AR and EN report rendering (frontend).
* **R3:** duplicate prevention under concurrency (two allocations of one voucher; two vouchers on one invoice), retry/disconnect returns the original (scenario 21.6), over-allocation and negative amounts refused, party/company/direction mismatch refused, currency/rate mismatch refused, un-allocation writes a reversing record and an audit event, suggestion is deterministic and never self-applies, allocation creates NO journal entry (count of journal entries unchanged).
* **R4:** enforcement behaviour matches the recorded answer; with no answer: no refusal, a recorded warning.
* **R5:** link and remaining-amount cap, no stock or journal effect, production registry unchanged.
* **B2:** a voucher posts once; allocation after posting creates no second entry; re-allocation creates none.
* **B3:** unused, refunded and partly used advances; same-party scope; a mapping missing yields refusal or Pending.
* **B4:** note cannot exceed the original remaining amount; original snapshots used; no duplicate on retry; pending blocks close.
* **B5:** subledger equals control account in a randomised sequence of invoices, notes, vouchers, allocations and un-allocations; a manual control-account journal produces a finding; close blocked while a finding exists.
* **B6/B7:** per the answers; isolation matrix; counting hook once per posted effect and never on a draft, refusal or retry; the E2E scenarios (sale, receipt, allocation, un-allocation, credit note, close) end to end.
* **Web:** component and interaction tests in AR RTL and EN LTR, typecheck, production build, Tauri compile check, Playwright smoke, `tools/verify/check-qa.js`, screenshots in both locales at the three approved sizes opened and inspected, state preserved across tabs.

## 10. Risks and how the plan contains them

| Risk | Containment |
|---|---|
| A linking action creates a second cash or ledger entry | allocation is record-only, tests count journal entries before and after; scenario 21.6 |
| Subledger drifts from the control account | derived views, reconciliation and close probe (B5); manual control-account journals surface as findings |
| No party dimension on journal lines | Q-R1 default needs no journal change; option 2 is a guarded-schema change requiring owner approval |
| Over-allocation under concurrency | PostgreSQL constraints and locks (D-076 pattern), concurrency tests |
| Advances classified wrongly | D-211 Q3 default, no advance mapping without approval, Q-R3 |
| Allocation across currencies or rates | refused until 3.18 |
| Activation before the posting gates close (D-214, 3.13 S4d-8) | Block B depends on B1; Block A is record-only |
| Scope creep into impairment, offset, interest | out of scope, Q-R8 to Q-R10 |
| Migration collisions with 3.13, 3.15, 3.16 | one migration-bearing PR at a time; the lead allocates numbers at merge |
| Reports misleading in Arabic (RTL numerals, truncated columns) | shared report components, QA gates, screenshots in both locales |

## 11. What is explicitly NOT assumed

No journal party dimension; no advance or receivable posting beyond D-211 Q3; no automatic allocation applied without review; no cross-currency settlement or difference; no credit-limit rule; no impairment, write-off, offset, interest or discount; no bucket definition as an accounting rule; no change to a posted document or journal; no activation of financial posting (D-214 stays closed). Playbook rows are references only.

## 12. Verification log

Read for this document at `origin/main` `89b364c1`: `docs/ROADMAP.md` (3.16, 3.17), `docs/SRS.md` sections 7, 10, 21, `docs/PHASE-3.15.md` (pattern and sections 1 to 6), `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` AR-25 to AR-28 (and AR-12 to AR-16, AR-24 for context), `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (OR table), `docs/DECISIONS.md` rows D-202, D-203, D-204, D-211, D-212, D-213, D-216, D-350, D-351, D-471, D-472; code: `PartyRoleService.cs:32, 35, 234, 248, 249`, `CommercialEndpoints.cs:19`, file listings of `Cash/`, `Commercial/`, `CommercialAccounting/`, `tools/schema/`, and a targeted search for party columns in the ledger journal schema and model. NOT VERIFIED: SRS 5.5 text, journal-line party columns are VERIFIED ABSENT (`CompanySchema.LedgerJournal.cs`, confirmed by the independent review), whether any allocation or open-item code exists outside the searched directories, sales due-date sealing, the cash voucher fields, and any open PR touching these areas. This plan changes no code, test, schema, protected file or policy.

## P-FX status (built, inert)

`Hasm.Infrastructure.Commercial.FxSettlementGate.TryAllow` (pure, no migration, no caller yet) REVISED by the owner directive D-472 (P10): it refuses only a missing side or a missing or blank currency and a currency mismatch (`fx_settlement_not_supported` = not supported until 3.18); a same-currency settlement is allowed whatever rate each document carries, no rate equality and no tolerance, and the rate is never copied onto a settlement. The earlier open questions (exact rate comparison, base-currency document with no stored rate) are WITHDRAWN: base-currency identity (same currency, rate 1) is an engineering rule of the caller. Callers (3.15 S6, 3.16 S3/B3, 3.17 R3) are not wired. R1/R2 compare no rates (ageing and statements are per party and currency). Tests: `FxSettlementGateTests` (unit, no database).

## R1 and P-TERMS: migration need (OWNER AUTHORIZATION ITEM, no migration file written)

Checked at branch `feature/3.17-pfx` (base `4dcc8c48` plus P-FX): R1 (open-item read model) and the purchase side of P-TERMS cannot be built without a company migration, so neither was implemented (no code, no migration file).

Evidence: no `due_date`/`DueDate` anywhere under `src/backend` (search), so no document can carry a sealed due date; no `purchase_invoice` or `sales_invoice` type is registered (search); no allocation table exists (R3). R1 "refuses to age a document with no sealed due date", and the seal is the P-TERMS column. Without the column R1 could only list documents with no due date and no allocated total, which is a stub, not the planned read model.

Proposed (not allocated; the lead allocates the company number at implementation, ROADMAP says company only; physical names generated through `tools/schema/company-00NN-*.cjs --check`; names below are logical):

```sql
-- logical sketch, P-TERMS seal (additive, nullable, no backfill, no default)
ALTER TABLE commercial_documents
  ADD COLUMN due_date date NULL,
  ADD COLUMN terms_days_sealed integer NULL CHECK (terms_days_sealed >= 0);
-- seal-once rule: set only at approval by the type's approval step; a trigger or
-- the existing posted/approved immutability guard must refuse later change.
-- R1 itself needs no further DDL if the open amount is derived with a plain query;
-- allocated totals come from the R3 allocation table (separate migration, R3).
```

Needs from the owner/lead: (a) authorise the additive seal migration (Class B, exact SQL to be pinned after the schema generator output); (b) confirm Q-R11 (seal at approval from the party role `TermDays`); (c) confirm Q-R1 option 1. Until then R1 stays unbuilt. Next unblocked work that needs no migration: R2 report shapes are blocked by R1; 3.17 has no other migration-free slice besides P-FX (done).

## P-TERMS migration drafted, R1 and R2 built (inert, branch-only)

**Migration (NOT AUTHORIZED, branch only):** `0069_company_due_date_seal.sql` with generator `tools/schema/company-0069-due-date-seal.cjs`; exact SQL, impact, evidence and registry delta in `docs/PHASE-3.17-DUE-DATE-MIGRATION-AUTHORIZATION-PACKAGE.md`. It follows the sketch above except one reported deviation (the seal is dropped when a document returns to draft, because the existing re-approval path clears approval, seal and snapshots) and one addition (CHECK due date = document date + sealed days).

**R1 (built, inert):** `Hasm.Infrastructure.Receivables.OpenItemReader` (read-only; approved documents of the receivable/payable types the CALLER names, none is registered so the default is empty; sealed gross total, sealed due date or null, allocated total from `IOpenItemAllocations`, whose only implementation reports zero because R3 is unbuilt) and `OpenItemRules` (fail closed on negative amount or allocation, allocation above amount, bad currency). No permission, endpoint or frontend yet: the `company.receivables.read` family needs permission-catalog and classification pins (none in any preset).
**R2 (built as pure functions):** `AgeingCalculator` (due-date basis, buckets 0 / 30 / 60 / 90 as a display configuration per Q-R7 = A, D-530; per party and currency, no cross-currency sums; a document with no sealed due date is listed under "no due date" and never aged; documents dated after the as-of date and fully allocated documents are left out) and `StatementBuilder` (one party, one currency, opening, running balance, closing; the caller supplies the sign).

**Open questions (not decided, ARQ for the lead; no accounting rule was invented):**
* Q-PT-1: is "the invoice date" for the due date the document date, or the supplier document date (purchase header) for purchase invoices? Implemented: the document date (the CHECK ties the sealed date to it).
* Q-PT-2: are sales and purchase invoices sealed by the same generic columns (implemented) or per type?
* Q-PT-3 (R2): as-of ageing uses the CURRENT allocated total because allocations are undated (R3 unbuilt); a historical as-of report needs dated allocations (R3).
* Q-PT-4 (R2): the sign convention per document type (receivable versus payable, invoice versus credit or debit note) and the document type classification belong to the type registrations of 3.15/3.16; the statement takes a signed amount from the caller. Base-currency totals need the document rate and are NOT in R2 yet (document-currency rows only).
* Q-PT-5: the default bounds 30/60/90 are a display configuration; where it is stored (company setting or report parameter) is open.

# Phase 3.15 slice S5: goods receipt posting (separate mode), receipt valuation record - DESIGN AND DRAFT ONLY

Status: **design for review. No migration is built, no number is allocated, no code changed.** S5 needs a company migration (Class B under ODP-01 B: accounting, audit-linked guards, permission), which needs the owner's individual authorization of the exact diff (`docs/INTEGRATION-STATUS.md`, owner-decision register). The draft SQL is `docs/drafts/0068_company_receipt_valuation.sql.draft` (placeholder readable names; the real file is produced by a generator with opaque names as for 0066). Numbers: company 0067 is held by the PA-3 draft (`docs/drafts/0067_company_reversal_dimension_guard.sql.draft`); this migration would be the NEXT free number after whichever migration merges first; nothing is reserved here.

## 1. Sources (all read, none changed)
`docs/PHASE-3.15.md` section 4 (receipt valuation record), section 5 row S5, sections 6 to 8, section 7.1 (in-transaction link entry point); D-205 (owner text: explicit, approved per-line valuation supported by the linked PO snapshot or verified receipt information; missing or ambiguous refused), D-313 (**Q-P4 a1 + b1 + c1**, Q-P8 B, Q-P11 option 2), D-206 (approver independence), D-201 (over-receipt tolerance 0, short close), D-203/D-204 (proportional allocation with residual to the final document), D-051 (an approved receipt is never edited or cancelled); S4 (PR 730, merged: `PurchaseCounterRequest` credits GRNI); S4a mapping (company 0066).

## 2. What is already settled (no new owner decision needed)
* (a) approver: an independent holder of the valuation permission, never the creator, last editor or submitter of the receipt.
* (b) PO-linked line: PO line sealed net after line discount times quantity received now over ordered quantity, rounded to the base-currency minor unit; the residual goes to the receipt that completes the line (ordered quantity less what was closed short, D-201); a PO snapshot with an unallocated document-level discount or tax, a different currency or rate, or a line without a sealed amount is refused as ambiguous.
* (c) receipt without a PO (Q-P8 B: separate mode only, with verified information): an explicit per-line base-currency amount entered by the creator, approved as in (a), with at least one source attachment.
Reading note (TEAM, for the reviewer): "explicit per-line amount" in (c) and "derived amount" in (b) are both stored as the SAME sealed per-line amount with a basis code, so `StockPostLineInput` receives exactly one amount per line.

## 3. Proposed objects (additive, forward-only)
| Object | Purpose |
|---|---|
| `ReceiptValuation` (append-only) | one row per approved receipt document line: document id, line no, base-currency amount (NUMERIC(19,4)), basis (1 `po_snapshot`, 2 `verified_information`), linked PO document and line (null for basis 2), derivation inputs for basis 1 (PO line net, ordered quantity, quantity received now, residual flag), valuation approver, approval time, attachment count for basis 2, `TxId`, content hash |
| guard trigger (insert) | the row is written only in the transaction that approves the receipt and creates the stock posting; approver differs from creator, last editor and submitter of the receipt (read from the document); basis 1 requires a PO line link and re-derives the amount from the sealed PO snapshot (proportional, rounding, residual) and refuses a mismatch; basis 2 requires no PO link and at least one attachment; amount is positive |
| append-only trigger | UPDATE, DELETE, TRUNCATE refused (same pattern as 0066 version rows) |
| deferred commit trigger | every approved receipt line has exactly one valuation row whose amount equals the stock posting line amount (the sealed provenance equals the amount posted) |
| runtime grants | SELECT and INSERT only |
Permission codes (code catalog, in no preset, D-254): `company.purchasing.receipts.value` (approve a valuation). A preset needs its own system migration (not part of S5).

## 4. Service work (no migration, after authorization)
Registration of `goods_receipt` in the production composition with its default numbering prefix and the test that a purchase type never issues an empty prefix; approval: create, submit and approve the stock document in the same transaction through `PostInWorkAsync` with `PurchaseCounterRequest(pinnedVersionId)` (S4), write the valuation rows, call the counting hook (no-op until 4.2); refuse tracked items and any line that would settle a negative-stock obligation (S4 already refuses the variant); replay: the caller MUST verify the existing posting is a purchase posting (S4 plan L-4).

## 5. Open items for the owner or the reviewers (no new owner question is created)
1. The exact wording of the permission code and who may hold it is TEAM (PW-A split already answered).
2. Whether the PO-linked derivation is re-computed in PostgreSQL (recommended, as the guard above) or only in the service: the recommendation is both; a second implementation of the rounding rule is the cost.
3. Class B authorization of the exact diff, requested once when the generated migration exists and has passed the independent accounting and database-safety reviews.

## 6. Tests planned (counts reported at build time)
Unit: derivation and rounding matrix (partial, final residual, short-closed line, ambiguous snapshot). PostgreSQL (isolated 5433 only): lifecycle with one stock effect and one journal (Dr inventory, Cr GRNI); independence matrix; mismatching amount refused by the guard in SQL; append-only; 16 concurrent receipts against one PO line (tolerance 0); rollback of the whole approval on any refusal; retry creates no duplicate; generic receipt and issue postings bit-identical; new class needs a registry line (standing policy).

## 7. Why this is not built now
It is a Class B migration. Per the lead's instruction the slice is designed and drafted only. S6 to S8 and S10 each need a company migration of their own and follow S5; S9 reads receipts and invoices (not built); S11 is a UI slice (Codex or a registered row); S12 hardening follows. Every slice after S4 is therefore blocked by an authorization, none by an open owner QUESTION.

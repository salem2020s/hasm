# Reconciliation: Local V2 inert ClosingRateConfirmation vs the 0082 FX rate sources candidate (2026-12-15)

Scope: `src/backend/Hasm.Infrastructure/Ledger/FxRates/ClosingRateConfirmation.cs` against `docs/strategy/mig/final/company/0082_company_fx_rate_sources.sql.candidate` (generator `company-0082-fx-rate-sources.cjs.draft`), `FXQ-6-RESOLUTION-2026-12-15.md` (D-663), D-659/D-660, Q-FX-004/005/006. Still INERT: no route, no DI, no catalogue change, no migration, no SQL; no accounting rule invented. The 0082 candidate is a draft, NOT authorized; nothing here depends on its exact bytes.

| # | Mismatch (model before) | 0082 candidate | Resolution in this change |
|---|---|---|---|
| 1 | Migration reference "MIGRATION-REQUEST-1 / Class B migration" | final number 0082 (D-659) | comment now names the 0082 candidate |
| 2 | Status Proposed/Confirmed only | status 1 proposed, 2 confirmed, 3 superseded, 4 rejected | enum extended with the same numeric codes; superseding and rejecting NOT implemented (see gaps) |
| 3 | Free-text `SourceLabel` (100 chars), no source id | `source_id` FK to the rate-source table (kind observed: required), `source_reference` (200) | `SourceId` (Guid?) replaces the label; required for spot and closing (`source_required`); optional for estimated; reference cap 200 kept |
| 4 | No evidence field | `evidence_reference` (1..200) required for every kind | `EvidenceReference` required (`evidence_required`, `evidence_too_long`) |
| 5 | Estimate note on a non-estimated kind silently dropped; cap 500 | observed kind must have NO estimate note (DB refuses); note cap 2000 | refused with `estimate_note_not_allowed`; cap 2000; estimated still needs note AND evidence |
| 6 | Uniqueness only for closing rows | one confirmed rate per currency, kind and effective date (any kind) | in-memory store keyed by (company, currency, kind, as-of); stable code `closing_rate_already_confirmed` kept for compatibility (also used for other kinds; the code name is a documented wart) |
| 7 | Spot confirmation allowed | a confirmed spot rate must link a posting rate of 0008 (`posting rate link`, FXQ-1); the link is not modelled | spot confirmation refused fail closed (`spot_rate_confirmation_not_supported`); FXQ-6: no code exists to confirm spot/estimated |
| 8 | Estimated confirmation refused | DB allows status 2 for estimated; Q-FX-006 (exchangeability) is OPEN | unchanged, fail closed (`estimated_rate_not_confirmable`) |
| 9 | Permission codes in comments | existing: `company.exchangerates.create` (enter), `company.exchangerates.closing.approve` (confirm closing) | unchanged, both exist in the catalogue; FXQ-6 proposals (`company.fxclassification.approve`, `company.exchangerates.spot.approve`) are PROPOSALS only and are NOT referenced as existing |
| 10 | Maker-checker | decider differs from enterer (DB CHECK) | already equal (`independent_confirmation_required`) |
| 11 | Company scope | per-company database, no company id column | model keeps the company id as an in-memory scoping key only; the production adapter maps to the company database |
| 12 | Rate scale | numeric(20,10) | `ExchangeRateValidator` normalizes to `CurrencyMath.RateScale`; no change |
| 13 | `RateKind` numbered 0/1/2 (review M-1; flagged in local-v2-integration-report) | kind table: 1 spot, 2 closing, 3 estimated | enum numbered 1/2/3 (pinned by test); a `(short)Kind` adapter is now correct |
| 14 | `Revision` (optimistic concurrency, starts 1, advances by one), `DecisionNote` (1..500, required for rejection), `SupersededBy`, posting-rate link not modelled (review L-4) | columns present | not modelled; implied by gaps 1 and 4; `Revision` is for the future adapter. `default(RateRecordStatus)` is 0 (undefined) and is treated as not confirmed (fails closed) |

## Duplicate inert model (review L-3)
`Ledger/Fx/FxContract.cs` is a parallel inert model of the same 0082 tables (kinds 1..3, supersession/rejection rules). Whether `ClosingRateConfirmation` is dropped or adapted into it is an OPEN decision of the lead, not decided here; until decided, both must be kept in step with 0082 (kind codes already agree).

## Documented fail-closed gaps (0082 is silent or the model cannot enforce)
1. Superseding (3) and rejecting (4) a rate: 0082 defines the states and the commit-time supersession trigger but names no permission code and no workflow; nothing implemented, a Proposed rate can only be confirmed.
2. Source existence/active flag: no rate-source store port exists in the model (the DB FK enforces it); the application slice must check the source is active (`rate_sources.is_active`).
3. Currency existence (FK to the currency table) and decision-time rules (not in the future, not before entry, database clock): enforced by the database only.
4. Posting-rate link for a confirmed spot rate (0008) and the spot/estimated confirmation duty: needs the owner decision on the FXQ-6 proposals; until then refused.
5. Classification approval (`company.fxclassification.approve` has no catalogue entry): out of this model.
6. The future adapter must keep the revaluation read to CONFIRMED CLOSING rates only (`RequireUsableForClosingAsync`).

## Verification
Unit tests in `tests/unit/Hasm.Infrastructure.Tests/Lw19/ClosingRateConfirmationTests.cs` (15). Mutation proof (each mutant killed by exactly one failing test): spot-refusal removed, estimate-note refusal removed, uniqueness reverted to closing only, source requirement removed. No PostgreSQL run.

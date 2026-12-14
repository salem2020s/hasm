# DS-08 Foreign exchange: closing-rate confirmation, remeasurement run, difference reports (3.18 g)

Label: PHASE-DERIVED (`docs/PHASE-3.18.md` findings F1-F15, slice table "(g) Screens"), derived, needs fidelity review (no approved analogue except the built `ExchangeRates.tsx`; G1 OPEN), PARTIALLY BLOCKED: the APIs of slices (c)-(f) are not built and no contract file exists; Q-FX-008 open. This spec fixes layout and states only; field lists are bound to the phase document's rules and are NOT final until the contract lands. No accounting rule is introduced: every figure shown comes from the server.

## 1. Existing
`pages/ExchangeRates.tsx` (rate setup) stays. Add to the rate record form (when the contract carries them): flag `closing` and recorded source label `L` (free text), reference `M`, independent confirmation (user + date, read-only), flag `estimated (21.19A)` with method note `Fluid` and disclosure text (F10, F11). HASM never proposes an estimate.

## 2. Screens
(a) **Closing-rate confirmation** (per period end): currency list table: currency, rate at period-end date (record effective AT that date; no stale fallback: a currency without one shows a blocking row "no closing rate: run refused"), source, confirmed-by; action Confirm (independent confirmer rule shown as explanation if the same user).
(b) **Remeasurement run**: parameters: period-end date `S`, currencies multi-select (NEW SHARED COMPONENT REQUEST (Cloud-owned, packages/ui): MultiSelectPicker; fallback = `SearchPicker` adding to a removable `DataTable` list); Preview (server dry run) -> table per account/currency/item/party: foreign balance, closing rate, target base, current carrying, difference (delta method F8; a re-run shows zero rows = "nothing to post", idempotent F9); journal preview region (Dr/Cr exchange gain/loss accounts from the company mapping; missing mapping = blocking state naming the missing mapping). Approve by independent approver. Tabs: "Preview", "Journal", "Exclusions" (non-monetary items listed with reason, F6/F7).
(c) **Difference reports**: realized differences (settlement document, pair of rates, released carrying, difference) and unrealized; rounding residuals listed separately and never labelled "exchange difference" (F5); DS-01 pattern.

## 3. States
Gated until the owner activates 3.18; closed period; missing mapping; `fx_difference_not_supported` refusal text; partial data; read-only after approval.

## 4. Acceptance
Delta not reversal wording (F8) used consistently; no client rate/amount arithmetic; difference sign shown by text (gain/loss) not colour only; Arabic and English column headers from the IAS 21 terminology list in `revision-6/terminology.psv` where present (verified in this correction: `terminology.psv` holds only "Exchange rate"; closing rate, remeasurement, exchange gain/loss, realized/unrealized have NO glossary entry, so each needs an entry in `docs/QA/GLOSSARY.md` with independent review BEFORE the screens are built); three sizes.
Traceability: SRS 5.7, 10.3, 5.6, 19.8; ROADMAP 3.18; D-472 P10, D-527 ODP-20; F1-F15.

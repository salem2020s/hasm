# MIGRATION-REQUEST-1 (LW-M19 M-B, Class B company migration) — owner/Cloud authors; Local writes no schema

Purpose: persist `SourcedRate` (see `Ledger/FxRates/ClosingRateConfirmation.cs`, PHASE-3.18 slice c).

Proposed table (opaque physical naming per company schema convention):
- id uuid PK; currency_code char(3) NOT NULL; kind smallint NOT NULL (0 spot, 1 closing, 2 estimated);
  rate numeric(20,10) NOT NULL CHECK (rate > 0); as_of date NOT NULL;
  source_label varchar(100) NOT NULL (non-blank); source_reference varchar(200) NULL; estimate_note varchar(500) NULL
  CHECK (kind <> 2 OR estimate_note is not null);
- entered_by uuid NOT NULL; entered_at timestamptz NOT NULL; status smallint NOT NULL (0 proposed, 1 confirmed);
  confirmed_by uuid NULL CHECK (confirmed_by IS NULL OR confirmed_by <> entered_by); confirmed_at timestamptz NULL.
- Immutability: trigger refusing UPDATE other than proposed->confirmed (sets confirmed_by/at only) and refusing DELETE.
- Index (currency_code, kind, as_of).

Permissions (FINAL, in the catalogue, in no preset, not enforced; the provisional names `company.fx.rates.enter/confirm` are NOT adopted, D-639/D-642): entering a rate = `company.exchangerates.create`, confirming a closing rate = `company.exchangerates.closing.approve` (privileged, separate from enter).
Port rules added after the intake review (M-2): every store operation is company scoped; `TryConfirmAsync` is ONE atomic compare-and-set (Proposed to Confirmed) that also enforces a unique partial index on confirmed closing rows per (currency, kind, as-of); currency must differ from base; as-of not in the future; Estimated rates cannot be confirmed and are never usable for closing until Q-FX-006 is decided; confirmer differs from enterer.
Open owner questions: PHASE-3.18-OPEN-QUESTIONS items 1-5 remain open; this slice invents no source/selection/fallback.
No PG test class is added until the migration exists (P-05).

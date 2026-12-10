# FX rate validation audit (2026-12-10)

Owner directive (binding): removing exchange-rate EQUALITY restrictions does NOT authorize invalid rates. Missing, zero, negative or otherwise invalid rates are rejected wherever a valid rate is required, through ONE central validator, and no posting or settlement path bypasses it. Legitimate differences between a document's historical rate and a settlement rate stay allowed (IAS 21.21-23); cross-currency settlement stays fail-closed until Phase 3.18 (`FxSettlementGate`, P-FX). No accounting rule, migration or activation changed.

Central validator: `ExchangeRateValidator` (`src/backend/Hasm.Infrastructure/Ledger/ExchangeRateModel.cs`). Valid = present, > 0, <= `CurrencyMath.MaxRate` (9 999 999 999.9999999999), at most `RateScale` (10) decimals, never silently rounded. Stable code `invalid_exchange_rate`; existing field codes (`required`, `must_be_positive`, `out_of_range`, `too_many_decimals`) kept for clients. `CurrencyMath.ConvertToBase` now refuses an invalid rate (`InvalidExchangeRateException`). Guard: `ExchangeRateValidatorTests.No_backend_rate_path_bypasses_the_central_validator`.

## Bypass audit (src/backend)

| Path | Where the rate enters | Validation before | Gap found | Now |
|---|---|---|---|---|
| `Ledger/ExchangeRateModel.cs` `ExchangeRateValidation.TryNormalize` (manual rate entry, API `POST company/exchange-rates`) | request body | inline chain (required, >0, max, scale) | duplicated logic | delegates to the validator |
| `Ledger/ExchangeRateService.EnterAsync` / `ResolveAsync` | entry persisted; resolve reads the stored row | entry validated; resolved row not re-checked | a corrupt or hand-edited row (DB has its own constraints, see schema) would flow into posting | callers re-validate the resolved rate |
| `Ledger/JournalService` manual override (`RateOverride`) | journal line input | >0, <=max, scale (inline) | duplicated | uses `Check` (historical code `out_of_range` kept for <=0 and too large) |
| `Ledger/JournalService` resolved rate (line posting, allocations) | `ResolveAsync` | only "missing" (null) | zero/negative stored rate would convert silently | `invalid_exchange_rate` field error; `ConvertToBase` also guards |
| `Ledger/JournalService` DB message mapping (`exchange_rate_invalid`) | DB exception text | n/a | second legacy code for DB-originated refusals | unchanged (see Q1) |
| `Commercial/CommercialDocumentService.ResolveRateAsync` (document quote, snapshot, fingerprint) | `ResolveAsync`; base currency returns 1 | missing only | same as above | `invalid_exchange_rate` on the currency field |
| Commercial approval/seal (`CompanySchema.CommercialApproval`) | stored `ExchangeRate` snapshot | snapshot written only from the quote | none (server-produced, never client) | covered by the quote path |
| `CompanyConfigurationService` base-currency change | none (reads existence of rate rows) | refuses while rates exist | none | unchanged |
| `Api/Company/ExchangeRateEndpoints`, `CommercialEndpoints`, `Program.cs` | formatting/echo only | n/a | none | unchanged |
| Reports (`LedgerReportService`, `LedgerReportDocuments`) | read stored line rate | n/a (display) | none | unchanged |
| Tax (`TaxEngine.RatePercent`) | tax percentage, not an FX rate | own check | out of scope | unchanged |
| Settlement/allocation (3.15 S6, 3.16, 3.17) | not on main | n/a | no code on main calls a rate | see note below |

Other places that read "rate" in the backend (permission names, approval conditions `RateOverride` boolean) do not carry an FX rate.

## Note for `FxSettlementGate` callers (branch `origin/feature/3.17-pfx`, not edited here)

`FxSettlementGate` ignores the rate on each side by design (D-472). Its callers (3.15 S6, 3.16 S3/B3, 3.17 R3) must therefore NOT rely on the gate for rate validity: before using any rate in a settlement or allocation they must call `ExchangeRateValidator.RequireValid` / `CheckForCurrency(currency, baseCurrency, rate)` (base currency identity 1 only for the same currency), with the stable code `invalid_exchange_rate`. A differing but valid rate on the same currency stays allowed; a settlement is never given a rate copied from the document unless validated. The `docs/PHASE-3.17.md` P-FX row should state this when that branch next changes.

## Questions (no decision taken)

- Q1 (resolved, D-555): legacy `exchange_rate_invalid` stays mapped; `invalid_exchange_rate` is exposed at the API with a bilingual message.
- Q2 (owner-optional, NOT implemented, business policy): Is a lower bound above `0.0000000001` (a "sane" minimum) wanted, or a plausibility band versus the previous rate? Not decided; only positivity, range and scale are enforced.

## Test registry deltas (counts not edited)

New unit class `ExchangeRateValidatorTests` (Hasm.Infrastructure.Tests, no PostgreSQL): 8 facts and 2 theories (15 test cases). No PostgreSQL test class added.

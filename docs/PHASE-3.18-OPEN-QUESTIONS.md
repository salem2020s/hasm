# Phase 3.18 open questions (slice b arithmetic library)

`FxDifferenceArithmetic` (pure, unwired) implements only what AR-29..31 state. Not decided, not implemented; owner/ARQ answers needed before slices (d)-(f):

1. Revaluation by reversal vs delta (AR-30 "reversals or delta next close"): the library only subtracts a caller-supplied carrying from the closing-rate value; it does not choose a basis.
2. Monetary vs non-monetary classification source (AR-30/31): no classification is made; AR-31 monetary/refundable deposits are not handled.
3. Rate source and lack-of-exchangeability case (AR-30): rates are inputs; no source, selection or fallback.
4. Residual rounding (OR-20, AR-30): only the final settlement releasing the exact remaining carrying is implemented (AR-29 "exact residual"); intermediate releases round half away from zero (existing CurrencyMath rule). Any other residual policy, and where a rounding residual is posted, is open.
5. Presentation-currency translation (AR-31/3.24) is not covered.

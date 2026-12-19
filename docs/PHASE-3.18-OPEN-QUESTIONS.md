# Phase 3.18 open questions (slice b arithmetic library)

ANSWERED (canonical): Q-FX-004 ACCEPTED-CONDITIONAL (FX-1), Q-FX-005 ACCEPTED-CONDITIONAL (FX-2), Q-FX-002 ACCEPTED-APPROVED (FX-3 rate sources; Q-FX-006 and Q-FX-003 stay OPEN as external evidence), Q-FX-001 ACCEPTED-APPROVED direction (FX-4), Q-FX-008 ACCEPTED-RECOMMENDED (FX-5), see QUESTION-REGISTER.md; this document's OPEN label is stale.


`FxDifferenceArithmetic` (pure, unwired) implements only what AR-29..31 state. Not decided, not implemented; owner/ARQ answers needed before slices (d)-(f):

1. Revaluation by reversal vs delta (AR-30 "reversals or delta next close"): the library only subtracts a caller-supplied carrying from the closing-rate value; it does not choose a basis.
2. Monetary vs non-monetary classification source (AR-30/31): no classification is made; AR-31 monetary/refundable deposits are not handled.
3. Rate source and lack-of-exchangeability case (AR-30): rates are inputs; no source, selection or fallback.
4. Residual rounding (OR-20, AR-30): only the final settlement releasing the exact remaining carrying is implemented (AR-29 "exact residual"); intermediate releases round half away from zero (existing CurrencyMath rule). Any other residual policy, and where a rounding residual is posted, is open.
5. Presentation-currency translation (AR-31/3.24) is not covered.

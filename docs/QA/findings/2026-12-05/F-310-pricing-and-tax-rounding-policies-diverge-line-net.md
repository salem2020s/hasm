# F-310 Pricing and tax rounding policies are configured independently: the tax engine re-rounds the line net differently from the pricing engine

- **Finding ID:** F-310
- **Title:** Sales/purchase line net is rounded twice under two independently configured policies (pricing: always half-away-from-zero at pricing `MoneyDecimals`; tax: configurable HalfEven / own `MoneyDecimals`), so the sealed line net and the tax snapshot net can disagree
- **Severity:** Medium
- **Classification:** Confirmed defect (configuration-dependent)
- **Area:** (a) tax calculation / rounding; commercial documents; commercial accounting
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Commercial/CommercialDocumentService.cs:476,485-487,491,494-495,512-514` (quote: line net from pricing, tax lines from `qty x NetUnitPrice`, header totals from the tax engine)
- `src/backend/Hasm.Infrastructure/Pricing/PricingEngine.cs:126-149,174-175` (`LineNet = ExactLine(net, qty, policy.MoneyDecimals)`, fixed half-away-from-zero)
- `src/backend/Hasm.Infrastructure/Taxes/TaxEngine.cs:42-50,128-129` (line amount re-rounded with `policy.Mode` and the TAX policy's `MoneyDecimals`)
- `src/backend/Hasm.Infrastructure/Taxes/TaxConfigService.cs:493-495` and `src/backend/Hasm.Infrastructure/Pricing/PricingConfigService.cs:101-102` (each policy validated alone; no cross-check)
- `src/backend/Hasm.Infrastructure/CommercialAccounting/CommercialRevenueAccountingEffect.cs:139`, `CommercialReconciliationEffect.cs:57` (`t.Net != net` -> Pending)

## Evidence
CommercialDocumentService.cs:485-487 (sale path; the purchase path at 475-476 is identical):
```csharp
lines.Add((System.Text.Json.JsonSerializer.Serialize(snapshot), snapshot.ContentHash, snapshot.Result.LineNet));   // stored line net = PRICING line net
...
taxLines.Add(new TaxLineInput(n + 1, line.Quantity, snapshot.Result.NetUnitPrice, 0m, false, tax.Value!.Components));   // tax engine recomputes qty x unit price
```
CommercialDocumentService.cs:494-495: document `TotalNet/TotalTax/TotalGross` = `taxSnapshot.Result` (tax engine), while line nets (512-514) = pricing `LineNet`.

PricingEngine.cs:174-175 / 143: `var line = ExactLine(net, request.Quantity, policy.MoneyDecimals);` ... `if (rem * 2 >= divisor) q += 1; // half away from zero`

TaxEngine.cs:128-129: `var amount = (w.P.Quantity * w.P.Price - w.P.Discount) * scale; var line = RoundUnits(amount, policy.Mode);` with `RoundUnits` honouring `HalfEven` (line 49) and `scale = 10^policy.MoneyDecimals` of the TAX policy.

TaxConfigService.cs:493-495 accepts any `MoneyDecimals` 0..6 and `Mode` HalfEven; PricingConfigService.cs:101-102 accepts any 0..6; nothing requires them to agree.

CommercialRevenueAccountingEffect.cs:139: `if (q <= 0m || t.Net != net || ...) return (null, Fail);` (Fail = `accounting_snapshot_not_representable`).

## Worked examples
1. Mode divergence. Pricing policy PriceDecimals 3, MoneyDecimals 2. Tax policy MoneyDecimals 2, **HalfEven**, PerLine, VAT 15 %. Line: qty 3, NetUnitPrice 0.835, exact 2.505.
   - Pricing LineNet = 2.51 (half away).
   - Tax engine net = 250.5 units -> HalfEven -> 250 -> **2.50**; VAT = 0.375 -> HalfEven -> 0.38.
   - Stored line net 2.51, header TotalNet 2.50, TotalTax 0.38, TotalGross 2.88 (lines suggest 2.51 + 0.38 = 2.89). Revenue effect: `t.Net (2.50) != net (2.51)` -> document Pending `accounting_snapshot_not_representable`.
2. Decimals divergence (no midpoint needed). Base currency with 3 minor units (e.g. KWD/BHD/OMR), pricing MoneyDecimals 3, tax MoneyDecimals 2. qty 1 x 10.125: pricing LineNet 10.125, tax net 10.13 -> every such line mismatches; VAT 15 % computed on 10.13 (1.52) instead of 10.125 (1.51875 -> 1.519 at 3 dp).

## Impact
- Approved invoices whose header total (customer-facing) differs from the sum of the line nets; tax is computed on a net that is not the line net shown.
- The accounting effect fails closed (Pending), and per D-351 a pending document blocks the period close; there is no approved recovery path yet (S4d-8). With HalfEven the failure is sporadic (only midpoint lines), so it surfaces late in production.
- This is NOT the inexact-gross case of D-351 (owner decision): the amounts are exact; the divergence is created by HASM itself rounding the same quantity twice under two policies.

## Recommended action
Pass the sealed pricing line net to the tax engine as the line amount (e.g. quantity 1 x LineNet, or an explicit `LineAmount` input) so the net is rounded exactly once; and/or validate at policy save (and at quote time) that the tax policy's `MoneyDecimals` equals the pricing policy's `MoneyDecimals` and that the tax mode cannot cause a different net. Add a refusal code at submit (`rounding_policy_mismatch`) rather than letting the document reach approval and stall in Pending.

## Owner approval required
No for the validation/fail-early fix (no accounting rule changes; it only removes a double rounding). Yes only if the owner wants HalfEven to govern the line net (that would change the pricing rounding rule).

## Confidence
High (traced code paths; example 1 is arithmetic from the quoted formulas).

## Proposed verification tests
- Integration: tax policy HalfEven/2 dp, pricing 3/2 dp, qty 3 x 0.835 -> assert submit either refuses or produces TotalNet == sum(LineNet) and the revenue effect is not Pending.
- Integration: pricing MoneyDecimals 3, tax MoneyDecimals 2 -> same assertions.
- Unit: for random qty/price, `TaxEngine` line net == `PricingEngine` LineNet whenever the policies are declared compatible.

## Duplicate check
Searched AUDIT-SUMMARY.md and F-100..F-240 (none on tax/pricing rounding); `docs/DECISIONS.md` D-348/D-351/D-352 (D-351 covers inexact gross amounts, not a pricing-vs-tax net mismatch), `docs/INTEGRATION-STATUS.md` OWNER-2026-12-02-S4D-4-GROSS, `docs/ROADMAP.md` OD-8 (inclusive prices; different topic); grep for HalfEven in commercial tests found none.

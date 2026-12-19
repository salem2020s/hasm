# F-311 A line with no matching tax rule is silently untaxed (expired, not-yet-valid, mis-typed or class-narrowed rules give 0 tax with no warning)

- **Finding ID:** F-311
- **Title:** Tax resolution treats "no candidate rule" as an untaxed line; the document is sealed and its revenue posted with zero output tax and no warning
- **Severity:** Medium
- **Classification:** Improvement opportunity (behaviour is intentional and unit-tested, but it is a tax-compliance gap with no owner decision recorded)
- **Area:** (a) tax-rule resolution, rate/rule effective dating, exemptions
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Taxes/TaxResolver.cs:47-52,82` (candidates filtered by active/date/doc type/operation/class; an empty candidate set returns an empty component list)
- `src/backend/Hasm.Infrastructure/Taxes/TaxConfigService.cs:532-549` (`ResolveInWorkAsync` returns Ok with the empty list)
- `src/backend/Hasm.Infrastructure/Commercial/CommercialDocumentService.cs:472-487` (empty components passed straight to the engine)
- `src/backend/Hasm.Infrastructure/CommercialAccounting/TaxRecognitionMatrix.cs:83-84,91` (an all-empty snapshot is "untaxed" and accepted under any trigger)
- `tests/unit/Hasm.Infrastructure.Tests/TaxResolverTests.cs:49-54` (pins the empty result for inactive, expired, not-yet-valid, other doc type, other operation)

## Evidence
TaxResolver.cs:47-49:
```csharp
var candidates = rules.Where(r => r.IsActive && r.ValidFrom <= date && (r.ValidTo is null || date <= r.ValidTo)
    && string.Equals(r.DocumentType, context.DocumentType, StringComparison.Ordinal) && string.Equals(r.Operation, context.Operation, StringComparison.Ordinal)
    && (r.ItemClassId is null || r.ItemClassId == context.ItemClassId) && (r.PartyClassId is null || r.PartyClassId == context.PartyClassId)).ToArray();
```
No check follows for `candidates.Length == 0`; `components` is returned empty (line 82).
TaxRecognitionMatrix.cs:83-84: `// a snapshot with no tax component at all (an untaxed document) has nothing to recognise` / `var untaxed = ... l.Components is { Count: 0 }`.
TaxResolverTests.cs:50: `Assert.Empty(Resolve(Ctx(date: "2026-03-01"), rates, Rule(Vat, 1, to: "2026-02-28"))); // expired`.

Contrast: the resolver refuses ambiguity (`ambiguous_tax_rule`) and a missing rate (`no_tax_rate`), and the Phase 3.10 contract says "every ambiguity is a refusal, never a guess"; but absence of any rule is neither refused nor surfaced. An explicit "not taxable" is already expressible (rule with `TreatmentOverride = Exempt/ZeroRated/NotApplicable`), so silence is not needed to model untaxed supplies.

## Worked example
Company VAT rule: doc type `sales_invoice`, operation `sale`, item class "standard-rated", 15 %, ValidTo 2026-12-31 (or: rule restricted to item class "standard-rated" and a new item never assigned a class).
- Invoice dated 2027-01-02 (or the unclassified item), net 1,000.00.
- Resolver: no candidate -> `[]`; engine: TaxTotal 0.00, TotalGross 1,000.00; matrix: untaxed -> Ok.
- Posting: Dr Receivable 1,000.00 / Cr Revenue 1,000.00. Output VAT of 150.00 is never invoiced or recognised; the snapshot looks identical to a genuinely out-of-scope supply (no Exempt/NotApplicable component recorded for the tax return).

## Impact
Under-charged and under-declared output tax, discoverable only at the tax-return stage; the sealed snapshot cannot distinguish "configured as not taxable" from "misconfigured". The same applies to the purchase path (input tax not reclaimed). Rule expiry by `ValidTo` is a realistic trigger (rate changes are modelled by rate versions, but rules also carry dates).

## Recommended action
Owner decision: either (a) refuse submit with `no_tax_rule` when no rule applies to a line for a taxable document type (untaxed supplies must be configured explicitly via a NotApplicable/Exempt override rule), or (b) keep the behaviour but seal an explicit `NotApplicable` marker plus a visible warning on the document and in the tax configuration screen ("document types/item classes with no rule"). Option (a) matches the existing "refusal, never a guess" contract.

## Owner approval required
Yes: it changes tax behaviour of documents (business rule), SRS 6.1/6.2.

## Confidence
High that the behaviour exists (code + pinned tests); medium on severity (depends on whether the owner considers absence = untaxed acceptable).

## Proposed verification tests
- Integration: rule with ValidTo yesterday, submit invoice today -> expect refusal or explicit NotApplicable component + warning (currently: TaxTotal 0, accepted).
- Integration: item without tax class, rule narrowed to a class -> same.
- Report test: list of active document types/operations without any rule for a date.

## Duplicate check
Searched AUDIT-SUMMARY.md and F-100..F-240 (no tax findings); `docs/DECISIONS.md`, `docs/ROADMAP.md` (OD-8 is about inclusive prices only), `docs/INTEGRATION-STATUS.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md`, `docs/PHASE-3.10.md` (describes candidate filtering but not the empty-set outcome as an owner decision); grep "no rule|untaxed" in docs.

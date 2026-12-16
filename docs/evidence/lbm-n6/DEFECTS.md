# N-6 defects and Local wiring requirements

No production defect found on head f9a8bdc51 in the code under the three guards.

## Local wiring requirement (L-2)
The future `ISalesReturnFactsSource` adapter MUST return `null` from `ReadOriginalSnapshot` (not a zero `SalesReturnAmounts`) when the sealed total tax (or net/discount) is NULL, unreadable or unsealed. `SalesReturnAmounts` holds non-nullable decimals, so a zero snapshot would be accepted as a valid sealed zero-tax return. Guard: `Sales/SalesTaxFailClosedTests` proves a null snapshot is refused (`CostNotProvable`) for partial, final and tracked originals.

## Recorded only (L-3)
`BundleLineRedactionRevisionTests` is flaky (pre-existing, unrelated to N-6); not changed here.

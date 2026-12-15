# P-PUR requests to Cloud (nothing registered here)

1. Wiring: bind `IExpectedTaxSource` to `UnconfiguredExpectedTaxSource` only; a real source needs the tax regime evidence (OR-19, V-18, Q-TAX external). The gate now also refuses an unusable source answer (`expected_tax_source_answer_unusable`); list that code with the other refusal codes when the API contract is drafted.
2. Landed cost and return planning are pure plans. Posting, document types (sign/side), permission codes for landed-cost documents (contract section on permissions: view, create, submit, approve, execute; privileged, in no preset) and DI are Cloud items (G-04/G-05).
3. Independent accounting review (Opus) of `LandedCostAllocation.cs` against contract section 6 is requested; this record found no deviation.
4. Optional owner question: whether a second allocation rounding rule is wanted (only largest remainder is recorded).

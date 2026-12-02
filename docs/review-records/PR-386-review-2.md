# Review record: PR 386, review 2

- Head reviewed: c06ea1745b24989fad1bb07559b6a6d6a158afdc (review 1 was of 09772831). Reviewer: independent Opus-family subagent (same reviewer session as review 1, re-confirming the full diff and the delta).
- Checks: full diff (3 files) + delta read; TaxRecognitionMatrixTests 10 passed in a scratch worktree; no protected files; no migration; inertness confirmed (S4a refusal at CommercialAccountingService.cs:88 matched by test and by CommercialAccountingMappingTests).
- Verdict: APPROVE (conditional on exact-head green CI via verify-head.js).
- M1, M2, L1, L2, L3, L5, L6 FIXED; L4, L7 RECORDED in D-342.
- N1 (Low): no test for ZeroRated-only return with missing original (code refuses correctly); optional test, recorded as follow-up.
- Info: behaviour of returns after an OQ-4 confirmation is revoked is unspecified; wiring slice to consider (owner only if policy changes). AR/EN texts for the 3 new reason codes are a wiring-slice follow-up.

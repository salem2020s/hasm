# Review record: PR 386, review 1 (S4d0 pure TaxRecognitionMatrix)

- Head reviewed: 097728310ab2ac22a0d1315ad8869f53445e39f8 (one commit on main 08d0f3f3). Reviewer: independent Opus-family subagent, not the author's context.
- Prompt: read-only review of the FULL diff vs origin/main against docs/PHASE-3.13-S4D0-TAX-RECOGNITION-MATRIX.md (A, B, C) and OWNER-DECISIONS-2026-12-02 item 2; fail-closed, invented rules, test independence, inertness, protected files, registry.
- Checks: full diff read; TaxRecognitionMatrixTests 10 passed in a scratch worktree; no protected files; unit class so PG registry unaffected; matrix not referenced elsewhere, S4a still refuses TaxTrigger > 0.
- Verdict: REQUEST CHANGES. No Critical/High.
- M1 (Medium): untaxed returns refused while untaxed originals pass (TaxRecognitionMatrix.cs return branch) — would block all returns for untaxed companies.
- M2 (Medium): D-342 row outside the decisions table (DECISIONS.md end of file); D-341 gap unexplained.
- L1 weak inertness test; L2 tautological rate-change test; L3 partial-events test claims C4; L4 completeness test not anchored to production (if-chain); L5 JudgeDocument does not re-judge R2, JudgeMapping(7,0) Ok; L6 duplicate trigger constants / always-0 tuple element / AR-EN texts deferred; L7 trigger 0 refuses ZeroRated/Exempt/NA components.
- Faithful: JudgeMapping, JudgeReconciliation (R3/OQ-6), extra diagnostic codes (routine under D-048).

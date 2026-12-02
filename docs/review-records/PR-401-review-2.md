# PR 401 review 2
- Head reviewed: 19b8912cce366be77b80991c12dae1d922d0fdba (base main 60a35daf = PR 400 merged; 8 files). Same reviewer session (Opus family); full diff + delta.
- Checks: unit filter 138/138; full unit 2515/2515; exhaustive search re-run on the head (0 violations); unit mutations killed; PG subset 42/42 on the isolated 5433 cluster; mutation "remove the effect guard" now KILLED on PG by the new assertion (Pending accounting_delivery_revenue_disabled); check-qa, check-docs pass; no migration/protected files. Not run: full PG suite with the registry check, hosted CI.
- M1, M2, L1-L4 FIXED (D-353 + plan S4d-5 row record the permanent-Pending consequence, the open item (recovery path D-351 or a cumulative-rounding variant = owner decision), the Q9 snapshot reading as OPEN, the finality trust boundary as an S4d-5b gate).
- L5 (Low): judge comment wording and a PG assertion comment — FIXED by the lead (comment-only edits in the final commit). L6 (Low, hygiene): the D-353 rewrite and part of the tests were committed inside a merge commit; commit fixes separately from merges in future.
- Verdict: APPROVE. No Critical/High/Medium open.

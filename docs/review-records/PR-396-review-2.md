# PR 396 review 2
- Head reviewed: 8edcbb8c9c8af0ba6736fff26fbb32150be3d3ed (review 1 was 6b03ce20). Same reviewer session (Opus family); full diff (21 files) + delta.
- Checks: PG (isolated 5433) 29/29 incl. a reviewer probe; 132 unit tests; 11 mutations (m8 killed only by the reviewer probe + unit source scan); registry 2255 = sum; check-docs pass; no protected files, no migration.
- H1, M1 (D-348 + plan S4d-8 gates + owner row OWNER-2026-12-02-S4D-4-GROSS), M2, L1-L4 RESOLVED/recorded.
- New: M3 (Medium) a VALID document (two lines of 800 x 10^12, total 1.6 x 10^15) reached the planner's "malformed input" ArgumentException and would surface as an unhandled exception after activation; D-348 (3)(b) mis-described it. L5 stale mutant count in D-348.
- Verdict: CHANGES REQUIRED (Medium only).

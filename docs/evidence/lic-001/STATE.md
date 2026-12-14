# T-LIC-001 state (branch claude/lic-001, base e1da17897)

Finding: at main the High/Medium findings (N1, N2) and Lows E1-E3, L1, L3, D1-D5 are already fixed in code (PR #817/#818; `docs/PHASE-4.2-D569-BLOCKER-AUDIT.md`). B1-B9 are almost all review/owner/SQL/CI/wiring/platform items.

Done: L4 (signed allow-list) as pure inert code `Licensing/SignedAllowList.cs` + `SignedAllowListTests.cs` (14 tests incl. negatives); architecture allow-lists in `EntitlementVerifierTests` extended for the new file and types (nothing weakened).
Tests (real run, Release): licensing filter 302 passed, 0 failed, 0 skipped (284 baseline + 14 new + 4 theory rows counted); no PostgreSQL facts added.
Next/blocked: see OWNER-OR-CLOUD-REQUESTS.md (B1 Opus re-review is the gate). No migration, SQL, protected file or wiring touched.

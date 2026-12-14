# T-LIC-001 state (branch claude/lic-001, base e1da17897)

Finding: at main the High/Medium findings (N1, N2) and Lows E1-E3, L1, L3, D1-D5 are already fixed in code (PR #817/#818). B1-B9 are almost all review/owner/SQL/CI/wiring/platform items (see OWNER-OR-CLOUD-REQUESTS.md).

Done: L4 signed allow-list, inert: `Licensing/SignedAllowList.cs` + `SignedAllowListTests.cs`; design decision D-636. Review round 1 (Opus, `docs/review-records/lic-001-signed-allowlist-review.md`) requested changes; fixed: M-1 tests (cross-domain, high-S, P-384, golden vector), M-2 D-636 and audit L4 row, L-1 limit consistency, L-2 empty list valid, L-3 wiring conditions in the audit, L-5 header code, L-6 EncodePayload validates (producer/test helper), L-7 counts. L-4 (duplicate SPKI across key ids, both verifiers) documented only.
Mutation check: domain string -> entitlement domain killed (2 tests), low-S check removed killed (1), curve check removed killed (1).
Tests (Release, local): SignedAllowList tests 22 (was 14; 8 added); licensing filter 310 passed, 0 failed, 0 skipped (302 before: +8 SignedAllowList tests). No PostgreSQL facts.
Open: B1 exact-head re-review of the integrated code; HSAL1 producer in src/licensing (Cloud); owner items.

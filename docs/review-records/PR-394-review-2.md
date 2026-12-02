# PR 394 review 2
- Head reviewed: 942bb0def977473c2062657a1ca887d70f804d2d (review 1 was 53df6b90). Same reviewer session; full diff, 3 files.
- Checks: 99/99 filtered tests; reviewer's own exhaustive dead-end search over both presentations, minor units 0 and 2, quantities 1-6, gross 0-25, all discounts, all reachable (priorQ, priorG, priorD) states: 54,332 states, 105,964 accepted events, 1,960 non-final refusals, zero violations (receivable never above net, every final event accepted, sums exact at completion); the search fails without the new net guard; 10 of 11 mutations killed (the 11th, removing `d > g`, is an equivalent mutant); D-346 no collision.
- H1 and M1 FIXED; L1-L5 fixed/recorded in D-346.
- L-a (Low): Parse now throws on a malformed prior state (safe, fails closed); the wiring seam must not swallow that ArgumentException — it must abort the approval transaction. L-b (Low): the `d > g` check is unreachable (defensive).
- Verdict: APPROVE. No Critical/High/Medium open. Not verified by reviewer: hosted CI exact head (lead gate).

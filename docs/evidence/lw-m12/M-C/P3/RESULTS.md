# M-C P3 RESULTS

Delivered: `lib/stage3/mixed.js` (ratio, classes, deterministic plan digest, mixed VU loop with coordinated-omission-safe timing, per-class summaries), command `mixed` (50 sessions default, think mean 1000 ms exponential, ratio 70/25/5 PROPOSED), end-of-run P1 invariants and read-back, tests `stage3-mixed.test.js`.
`node --test tools/loadtest/tests/stage3-mixed.test.js` -> 9 tests, 9 passed (seen).
Note: the soak loop is GET-only, so the mixed VU loop is a separate loop with the same timing model, importing the soak engine's option parser, think-time function, clock and stats; `soak.js` is untouched.
NOT VERIFIED: behaviour against the real API and under real load (stub, 2 s runs); the read split 40/60 and the ratio are proposals.

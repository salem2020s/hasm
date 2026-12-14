# M-C P4 RESULTS

Delivered: `lib/stage3/contention.js` (C1 same-document race, C2 numbering burst, C4 hot account, bounded by a deadline), command `contention`, tests `stage3-contention.test.js`.
`node --test tools/loadtest/tests/stage3-contention.test.js` -> 6 tests, 6 passed (seen). Mutations proven: double-posting server fails C1, duplicate number and gap fail C2, 5xx/deadlock error fails C4; each run ends with the P1 invariants.
C3 reported implemented:false (3.21 unwired). Lock-wait figures are client timings only (NOT VERIFIED as server lock statistics).
NOT VERIFIED: any behaviour against the real server's concurrency control (the stub is single-threaded JS and only models revision checks).

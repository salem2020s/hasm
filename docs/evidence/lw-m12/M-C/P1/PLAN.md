# M-C P1 PLAN: stage-3 foundation (volume measurement, invariant checkers, run validity)

Files (all new): `tools/loadtest/stage3.js` (CLI, subcommands), `lib/stage3/{endpoints3,common,invariants,volumes,validity,stub}.js`, tests `stage3-foundation.test.js`.
- `invariants.js`: exact-decimal (BigInt, 4 places) trial balance check, numbering contiguity/duplicate check, sampled read-back check; each reports violations, never throws on data.
- `volumes.js`: counts items, parties, journal entries, stock documents through the API (paged by rows returned) at run start; invoices `readable:false` (no commercial document read route).
- `validity.js`: REPORTED flags (generator CPU above limit, volume vs planned within 2%, incomplete duration "NOT VERIFIED: stopped early"); never a verdict.
- `stub.js`: in-memory fake of the API (fetch implementation) used only by tests.
Safety: stage-1 guard + port 5432 refusal + load-test-only company check before the first measured request; credentials only from HASM_LT_LOGIN/HASM_LT_PASSWORD; canary test that no secret reaches any output.
Tests: mutation tests per invariant checker (unbalanced, gap, duplicate), volume counts against stub, validity flags, CLI refusals.

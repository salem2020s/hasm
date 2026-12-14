# M-C P1 RESULTS

Delivered: `tools/loadtest/stage3.js` (dispatcher, commands `volumes`, `invariants`), `lib/stage3/{invariants,volumes,validity,endpoints3,common,report,commands,stub}.js`, tests `stage3-foundation.test.js`.
Command: `node --test tools/loadtest/tests/stage3-foundation.test.js` -> 10 tests, 10 passed, 0 failed (seen).
Mutation checks (each fails when the invariant is broken): unbalanced trial balance (also an off-by-0.01 and a float-imprecise total), numbering gap, duplicate number, missing/changed read-back; the stub can corrupt each through the API (`invariants` command detects all three).
Safety refusals tested before any request: no acknowledgement, port 5432 (address and --database-port), http non-loopback, missing credentials, unknown command, bad option, missing --company; foreign company data refused; secret canary (password, login, token) absent from written reports; real-process CLI exit codes 3 and 2.
NOT VERIFIED: any run against a real API (stub only); invoices are not readable (reported, not counted).

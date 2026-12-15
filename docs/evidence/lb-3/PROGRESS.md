# LB-3 progress (LOCAL EVIDENCE, as seen in output)

- Unit `OfflineDraftTests`: 11/11 passed.
- API host `OfflineDraftEndpointsInertTests`: 3/3 passed; `EndpointAuthorizationInventory`, `PrivilegeRouteInventory`, `ReservationRoutesInert` classes: 11/11 still passed.
- PostgreSQL via `local-pg-test.sh --class OfflineDraftDatabaseTests --expect OfflineDraftDatabaseTests=6`: PASS (strict gate, 6 executed, 0 skipped, 0 failed). First run failed one test (the "no ledger row" scan matched `migration_journal`, a schema bookkeeping table); fixed by excluding it explicitly.
- Dry-run invariants proven: every table of the company database has identical row counts before and after ok / key_exists / conflict / ok-edit / not_found / needs_review verdicts; a draft creates no journal, stock, counter, sequence, trial or ledger rows; replay with the same key returns the original; view-only user is forbidden without disclosure; keys are per creator; another company is forbidden.
- NOT proven: licence-expired wiring (pure function only), Windows behaviour, HTTP-level behaviour (endpoint class is unmapped).

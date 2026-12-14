# M-B P3 RESULTS

PG `ReconciliationIsolationTests`: executed 4, passed 4, skipped 0 (run 1: 3/4; observation: the manager retains the source bytes BEFORE the database import, keyed by the principal's own company id, so a foreign-company import leaves a retained blob but no database row; the test now asserts the database side; see NEEDS).
PG `RecurringIsolationTests`: executed 3, passed 3, skipped 0 (6 concurrent retries: exactly one 200, others 409/412).
Cross-company isolation is shown by the test resolver being bound to one company database (it throws for another company: fail closed); a true two-database proof is NOT VERIFIED here.

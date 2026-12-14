# NEEDS (M-B)

- N-320-2 (MT940/CAMT raw records), N-320-3 (closing rule), N-320-4 (durable statement source store: import answers 501), N-320-5, V-37 (correction/reopen): untouched; no close or decide endpoint exists.
- Unmatched statement lines are listed via the engine's `UnmatchedStatementLinesAsync`; no listing of matched lines or imports exists in the engine; none invented.
- Errors: engine `principal_required`/`permission_denied` map to 403 `forbidden` through the shared mapper.
- Observation for Cloud (engine, not edited): `ReconciliationSessionManager.ImportStatementAsync` retains the source before the database import; a failed import leaves retained bytes (harmless evidence, but a durable store should tolerate orphans or retain after validation).
- Recurring: retry takes no "audited reason" because `RetryAsync` has none (audit records the actor); a reason needs a service change. No list-schedules/skip: MIGRATION-REQUEST-1.md.
- Catalog, wiring and registry requests: CATALOG-REQUEST.md, WIRING-REQUEST.md, PG-REGISTRY-REQUEST.md. ERRORCODES-REQUEST: none (the API adds no frontend error-code parity entries beyond the existing generic ones; Cloud to confirm).

# Recurring run management API (phase 3.21, LW-M12 M-B)

Base `/api/v1/company/recurring`. Company and actor only from the server session. `no-store`. Unknown query/body properties: `400 invalid_request`. INERT until wired; `501 recurring_not_enabled` while `company.recurring.view` and `company.recurring.retry` are not registered.

There is NO template or schedule table (migration 0073 holds only `recurring_run`), so the API has no "list schedules", no "skip" and no route that claims a cycle, produces a document or posts. Run statuses: `claimed`, `produced`, `failed`.

| Method and path | Permission | Notes |
|---|---|---|
| GET `/templates/{templateId}/runs?status&limit&offset` | view | status claimed/produced/failed; limit 1..500 (default 50); oldest cycle first |
| GET `/runs/{runId}` | view | `ETag` = revision; 404 `recurring_run_not_found` |
| POST `/runs/{runId}/retry` | retry | no body; `If-Match: "<revision>"` required (428/412); only a `failed` run (409 `recurring_run_state_conflict`); the ledger service offers no free-text reason, so none is accepted; attempt counter advances; audit event 2703 |
| POST `/templates/{templateId}/preview` | view | dry run, writes nothing |

Preview body: `{ "rule": { "unit": "day|week|month|year", "every": 1..366, "start": "yyyy-MM-dd", "end": "yyyy-MM-dd"? }, "timeZoneId": "Asia/Amman", "catchUpWindowDays": 0..3660 (default 0), "maxCycles": 1..1000 (default 31) }`.
Response: `{ today, truncated, cycles: [{ cycleIndex, cycleDate, disposition: "due" | "skipped_beyond_window" }] }`. `today` is the company-local date of the server clock in `timeZoneId`; cycles that already have a run row for the template are excluded; cycles older than today minus the window are reported as `skipped_beyond_window` (never dropped silently); a rule more than 100000 cycles behind is refused (`scan_limit_exceeded`).

# Recurring run management API (phase 3.21, LW-M12 M-B)

Base `/api/v1/company/recurring`. Company and actor only from the server session. `no-store`. Unknown query/body properties: `400 invalid_request`. WIRED by the Cloud intake (nobody holds the permissions until a role is granted); `501 recurring_not_enabled` while `company.recurring.view` and `company.recurring.retry` are not registered.

There is NO template or schedule table (migration 0073 holds only `recurring_run`), so the API has no "list schedules", no "skip" and no route that claims a cycle, produces a document or posts. Run statuses: `claimed`, `produced`, `failed`.

| Method and path | Permission | Notes |
|---|---|---|
| GET `/templates/{templateId}/runs?status&limit&offset` | view | status claimed/produced/failed; limit 1..500 (default 50); oldest cycle first |
| GET `/runs/{runId}` | view | `ETag` = revision; 404 `recurring_run_not_found` |
| POST `/runs/{runId}/retry` | retry | **DISABLED (fail closed, review M-3 of LW-M12):** after the permission and request-shape checks (no body, no unknown query) the route answers `501 recurring_retry_not_available` and writes nothing. The ledger operation moves a Failed run to Claimed, but no engine path produces a document for a manually re-claimed run (it would be failed again as `claim_expired`, losing the real failure reason and burning an attempt). A truthful retry needs an engine-side requeue honouring `MaxAttempts`, a separate slice (owner decisions N-321-1/2). |
| POST `/templates/{templateId}/preview` | view | dry run, writes nothing |

Preview body: `{ "rule": { "unit": "day|week|month|year", "every": 1..366, "start": "yyyy-MM-dd", "end": "yyyy-MM-dd"? }, "timeZoneId": "Asia/Amman", "catchUpWindowDays": 0..3660 (default 0), "maxCycles": 1..1000 (default 31) }`.
Response: `{ today, truncated, cycles: [{ cycleIndex, cycleDate, disposition: "due" | "skipped_beyond_window" }] }`. `today` is the company-local date of the server clock in `timeZoneId`; cycles that already have a run row for the template are excluded; cycles older than today minus the window are reported as `skipped_beyond_window` (never dropped silently); a rule more than 100000 cycles behind is refused (`scan_limit_exceeded`).

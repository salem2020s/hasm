# DS-06 Recurring documents: run management and cycle preview

Label: CONTRACT-DERIVED (`recurring-documents.md`), derived, needs fidelity review. Nearest approved analogue: shell/table baseline only (G1 OPEN). Route status: WIRED by the Cloud intake per `recurring-documents.md` line 3 (engine may be off: `501 recurring_not_enabled`). Task: T-UI-004 (1 unit). Limits of the contract (state them in the UI): no template or schedule table exists (migration 0073 holds only `recurring_run`), so there is NO create/edit/skip schedule UI; Retry is DISABLED (`501 recurring_retry_not_available`); `501 recurring_not_enabled` when the engine is off.

## 1. Screen: run management for one template
Entry: from the template (route supplied by the recurring template owner) with `templateId`. Width policy `operational`. Tabs (simple, two groups): "Runs" (default) and "Preview".
**Runs tab:** filters status (claimed, produced, failed; `Combobox` M), `Pagination` limit 1..500 default 50; columns: cycle index, cycle date, status badge (text + icon), produced document link (when produced), revision, updated; oldest cycle first (contract order, no client sort). Row detail (`GET /runs/{id}`, `ETag` revision) in a side/inline panel: status, timestamps, failure reason code (translated). The Retry action is rendered DISABLED with the reason "not available yet" (never hidden, never clickable) until the contract enables it.
**Preview tab:** dry-run form: unit `Combobox` S (day, week, month, year), every `XS` (1..366), start `S`, end `S` (optional), time zone `Combobox` L (IANA list), catch-up window days `XS` (0..3660, default 0), max cycles `XS` (1..1000, default 31). Result: today (company-local), `truncated` banner, table of cycles: cycle index, date, disposition (`due`, `skipped_beyond_window` with explanation). Preview never writes; a persistent label "Preview only: nothing is created".

## 2. States
Disabled engine = gated panel; 404 `recurring_run_not_found`; permission codes view/retry per contract; empty runs = "no cycles produced yet".

## 3. Layout at sizes
1920: Runs table + detail panel side-by-side; 1366: detail panel below or as drawer; 960: Preview form fields wrap, result table keeps 3 rows visible above the sticky Close/Run bar.

## 4. Acceptance
Retry never emits a request; preview inputs validated for range shape only (server authoritative) and preserved on tab switch (`Tabs` panels mounted); dates rendered by locale, ISO in request; both locales; keyboard operable table.
Traceability: SRS recurring documents, ROADMAP 3.21 (LW-M12 M-B).

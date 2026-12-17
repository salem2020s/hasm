# Q-I1 status
| Field | Value |
|---|---|
| Work item | Q-I1: the 31 desktop-transport Playwright smoke failures (`BackendAddressGate`) |
| Owner | Claude Local (CLI) |
| Branch | `local/q-i1-desktop-gate-e2e` from integration 00329f83 |
| Status | DELIVERED (independent review pending) |

## Root cause
Test fixture, not a product regression. `MockApi.install()` (e2e/mockApi.ts) fakes the Tauri layer for the desktop transport with `invoke: async () => undefined`. `BackendAddressGate` asks the native layer `get_backend_origin`; `undefined` means "no address stored", so the gate correctly shows the first-run address dialog and every desktop-transport flow stops there (the 31 failures: parity 15, flow-mode 4, notes 4, server-preferences 4, widgets 3, status-bar 1).

## Fix
Only `src/frontend/e2e/mockApi.ts`: the fake native `invoke` answers `get_backend_origin` with the mock API origin (what a configured installation returns); every other command still returns `undefined`. The gate, the address validation (`backendAddress.ts`, HTTPS rules) and `desktopBackend.ts` are untouched; no test was skipped, deleted or relaxed; the gate's own unit tests (`backendAddressGate.test.tsx`) still cover the first-run dialog and validation. No protected file touched.

## Results (local evidence, own `npm ci --offline`, node_modules resolves inside this worktree)
- The 5 previously failing spec files alone: 33 passed.
- Full Playwright smoke suite (`npx playwright test`, 344 tests): 344 passed, 0 failed (5.9 min).
- `npm run typecheck` (all workspaces incl. e2e): exit 0.
- NOT RUN: Tauri build, real-backend smoke, native Windows.

## errorCodes.test.ts D-310 (5 failures, report only, not fixed)
Not purely translation text with an approved wording, so none was changed. For Q-L38-2..6:
1. "has text for every code": 33 service codes have neither text nor a reviewed internal reason (classification_written_once, clearing_register_guard_refused, content_never_changes, database_guard, decided_evidence_never_changes, decision_time_not_future_not_before_entry, difference_invalid, disk_thresholds_invalid, disposition_not_applicable, disposition_unknown_user, document_type_mismatch, duplicate_match, licence_percent_invalid, link_set_at_confirmation_only, linked_posting_rate_must_match, match_of_another_session, max_raises_invalid, never_deleted, operator_required, recurring_forecast_, repeat_after_invalid, replica_max_age_invalid, report_changed, report_hash_malformed, report_refused, revision_advances_by_one, session_superseded, source_hash_invalid, source_starts_at_revision_1, status_change_not_allowed, superseded_needs_confirmed_superseding_rate_same_currency_kind_date, thresholds_missing, voided_match_in_active_set): each needs an approved AR/EN text or a reviewed internal reason.
2. "internal list free of stale entries": `session_not_closed` is listed internal but no longer present or now translated.
3. "internal areas unreferenced by Hasm.Api": Company/ChequeWriteEndpoints.cs and Company/FinanceCompositionSetup.cs reference an internal area.
4. "superset": 102 snake_case literals lack text, label or reviewed reason (first: advance_for_goods, alert_secret_file_not_configured, audited_attribute, before_start, check_violation, cheque_direction, cheque_state, ...).
5. "unreferenced from the rest of Infrastructure": 7 files (Alerts/AlertDispatchComposition.cs, Alerts/OperationalAlertPoller.cs, Alerts/OperationalAlertSnapshots.cs, Diagnostics/SupportBundleLiveInputs.cs, Inventory/InventoryValuationProbe.cs, Ledger/CompensationJournalProtection.cs, Ledger/FxRates/MasterFxClosingRateReadService.cs).

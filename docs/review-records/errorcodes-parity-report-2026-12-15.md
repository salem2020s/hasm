# errorcodes-parity report (2026-12-15)

Branch `claude/errorcodes-parity` from `origin/feature/batch-1-2-cloud`. Only `src/frontend/apps/web/src/errorCodes.test.ts` changed (closed lists extended; no assertion relaxed, the >700 and >200 floors untouched). No `messages.*` catalogue was edited, so there is no text overlap with the `messages.lwb1.*` catalogues (collision list: none; no code below has any error./field. text on this tree).

Decision for every code: NOT client-visible on this tree (no Hasm.Api route reaches it: the services are inert / operator-tool only; `ReservationEndpoints` is deliberately not mapped in Program.cs), therefore listed as internal with a specific reason (INTERNAL_SERVICE_CODES where the test's byCode scan sees it, NOT_A_CLIENT_CODE otherwise), no text keys added. New INTERNAL_AREAS entries are exact files; new API/infra tripwire names added where the class is not referenced by Hasm.Api.

| Codes | Source file | Client-visible | Decision |
|---|---|---|---|
| allocation_not_posted, allocation_posting_invalid_request/_mapping_unavailable/_not_enabled/_unbalanced | Receivables/Posting/AllocationPostingCoordinator.cs | no (gate closed, no route) | NOT_A_CLIENT_CODE |
| as_of_in_future, as_of_required, body_required, closing_rate_already_confirmed, estimate_note_not_allowed/_required/_too_long, estimated_rate_not_confirmable, evidence_too_long, independent_confirmation_required, rate_already_confirmed, rate_kind_invalid/_not_closing/_not_confirmable, rate_not_confirmed, rate_not_found, source_reference_too_long, source_required, spot_rate_confirmation_not_supported | Ledger/FxRates/ClosingRateConfirmation.cs | no (in-memory port, no route) | NOT_A_CLIENT_CODE |
| fx_settlement_exceeds_remaining/_invalid_amount/_invalid_item/_invalid_rate | Ledger/FxSettlement/RealizedFxSettlementPlanner.cs | no (pure planner) | NOT_A_CLIENT_CODE |
| hyperinflationary_currency_not_supported | Ledger/Fx/FxContract.cs | no | NOT_A_CLIENT_CODE |
| dr_registry_* (8), dr_store_unavailable | Approvals/DrTokenVerifier.cs | no (inert verifier) | NOT_A_CLIENT_CODE |
| evidence_seal_mismatch, period_final_closed, reopen_already_requested, reopen_not_enabled, request_expired, request_not_approved, request_not_cancellable, request_not_found, session_not_closed, reason_invalid | BankReconciliation/ReconciliationReopenWorkflow.cs | no (disabled, no route) | INTERNAL_SERVICE_CODES (+ area) |
| final_closed_period, reopen_refused, reopen_integrity_refused, seal_mismatch (the last two are audit-event strings, never returned) | same | no | NOT_A_CLIENT_CODE |
| backup_root_invalid, key_id_invalid, key_not_retirable, no_backup_root, operation_not_wired, report_incomplete, report_roots_mismatch, report_stale | Approvals/KeyRetireAndRestoreApprovals.cs, Security/EncryptionKeyRetirement.cs | no (operator CLI gates) | INTERNAL_SERVICE_CODES (+ area) |
| hours, quantity (field names of Bad(field, code)), expiry_invalid | Inventory/Reservations/ReservationService.cs | no (endpoints not mapped, no service registered, no store) | INTERNAL_SERVICE_CODES / NOT_A_CLIENT_CODE (+ area); must be translated before activation |

## Review follow-up (Opus review of 5fc0eb189: M-1, M-2, L-1..L-6)
- M-2: the INTERNAL_AREAS entries for Inventory/Reservations/ReservationService.cs and (L-4) Ledger/Fx/FxContract.cs are removed; the base infra-borrowing check is unrelaxed for them.
- M-1: because ReservationService is in byCode, hours/quantity could not stay internal without that exemption, so they and expiry_invalid now have real AR/EN text (shared dual() entries in messages.errors.ts: error.* and field.*; check-qa OK). A new pin test fails as soon as any Hasm.Api source other than ReservationEndpoints.cs calls MapReservationEndpoints, stating that AR/EN text for every reservation code is required first (the remaining ReservationCodes are not in this scan and stay untranslated; they must be reviewed before activation).
- L-1: new test file-binds body_required/rate_not_found/source_required/as_of_required/rate_kind_invalid and allocation_not_posted/allocation_posting_not_enabled to their only producing files. L-2/L-3: operation_not_wired and the reopen audit-string reasons corrected. L-5: a test pins that the 6 new tripwire names are declared types and match the tripwire (the older stale names are untouched). L-6: line joined formatting fixed.

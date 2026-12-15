# Cloud corrections of the Claude Local delivery (LB-2, LB-3), 2026-12-15

Branch `claude/lb-corrections` from `origin/claude/lb-integration` @ 1a8bf72c27b10d50e98a357971984739d6d908f4. Author: Cloud (Sonnet 5.5). NOT independently reviewed: an independent delta review follows; this record claims no approval.
Scope: only the findings below. No Program.cs, DI, endpoint, protected-file or migration change. No PostgreSQL run.

| finding | change | test | mutation proof |
|---|---|---|---|
| LB-3 M-1 licence rule | `LicenseGate` removed from every draft path; renamed `ApprovalLicenseGate` (approve only, no approve path in this service); contract row and REQUEST-001 item 5 corrected (drafts stay creatable/editable after expiry, approval refused) | `License_expiry_never_blocks_a_draft_and_refuses_only_approval` | see STATUS below |
| LB-3 M-2 dry-run over-claim | online shape validator `CheckBody` is private to the commercial service: NOT reused (would change shared code). `ok` reworded in the contract and service doc to exactly the checks performed; real create authoritative | `The_ok_verdict_is_documented_as_exactly_the_checks_performed` | n/a (documentation pin) |
| LB-3 L-1 inert test | added routing-table assertion over the real host (`EndpointDataSource`, no `/drafts` route, no `OfflineDraftService`); text pins kept | `The_real_host_routing_table_has_no_offline_draft_route_and_no_service` (Api.Tests) | see STATUS |
| LB-3 L-2 probing | `draft_not_found` only for a company-wide holder of update, else `forbidden` (as the online `Authorized`); unregistered-type-before-permission documented (registry already visible to viewers; no state read) | covered by PostgreSQL facts (not run) | n/a |
| LB-2 M-1 | statement-number evidence rule in the CSV branch of `StatementImportPipeline.Parse` (`statement_number_not_evidenced`) | `A_statement_number_not_evidenced_verbatim_in_every_raw_record_is_refused_and_nothing_is_retained` (quoted case; nothing retained) | see STATUS |
| LB-2 L-1/L-6 | store maps `AuditUnavailableException` to `source_path_unsafe`, other IOException to `source_unreadable`, `source_conflict` only if the file exists after a failed create; `ParserCode` documented as detail code (rename skipped: used by tests/callers) | `A_directory_writable_by_others_...`, `Non_store_failures_...` | see STATUS |
| LB-2 L-2 | tests for reader-side mismatch (bytes/company/format/version) and hash recompute after decryption (hand-built authenticated envelope) | `A_reader_that_returns_other_...`, `A_file_whose_content_hash_differs_after_decryption_...` | see STATUS |

STATUS: builds and tests were paused on the coordinator's instruction (PostgreSQL validation admitted); see the final report for what was executed.

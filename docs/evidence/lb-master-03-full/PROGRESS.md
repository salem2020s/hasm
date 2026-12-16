# PROGRESS

## P-B-1 Report metadata
- Created ReceivablesReportDefinitions.cs (also holds ExtraReportEntry / ReportUnavailableReason), StockReportDefinitions.cs, ChequeAndAggregationReportDefinitions.cs, ExtraReportDefinitionsTests.cs.
- Permissions verified from routes/engines: receivables = company.receivables.view (no export code), stock valuation = stockbalance.view + stockbalance.export, cheque register = company.cheques.view (no export code), aggregation = no code of its own (per-company ledger authorization not substituted; no export route, 501 until DP-01).
- Statement entries: SourceNotRegistered (501). Open items: NoRoute (inert builder; today's date, caller-filtered rows).
- Command: `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --filter FullyQualifiedName~ExtraReportDefinitionsTests` -> Passed 10, Failed 0, Skipped 0.
- Old open-items export tests (10) NOT RUN here (absent from base); only scoped builder assertions added.

## P-B-2 Authorized report discovery
- ReportDiscoveryService (read-only; one EffectivePermissions read for one company). Ledger family uses the exact ScopeAsync "allowed" rule (company-wide, branch or cost-centre grant) + AlsoAllowedAsync; B-1 families use held-anywhere + Listable; CanExport only for an entry with its own export code and one target holding view AND export (stock). Aggregation, statements, open items never listed.
- Unit: `dotnet test ... --filter FullyQualifiedName~ReportDiscoveryServiceTests` -> Passed 9, Failed 0, Skipped 0.
- PG: `bash scripts/test-pg/local-pg-test.sh --class ReportDiscoveryPgTests --expect ReportDiscoveryPgTests=1` -> PASS 1/1, 0 skipped, 0 failed. Runs services as the restricted system runtime role (asserts current_user = runtime role), compares ledger family with LedgerReportManagementService.DefinitionsAsync for 5 users, company isolation.
## P-B-6 Advisory operational alerts
- OperationalAlertEvaluator (pure; explicit AlertThresholds with NO default instance; invalid set -> refused, no alerts; strict/inclusive boundaries documented; duplicates collapse to the worst severity; unsafe subjects/codes become `redacted`; bounded input; deterministic order) and OperationalAlertSnapshots (replica status report adapter, ReplicaStatusReport.Evaluate wrapper, disk adapter over UpdateLivePreflightReader.FreeBytes keeping the label, never the path). No audit-checkpoint rule (reader absent). No reference to the log redaction component. No wiring, permission or policy.
- Unit: OperationalAlertEvaluatorTests 13, OperationalAlertSnapshotsTests 6 -> all passed.
- FIRST full-project run (with a licence adapter over LicenceStatusProjection in OperationalAlertSnapshots.cs and a property named Capability in the evaluator) FAILED 2 existing pinned scans: CountedActionGateTests.Nothing_in_the_product_references_the_gate_namespace... ("OperationalAlertSnapshots.cs references the licence gate layer") and EntitlementVerifierTests.Nothing_outside_the_licensing_folder_references_its_types_or_namespace_anywhere_in_src (hits: OperationalAlertSnapshots.cs, OperationalAlertEvaluator.cs). Resolution without bypassing: the licence adapter was removed (N-1, Cloud decision) and the evaluator's licence record uses plain strings with the field renamed `Mode`; second full run: 5974 passed, 0 failed, 0 skipped.
- NOT DELIVERED: adapter over LicenceStatusProjection (N-1).

## P-B-3 Synthetic non-sealing print preview
- PrintSampleData (constants chosen from the dictionary path name; 3 rows per list; AR/EN) and PrintPreviewService (pure, parameterless, no I/O). Flow: bounds (body 50k chars, dictionary 100 scalars / 4 lists / 30 fields, <=10 pages) -> existing PrintTemplateValidator -> existing PrintLayoutEngine -> mark every page (top and bottom, AR or EN text) -> existing PrintPdfRenderer.Write. A4/A5 marks sit in the margins; the thermal roll content is shifted down by a 14 pt strip and two strips hold the marks. Refuses with codes (preview_mark_unsafe / _too_wide / _no_room, layout refusals, invalid template with codes only; hostile text never echoed).
- Unit: `dotnet test ... --filter FullyQualifiedName~PrintPreviewServiceTests` -> Passed 16, Failed 0, Skipped 0. Page marks verified by extracting the text of every page of the produced PDF (PdfPig), EN and AR, A4/A5/thermal 80/58, multi-page, deterministic bytes.
- Not covered: visual pixel inspection of the rendered PDF (NOT RUN); the unsafe-overlap refusal is a defensive branch that the existing layout cannot currently trigger, so it is not unit-tested.
- The existing builds emitted pre-existing warnings only.

## P-B-4 Cheque print source
- ChequePrintSource (type string "cheque", declared locally; not in PrintDocumentTypes/ExtendedPrintDocumentTypes, not registered). Loads only via ChequeReadService.GetAsync (ConfigResult<ChequeDetail>); any non-OK, id mismatch or empty id -> null (same answer, no label lookups). IsFinal=false always (finality undecided); status text "Not final". Exact amount via PdfReportRenderer.FormatMoney (min 2 decimals, never rounds). No transition note/actor printed. No barcode (cheque number charset not decided).
- Unit: ChequePrintSourceTests -> Passed 12, Failed 0, Skipped 0.
- PG: `bash scripts/test-pg/local-pg-test.sh --class ChequePrintSourcePgTests --expect ChequePrintSourcePgTests=1` -> PASS 1/1; asserts current_user is the per-company runtime role; exact 1,234.567; hidden branch / missing permission / foreign company / unknown id / admin preset all null.

## (P-B-2 note)
- Cost-centre grants not covered by the PG equivalence (would need a journal service); covered by rule parity in code only. NOT RUN.

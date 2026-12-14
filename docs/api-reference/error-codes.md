# Error code reference

Every error code string that the HTTP interface can put in an error body and that this reference found as a string literal in the source of `Hasm.Api` and `Hasm.Infrastructure`. Shared mapping of service results to HTTP statuses: [CONVENTIONS](CONVENTIONS.md).

How this file was produced: `node docs/evidence/lw-batch1/lw-m15/tools/gen-error-codes.js` scans the source text for these patterns: `Error(<status>, "code")`, `error = "code"` (with `statusCode:` on the same line when present), `Bad("field", "code")`, `.Fail(ConfigStatus.X, "code")`, `.Fail(AccessStatus.X, "code")` and the field-error constructor `new("field", "code")`. It is a TEXT scan: it does not follow a code that is built at run time, passed through a variable or defined in a constant, so a code that never appears as one of these literals is NOT listed (NOT DETERMINABLE by this method).

Columns: HTTP status = the status the same literal pattern states (`Error(NNN, ...)`, `statusCode:`) or the status of the result kind (`Fail(ConfigStatus.Conflict, ...)` is 409, `NotFound` 404, `Forbidden` 403, `Invalid` 400, `PreconditionFailed` 412, `PreconditionRequired` 428, as mapped by `CompanyConfigurationEndpoints.Map`); empty when the source states none; several statuses mean the code is used with each. Field validation codes are carried inside a `fields` list of a 400 body. "Emitted by" is the number of source files containing the literal and up to three example files; it names SOURCE FILES, not routes: attributing a service code to routes needs the call graph, which this reference does not derive (NOT DETERMINED). For the routes of a group see its route table.

This file is machine-checked by `ErrorCodesReferenceConformanceTests` (every code in the table is a string literal in `src/backend`). Codes found in source but absent here are counted in `docs/evidence/lw-batch1/lw-m15/COVERAGE.md` and do not fail a test.

Scanned 722 source files; 316 distinct codes.

| Code | HTTP status | Kind | Emitted by |
|---|---|---|---|
| `account_currency_not_base` | 400 | field validation | 1 file: `Infrastructure/Cash/CashAccountService.cs` |
| `account_not_asset` | 400 | field validation | 1 file: `Infrastructure/Cash/CashAccountService.cs` |
| `account_not_equity` | 400 | field validation | 1 file: `Infrastructure/Ledger/FiscalYearClosingService.cs` |
| `account_not_found` | 400, 404 | field validation, service result | 7 files: `Infrastructure/Cash/CashAccountService.cs`, `Infrastructure/CompanyConfiguration/ChartOfAccountsManagementService.cs`, `Infrastructure/InterBranch/Api/ClearingBalanceReadService.cs`, ... |
| `account_not_postable` | 400 | field validation | 3 files: `Infrastructure/Cash/CashAccountService.cs`, `Infrastructure/Ledger/FiscalYearClosingService.cs`, `Infrastructure/Ledger/LedgerSettingsService.cs` |
| `accounting_not_configured` | 404 | service result | 1 file: `Infrastructure/CommercialAccounting/CommercialAccountingService.cs` |
| `accounts_must_differ` | 400 | field validation | 1 file: `Infrastructure/PurchaseAccounting/PurchaseAccountingService.cs` |
| `accounts_not_distinct` | 409 | service result | 1 file: `Infrastructure/Cheques/ChequePolicyService.cs` |
| `acknowledgement_required` | 400 | field validation | 1 file: `Infrastructure/FlowMode/FlowModeModel.cs` |
| `adapter_version_changed` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.DryRun.cs` |
| `adjustment_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/StockAdjustment.cs` |
| `admin_approval_required` | 403, 409 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `allocation_already_answered` | 409 | service result | 1 file: `Infrastructure/Receivables/AllocationService.cs` |
| `allocation_voucher_party_missing` | 409 | service result | 1 file: `Infrastructure/Receivables/Read/AllocationReadManagementService.cs` |
| `already_assigned` | 409 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `already_linked_in_company` | 409 | service result | 1 file: `Infrastructure/Parties/PartyRegistryStore.cs` |
| `already_member` | 409 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `approval_mandatory` | 400 | field validation | 1 file: `Infrastructure/Ledger/FiscalYearClosingService.cs` |
| `approval_payload_too_large` | 400 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `approval_policy_not_found` | 404 | service result | 1 file: `Infrastructure/Ledger/ApprovalPolicyManagementService.cs` |
| `approval_required` | 403 | service result | 1 file: `Infrastructure/Identity/MfaPolicyService.cs` |
| `approval_unavailable` | 403 | service result | 1 file: `Infrastructure/Identity/MfaPolicyService.cs` |
| `approver_no_longer_authorized` | 409 | service result | 1 file: `Infrastructure/Imports/ImportManagementService.cs` |
| `assignment_not_found` | 404 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `at_least_one_mode` | 400 | field validation | 1 file: `Infrastructure/FlowMode/FlowModeModel.cs` |
| `attachment_not_found` | 404 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.cs` |
| `attachment_quarantined` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.cs` |
| `bank_account_not_found` | 404 | service result | 1 file: `Infrastructure/BankReconciliation/Reports/BankReconciliationReportService.cs` |
| `barcode_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/InventoryManagementService.cs` |
| `base_currency_must_be_enabled` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/CompanyConfigurationService.cs` |
| `base_currency_not_selected` | 409 | service result | 1 file: `Infrastructure/Ledger/ExchangeRateManagementService.cs` |
| `base_currency_not_set` | 409 | service result | 1 file: `Infrastructure/Reporting/AggregationReport.cs` |
| `batch_not_approved` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.Approval.cs` |
| `batch_not_mappable` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.DryRun.cs` |
| `batch_not_mapped` | 409 | service result | 1 file: `Infrastructure/Imports/ImportTemplateService.cs` |
| `batch_not_stageable` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.cs` |
| `batch_not_staged` | 409 | service result | 2 files: `Infrastructure/Imports/ImportService.DryRun.cs`, `Infrastructure/Imports/ImportTemplateService.cs` |
| `batch_not_validatable` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.DryRun.cs` |
| `batch_not_validated` | 409 | service result | 2 files: `Infrastructure/Imports/ImportService.Approval.cs`, `Infrastructure/Imports/ImportService.DryRun.cs` |
| `before_issue_date` | 400 | field validation | 1 file: `Infrastructure/Cheques/ChequeRegisterService.cs` |
| `blocking_rows` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.Approval.cs` |
| `branch_inactive` | 400 | field validation | 4 files: `Infrastructure/Ledger/ApprovalPolicyService.cs`, `Infrastructure/Ledger/CostCenterPolicyService.cs`, `Infrastructure/Ledger/CostCenterService.cs`, ... |
| `branch_not_found` | 400, 404 | field validation, service result | 8 files: `Infrastructure/Cash/CashAccountService.cs`, `Infrastructure/Commercial/CommercialDocumentService.cs`, `Infrastructure/CompanyConfiguration/BranchManagementService.cs`, ... |
| `branches_required` | 400 | field validation | 1 file: `Infrastructure/Ledger/CostCenterPolicyService.cs` |
| `cannot_change_own_state` | 409 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `cash_account_not_found` | 404 | service result | 2 files: `Infrastructure/Cash/CashAccountManagementService.cs`, `Infrastructure/Cash/CashMovementReport.cs` |
| `cash_transfer_not_found` | 404 | service result | 1 file: `Infrastructure/Cash/CashTransferManagementService.cs` |
| `cash_voucher_not_found` | 404 | service result | 1 file: `Infrastructure/Cash/CashVoucherManagementService.cs` |
| `cheque_not_found` | 404 | service result | 1 file: `Infrastructure/Cheques/ChequeReadService.cs` |
| `choose_one_period_selector` | 400 | field validation | 1 file: `Infrastructure/Reporting/ReportPeriods.cs` |
| `closing_reversal_must_be_dated_year_end` | 409 | service result | 1 file: `Infrastructure/Ledger/FiscalYearClosingService.cs` |
| `commercial_document_not_found` | 404 | service result | 3 files: `Infrastructure/Commercial/CommercialDocumentManagementService.cs`, `Infrastructure/Commercial/DocumentLinkManagementService.cs`, `Infrastructure/Commercial/Flow/DocumentFlowManagementService.cs` |
| `company_not_selected` | 409 | endpoint | 1 file: `Api/Access/AccessEndpoints.cs` |
| `company_selection_changed` | 409 | endpoint | 1 file: `Api/Access/AccessEndpoints.cs` |
| `company_unavailable` | 404 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `concurrent_change` | 409 | service result | 16 files: `Infrastructure/Attachments/AttachmentRetentionService.cs`, `Infrastructure/Attachments/AttachmentService.cs`, `Infrastructure/Cash/CashTransferPostingService.cs`, ... |
| `cost_center_not_found` | 404 | service result | 2 files: `Infrastructure/Ledger/CostCenterManagementService.cs`, `Infrastructure/Ledger/CostCenterPolicyService.cs` |
| `counter_equals_inventory_account` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryAccounting.cs` |
| `currency_not_enabled` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/ChartOfAccountsService.cs` |
| `customer_reference_invalid` | 400 | field validation | 1 file: `Infrastructure/Sales/SalesDocumentService.cs` |
| `design_chart_category_must_be_first_group` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_chart_series_needs_subtotal` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_duplicate_group` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_duplicate_sort` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_filter_required` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportProducers.cs` |
| `design_invalid_chart` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_invalid_group_column` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_invalid_json` | 400 | endpoint, field validation | 2 files: `Api/Company/ReportDesignerEndpoints.cs`, `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_invalid_name` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_not_found` | 404 | service result | 1 file: `Infrastructure/Reporting/Designer/ReportDesignStore.cs` |
| `design_too_many_formulas` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_too_many_groups` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_too_many_sorts` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_unknown_base_report` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_unknown_column` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `design_unsupported_schema` | 400 | field validation | 1 file: `Infrastructure/Reporting/Designer/ReportDesignValidator.cs` |
| `document_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/StockDocumentManagementService.cs` |
| `document_referenced_by_sources` | 409 | service result | 1 file: `Infrastructure/Commercial/CommercialDocumentService.cs` |
| `document_type_not_found` | 404 | service result | 1 file: `Infrastructure/Ledger/NumberingService.cs` |
| `duplicate` | 400 | field validation | 1 file: `Infrastructure/InterBranch/Api/ClearingBalanceReadService.cs` |
| `duplicate_line` | 400 | field validation | 1 file: `Infrastructure/Commercial/DocumentLinkService.ShortClose.cs` |
| `duplicate_row` | 400 | field validation | 1 file: `Infrastructure/Imports/ImportService.DryRun.cs` |
| `duplicate_source` | 409 | service result | 1 file: `Infrastructure/Ledger/JournalService.cs` |
| `duplicate_supplier_invoice_number` | 409 | service result | 2 files: `Infrastructure/Commercial/CommercialDocumentService.cs`, `Infrastructure/Purchasing/PurchaseDocumentService.cs` |
| `entitlement_denied` | 403 | endpoint | 1 file: `Api/Company/CompanyConfigurationEndpoints.cs` |
| `entry_not_found` | 400 | field validation | 1 file: `Infrastructure/Ledger/JournalService.cs` |
| `expiry_correction_stale` | 409 | service result | 1 file: `Infrastructure/Inventory/ExpiryCorrection.cs` |
| `export_too_large` | 409 | service result | 5 files: `Infrastructure/Inventory/TrackingReports/TrackingReportManagementService.cs`, `Infrastructure/Inventory/TrackingReports/TrackingReportReader.cs`, `Infrastructure/NumberingRegister/NumberingRegisterService.cs`, ... |
| `export_unavailable` | 409 | service result | 1 file: `Infrastructure/Reporting/ReportExport.cs` |
| `file_too_large` | 413 | endpoint | 2 files: `Api/Company/AttachmentEndpoints.cs`, `Api/Company/ImportEndpoints.cs` |
| `file_unavailable` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.cs` |
| `fiscal_period_not_found` | 404 | service result | 1 file: `Infrastructure/Reporting/ReportPeriods.cs` |
| `fiscal_year_not_found` | 404 | service result | 3 files: `Infrastructure/CompanyConfiguration/FiscalCalendarManagementService.cs`, `Infrastructure/Ledger/FiscalYearClosingService.cs`, `Infrastructure/Reporting/ReportPeriods.cs` |
| `flag_invalid` | 400 | service result | 1 file: `Infrastructure/BankReconciliation/BankReconciliationService.cs` |
| `flow_mode_draft_not_found` | 404 | service result | 1 file: `Infrastructure/FlowMode/FlowModePolicyService.cs` |
| `flow_not_activated` | 404 | service result | 1 file: `Infrastructure/FlowMode/FlowModePolicyService.cs` |
| `forbidden` | 403 | endpoint, service result | 90 files: `Api/Access/AccessEndpoints.cs`, `Api/Auth/AuthEndpoints.cs`, `Api/Company/AggregationEndpoints.cs`, ... |
| `format_required` | 400 | endpoint | 4 files: `Api/Company/ChequeReportEndpoints.cs`, `Api/Company/ReceivablesStatementEndpoints.cs`, `Api/Company/ReportDesignerEndpoints.cs`, ... |
| `idempotency_key_invalid` | 400 | field validation | 4 files: `Infrastructure/Cheques/ChequePolicyService.cs`, `Infrastructure/Cheques/ChequeRegisterService.cs`, `Infrastructure/Commercial/DocumentLinkService.ShortClose.cs`, ... |
| `idempotency_key_reserved` | 400 | field validation | 1 file: `Infrastructure/Commercial/DocumentLinkService.cs` |
| `idempotency_key_reused` | 409 | service result | 8 files: `Infrastructure/Cash/CashTransferService.cs`, `Infrastructure/Cash/CashVoucherService.cs`, `Infrastructure/Cheques/ChequePolicyService.cs`, ... |
| `idempotency_race` | 409 | service result | 6 files: `Infrastructure/Cash/CashTransferService.cs`, `Infrastructure/Cash/CashVoucherService.cs`, `Infrastructure/Commercial/CommercialDocumentService.cs`, ... |
| `identifier_in_use` | 409 | service result | 1 file: `Infrastructure/Parties/PartyRegistryStore.cs` |
| `if_match_required` | 428 | service result | 1 file: `Infrastructure/CommercialAccounting/CogsReclassRecreateService.cs` |
| `immutable` | 400 | field validation | 6 files: `Infrastructure/Cash/CashAccountModel.cs`, `Infrastructure/CompanyConfiguration/BranchValidation.cs`, `Infrastructure/CompanyConfiguration/WarehouseModel.cs`, ... |
| `impact_history_too_large` | 409 | service result | 1 file: `Infrastructure/Costing/CostFlowSnapshot.Preview.cs` |
| `impact_history_unsupported` | 409 | service result | 1 file: `Infrastructure/Costing/CostFlowSnapshot.Preview.cs` |
| `import_not_found` | 404 | service result | 5 files: `Infrastructure/Imports/ImportManagementService.cs`, `Infrastructure/Imports/ImportService.Approval.cs`, `Infrastructure/Imports/ImportService.DryRun.cs`, ... |
| `integrity_failure` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.cs` |
| `invalid` | 400 | field validation | 10 files: `Infrastructure/Cash/CashAccountModel.cs`, `Infrastructure/Cheques/ChequePolicyService.cs`, `Infrastructure/Cheques/ChequeReadService.cs`, ... |
| `invalid_body` | 400 | endpoint | 1 file: `Api/Notes/PersonalNoteEndpoints.cs` |
| `invalid_cash_account` | 400 | endpoint | 1 file: `Api/Company/LedgerReportEndpoints.cs` |
| `invalid_characters` | 400 | field validation | 4 files: `Infrastructure/Inventory/ExpiryCorrection.cs`, `Infrastructure/Inventory/NegativeStock.cs`, `Infrastructure/Inventory/StockAdjustment.cs`, ... |
| `invalid_check_digit` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryModel.cs` |
| `invalid_classification_request` | 409 | service result | 1 file: `Infrastructure/Costing/ClassificationEvidence.cs` |
| `invalid_code` | 400, 401 | endpoint, field validation | 2 files: `Api/Auth/AuthEndpoints.cs`, `Infrastructure/Parties/PartyModel.cs` |
| `invalid_columns` | 400 | field validation | 1 file: `Infrastructure/Reporting/ReportExport.cs` |
| `invalid_comparison` | 400 | endpoint | 2 files: `Api/Company/FinancialStatementEndpoints.cs`, `Api/Company/LedgerReportEndpoints.cs` |
| `invalid_credentials` | 401 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `invalid_currency_code` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/CompanyConfigurationService.cs` |
| `invalid_current_password` | 400 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `invalid_date` | 400 | endpoint, field validation | 8 files: `Api/Company/DailyTransactionEndpoints.cs`, `Api/Company/DocumentMovementEndpoints.cs`, `Api/Company/ExchangeRateEndpoints.cs`, ... |
| `invalid_decimal` |  | infra | 1 file: `Infrastructure/Imports/ImportMapping.cs` |
| `invalid_display_name` | 400 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `invalid_doc_type` | 400 | endpoint, field validation | 4 files: `Api/Company/DailyTransactionEndpoints.cs`, `Api/Company/DocumentMovementEndpoints.cs`, `Infrastructure/DailyTransactions/DailyTransactionService.cs`, ... |
| `invalid_family` | 400 | field validation | 1 file: `Infrastructure/DocumentReports/DocumentMovementManagementService.cs` |
| `invalid_format` | 400 | field validation | 7 files: `Infrastructure/CompanyConfiguration/BranchValidation.cs`, `Infrastructure/CompanyConfiguration/ChartModel.cs`, `Infrastructure/CompanyConfiguration/ConfigurationValidation.cs`, ... |
| `invalid_group_by` | 400 | endpoint | 1 file: `Api/Company/DocumentMovementEndpoints.cs` |
| `invalid_grouping` | 400 | endpoint | 1 file: `Api/Company/LedgerReportEndpoints.cs` |
| `invalid_header_row` | 400 | field validation | 1 file: `Infrastructure/Imports/ImportService.cs` |
| `invalid_if_match` | 400 | endpoint | 44 files: `Api/Access/AccessEndpoints.cs`, `Api/Company/AccountEndpoints.cs`, `Api/Company/ApprovalPolicyEndpoints.cs`, ... |
| `invalid_impact_roots` | 409 | service result | 2 files: `Infrastructure/Costing/CostFlowSnapshot.Compensation.cs`, `Infrastructure/Costing/CostFlowSnapshot.cs` |
| `invalid_impact_source` | 409 | service result | 1 file: `Infrastructure/Costing/CostFlowSnapshot.Source.cs` |
| `invalid_integer` |  | infra | 1 file: `Infrastructure/Imports/ImportMapping.cs` |
| `invalid_length_or_digits` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryModel.cs` |
| `invalid_level` | 400 | field validation | 1 file: `Infrastructure/Ledger/LedgerReportService.cs` |
| `invalid_login` | 400 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `invalid_method` | 400 | field validation | 2 files: `Infrastructure/Inventory/CompanyInventoryService.cs`, `Infrastructure/Inventory/InventoryModel.cs` |
| `invalid_name` | 400 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `invalid_period_end` | 400 | endpoint | 1 file: `Api/Company/NegativeStockEndpoints.cs` |
| `invalid_range` | 400 | endpoint, field validation | 11 files: `Api/Company/AggregationEndpoints.cs`, `Api/Company/FinancialStatementEndpoints.cs`, `Api/Company/LedgerReportEndpoints.cs`, ... |
| `invalid_replay_input` | 409 | service result | 1 file: `Infrastructure/Costing/CostFlowSnapshot.Preview.cs` |
| `invalid_request` | 400 | endpoint, field validation, service result | 25 files: `Api/Access/AccessEndpoints.cs`, `Api/Auth/AuthEndpoints.cs`, `Api/Company/AggregationEndpoints.cs`, ... |
| `invalid_row` | 400 | field validation | 1 file: `Infrastructure/Imports/ImportService.DryRun.cs` |
| `invalid_scope` | 400 | endpoint, service result | 3 files: `Api/Notes/PersonalNoteEndpoints.cs`, `Api/Preferences/PreferenceEndpoints.cs`, `Infrastructure/Access/AccessService.cs` |
| `invalid_selection` | 400 | endpoint, field validation, service result | 2 files: `Api/Company/AggregationEndpoints.cs`, `Infrastructure/Reporting/AggregationReport.cs` |
| `invalid_sort` | 400 | field validation | 1 file: `Infrastructure/Ledger/LedgerReportService.cs` |
| `invalid_status` | 400 | endpoint | 4 files: `Api/Company/DailyTransactionEndpoints.cs`, `Api/Company/ImportEndpoints.cs`, `Api/Company/JournalEndpoints.cs`, ... |
| `invalid_tax_context` | 400 | service result | 1 file: `Infrastructure/Taxes/TaxConfigService.cs` |
| `invalid_text` | 400 | field validation | 3 files: `Infrastructure/CommercialAccounting/CommercialAccountingService.cs`, `Infrastructure/FlowMode/FlowModeModel.cs`, `Infrastructure/PurchaseAccounting/PurchaseAccountingService.cs` |
| `invalid_url` | 400 | field validation | 2 files: `Infrastructure/CompanyConfiguration/BranchValidation.cs`, `Infrastructure/CompanyConfiguration/ConfigurationValidation.cs` |
| `invalid_value` | 400 | endpoint, field validation | 14 files: `Api/Company/AttachmentRetentionEndpoints.cs`, `Api/Company/NumberingRegisterEndpoints.cs`, `Api/Company/StockTrackingEndpoints.cs`, ... |
| `invalid_view` | 400 | endpoint | 1 file: `Api/Company/DocumentMovementEndpoints.cs` |
| `invalid_worksheet` | 400 | field validation | 1 file: `Infrastructure/Imports/ImportService.cs` |
| `invariant_violation` | 409 | service result | 12 files: `Infrastructure/Attachments/AttachmentRetentionService.cs`, `Infrastructure/Attachments/AttachmentService.cs`, `Infrastructure/Cheques/ChequeRegisterService.cs`, ... |
| `item_not_found` | 400, 404 | field validation, service result | 2 files: `Infrastructure/Commercial/CommercialDocumentService.cs`, `Infrastructure/Inventory/InventoryManagementService.cs` |
| `journal_entry_not_found` | 404 | service result | 1 file: `Infrastructure/Ledger/JournalManagementService.cs` |
| `last_administrator` | 409 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `last_company_administrator` | 409 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `last_identity_administrator` | 409 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `line_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/TrackingTraceRead.cs` |
| `lines_required` | 400 | field validation | 1 file: `Infrastructure/CommercialAccounting/CommercialAccountingService.cs` |
| `link_exists` | 409 | service result | 1 file: `Infrastructure/Commercial/DocumentLinkService.cs` |
| `local_party_already_linked` | 409 | service result | 1 file: `Infrastructure/Parties/PartyRegistryStore.cs` |
| `login_taken` | 409 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `lot_expired` | 409 | service result | 1 file: `Infrastructure/Inventory/TrackingReassignment.cs` |
| `lot_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/TrackingTraceRead.cs` |
| `lot_or_serial_required` | 400 | field validation | 1 file: `Infrastructure/Inventory/ExpiryCorrection.cs` |
| `malware_detected` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.Guard.cs` |
| `mapping_draft_not_found` | 404 | service result | 2 files: `Infrastructure/CommercialAccounting/CommercialAccountingService.cs`, `Infrastructure/PurchaseAccounting/PurchaseAccountingService.cs` |
| `mapping_version_not_found` | 404 | service result | 1 file: `Infrastructure/Reporting/FinancialStatements.cs` |
| `masked_value` | 400 | field validation | 1 file: `Infrastructure/Cash/CashAccountModel.cs` |
| `match_invalid` | 400 | service result | 1 file: `Infrastructure/BankReconciliation/BankReconciliationService.cs` |
| `member_not_found` | 404 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `mfa_enrolment_required` | 403 | endpoint | 2 files: `Api/Access/AccessEndpoints.cs`, `Api/Auth/MfaPolicies.cs` |
| `mfa_not_enrolled` | 409 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `mfa_policy_requires_own_enrolment` | 409 | service result | 1 file: `Infrastructure/Identity/MfaPolicyService.cs` |
| `mfa_step_up_required` | 401 | endpoint | 2 files: `Api/Access/AccessEndpoints.cs`, `Api/Auth/MfaPolicies.cs` |
| `min_stock_exists` | 409 | service result | 1 file: `Infrastructure/Inventory/MinStock.cs` |
| `missing_request_header` |  | endpoint | 1 file: `Api/Auth/HasmAuthentication.cs` |
| `mixed_base_currency` | 409 | service result | 1 file: `Infrastructure/Reporting/AggregationReport.cs` |
| `must_be_first_of_month` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/FiscalModel.cs` |
| `must_be_positive` | 400 | field validation | 1 file: `Infrastructure/Receivables/AllocationService.cs` |
| `must_not_be_negative` | 400 | field validation | 1 file: `Infrastructure/Ledger/ApprovalModel.cs` |
| `name_required` | 400 | field validation | 6 files: `Infrastructure/CompanyConfiguration/BranchValidation.cs`, `Infrastructure/CompanyConfiguration/ChartModel.cs`, `Infrastructure/CompanyConfiguration/ConfigurationValidation.cs`, ... |
| `negative_obligation_open` | 409 | service result | 2 files: `Infrastructure/CompanyConfiguration/CompanyWarehouseService.cs`, `Infrastructure/Inventory/CompanyInventoryService.cs` |
| `no_release_request` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.ScanWorkflow.cs` |
| `no_tax_policy` | 409 | service result | 1 file: `Infrastructure/Taxes/TaxConfigService.cs` |
| `not_allowed` | 400 | field validation | 2 files: `Infrastructure/CompanyConfiguration/ChartModel.cs`, `Infrastructure/Inventory/StockDocumentModel.cs` |
| `not_applicable` | 400 | endpoint, field validation | 2 files: `Api/Company/TrackingReportEndpoints.cs`, `Infrastructure/Ledger/ApprovalModel.cs` |
| `not_found` | 404 | endpoint, service result | 3 files: `Api/Auth/AuthEndpoints.cs`, `Infrastructure/Inbox/DocumentActivityService.cs`, `Infrastructure/Preferences/UserPreferenceService.cs` |
| `not_posted` | 404 | endpoint | 1 file: `Api/Company/StockPostingEndpoints.cs` |
| `note_limit` | 409 | service result | 1 file: `Infrastructure/Notes/PersonalNoteService.cs` |
| `note_not_found` | 404 | service result | 1 file: `Infrastructure/Notes/PersonalNoteService.cs` |
| `nothing_to_apply` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.Approval.cs` |
| `nothing_to_reverse` | 409 | service result | 1 file: `Infrastructure/Ledger/FiscalYearClosingService.cs` |
| `obligation_account_must_be_liability` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryAccounting.cs` |
| `obligation_equals_counter_account` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryAccounting.cs` |
| `only_when_both_modes` | 400 | field validation | 1 file: `Infrastructure/FlowMode/FlowModeModel.cs` |
| `opening_reversal_must_be_dated_opening_date` | 409 | service result | 1 file: `Infrastructure/Ledger/FiscalYearClosingService.cs` |
| `original_corrupted` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.cs` |
| `original_unavailable` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.cs` |
| `out_of_range` | 400 | endpoint, field validation | 18 files: `Api/Company/DocumentFlowEndpoints.cs`, `Api/Preferences/SecurityNoticeEndpoints.cs`, `Infrastructure/Cheques/ChequeReadService.cs`, ... |
| `parent_not_found` | 400 | field validation | 2 files: `Infrastructure/CompanyConfiguration/ChartOfAccountsService.cs`, `Infrastructure/Ledger/CostCenterService.cs` |
| `parent_type_mismatch` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/ChartOfAccountsService.cs` |
| `party_not_found` | 400, 404 | field validation, service result | 2 files: `Infrastructure/Commercial/CommercialDocumentService.cs`, `Infrastructure/Parties/PartyService.cs` |
| `payload_mismatch` | 403 | service result | 1 file: `Infrastructure/Identity/MfaPolicyService.cs` |
| `payload_too_large` | 413 | endpoint | 5 files: `Api/Company/BankReconciliationApiSetup.cs`, `Api/Company/BankReconciliationEndpoints.cs`, `Api/Company/CommercialReconciliationEndpoints.cs`, ... |
| `permission_denied` | 403 | service result | 1 file: `Infrastructure/BankReconciliation/Reports/BankReconciliationReportService.cs` |
| `plan_stale` | 409 | service result | 1 file: `Infrastructure/Imports/ImportService.Approval.cs` |
| `policy_activation_not_authorized` | 409 | service result | 1 file: `Infrastructure/Cheques/ChequePolicyService.cs` |
| `precondition_required` | 428 | endpoint, service result | 58 files: `Api/Access/AccessEndpoints.cs`, `Api/Company/BankReconciliationEndpoints.cs`, `Api/Company/CompanyConfigurationEndpoints.cs`, ... |
| `preference_limit` | 409 | service result | 1 file: `Infrastructure/Preferences/UserPreferenceService.cs` |
| `principal_required` | 403 | service result | 1 file: `Infrastructure/BankReconciliation/Reports/BankReconciliationReportService.cs` |
| `print_not_enabled` | 501 | endpoint | 1 file: `Api/Company/PrintSetup.cs` |
| `print_seal_invalid` | 400 | service result | 1 file: `Infrastructure/PrintTemplates/PrintTemplateService.cs` |
| `print_template_body_invalid` | 400 | service result | 1 file: `Infrastructure/PrintTemplates/PrintTemplateService.cs` |
| `print_template_invalid` | 400 | service result | 1 file: `Infrastructure/PrintTemplates/PrintTemplateService.cs` |
| `print_template_not_found` | 404 | endpoint | 1 file: `Api/Company/PrintTemplateEndpoints.cs` |
| `print_template_version_not_found` | 404 | endpoint | 1 file: `Api/Company/PrintTemplateEndpoints.cs` |
| `profile_not_set` | 409 | service result | 1 file: `Infrastructure/CompanyConfiguration/CompanyConfigurationService.cs` |
| `proposal_not_found` | 404 | service result | 1 file: `Infrastructure/Parties/PartyRegistryStore.cs` |
| `purchase_document_not_found` | 404 | service result | 1 file: `Infrastructure/Purchasing/PurchaseDocumentManagementService.cs` |
| `purchase_mapping_not_configured` | 404 | service result | 1 file: `Infrastructure/PurchaseAccounting/PurchaseAccountingService.cs` |
| `quota_decision_refused` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.ScanWorkflow.cs` |
| `quota_exceeded` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.Guard.cs` |
| `quota_lower_refused` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.ScanWorkflow.cs` |
| `quota_request_not_found` | 404 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.ScanWorkflow.cs` |
| `quota_request_refused` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.ScanWorkflow.cs` |
| `rate_missing` | 404 | service result | 1 file: `Infrastructure/Ledger/ExchangeRateManagementService.cs` |
| `reactivation_approval_required` | 403 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |
| `reason_required` | 400 | field validation | 1 file: `Infrastructure/Commercial/DocumentLinkService.ShortClose.cs` |
| `reassignment_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/TrackingReassignment.cs` |
| `receipt_counter_equals_open_obligation_account` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryAccounting.cs` |
| `reconciliation_not_enabled` | 501 | endpoint | 1 file: `Api/Company/BankReconciliationApiSetup.cs` |
| `recorded_event_changed` | 409 | service result | 1 file: `Infrastructure/CommercialAccounting/CogsReclassRecreateService.cs` |
| `recreate_retry` | 409 | service result | 1 file: `Infrastructure/CommercialAccounting/CogsReclassRecreateService.cs` |
| `recurring_cycle_not_due` | 412 | service result | 1 file: `Infrastructure/Recurring/RecurringRunLedgerService.cs` |
| `recurring_cycle_out_of_range` | 400 | service result | 1 file: `Infrastructure/Recurring/RecurringRunLedgerService.cs` |
| `recurring_document_invalid` | 400 | service result | 1 file: `Infrastructure/Recurring/RecurringRunLedgerService.cs` |
| `recurring_failure_reason_invalid` | 400 | service result | 1 file: `Infrastructure/Recurring/RecurringRunLedgerService.cs` |
| `recurring_not_enabled` | 501 | endpoint | 1 file: `Api/Company/RecurringApiSetup.cs` |
| `recurring_retry_not_available` | 501 | endpoint | 1 file: `Api/Company/RecurringEndpoints.cs` |
| `recurring_rule_invalid` | 400 | service result | 1 file: `Infrastructure/Recurring/RecurringRunLedgerService.cs` |
| `recurring_run_invalid` | 400 | service result | 1 file: `Infrastructure/Recurring/RecurringRunLedgerService.cs` |
| `recurring_run_not_found` | 404 | endpoint | 1 file: `Api/Company/RecurringEndpoints.cs` |
| `recurring_run_state_unknown` | 409 | service result | 1 file: `Infrastructure/Recurring/RecurringRunLedgerService.cs` |
| `reference_invalid` | 400 | field validation | 2 files: `Infrastructure/Purchasing/PurchaseDocumentService.cs`, `Infrastructure/Sales/SalesDocumentService.cs` |
| `reference_not_found` | 400, 409 | field validation, service result | 2 files: `Infrastructure/Cheques/ChequeRegisterService.cs`, `Infrastructure/Commercial/CommercialDocumentService.cs` |
| `registry_unavailable` | 409, 503 | endpoint, service result | 2 files: `Api/Company/PartyEndpoints.cs`, `Infrastructure/Parties/PartyService.cs` |
| `reopen_request_not_found` | 404 | service result | 1 file: `Infrastructure/CompanyConfiguration/FiscalCalendarManagementService.cs` |
| `repeated` | 400 | endpoint | 4 files: `Api/Company/DocumentFlowEndpoints.cs`, `Api/Company/DocumentMovementEndpoints.cs`, `Api/Company/NumberingRegisterEndpoints.cs`, ... |
| `report_designer_not_enabled` | 501 | endpoint | 1 file: `Api/Company/ReportDesignerEndpoints.cs` |
| `report_not_found` | 404 | endpoint | 1 file: `Api/Company/FinancialStatementEndpoints.cs` |
| `report_too_large` | 409 | service result | 2 files: `Infrastructure/DailyTransactions/DailyTransactionService.cs`, `Infrastructure/DocumentReports/DocumentMovementManagementService.cs` |
| `representative_applies_to_sales_only` | 400 | field validation | 1 file: `Infrastructure/DailyTransactions/DailyTransactionService.cs` |
| `representative_invalid` | 400 | field validation | 1 file: `Infrastructure/Sales/SalesDocumentService.cs` |
| `request_open` | 409 | service result | 1 file: `Infrastructure/Parties/PartyService.cs` |
| `required` | 400 | endpoint, field validation | 51 files: `Api/Company/AllocationReadEndpoints.cs`, `Api/Company/AttachmentRetentionEndpoints.cs`, `Api/Company/DailyTransactionEndpoints.cs`, ... |
| `review_invalid` | 400 | service result | 1 file: `Infrastructure/BankReconciliation/BankReconciliationService.cs` |
| `revision_conflict` | 412 | endpoint, service result | 9 files: `Api/Access/AccessEndpoints.cs`, `Api/Company/CompanyConfigurationEndpoints.cs`, `Api/Notes/PersonalNoteEndpoints.cs`, ... |
| `role_already_inactive` | 409 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `role_exists` | 409 | service result | 1 file: `Infrastructure/Parties/PartyRoleService.cs` |
| `role_holders_changed_since_request` | 409 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `role_name_taken` | 409 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `role_not_found` | 404 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `sales_document_not_found` | 404 | endpoint, service result | 2 files: `Api/Company/SalesDocumentEndpoints.cs`, `Infrastructure/Sales/SalesDocumentManagementService.cs` |
| `same_as_decimal` | 400 | field validation | 1 file: `Infrastructure/Imports/ImportMapping.cs` |
| `same_warehouse` | 400 | field validation | 1 file: `Infrastructure/Inventory/StockDocumentModel.cs` |
| `scanner_not_enabled` | 409 | service result | 1 file: `Infrastructure/Attachments/AttachmentService.ScanWorkflow.cs` |
| `scope_not_verifiable` | 400 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `serial_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/TrackingTraceRead.cs` |
| `service_cannot_be_tracked` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryModel.cs` |
| `session_invalid` | 400 | service result | 2 files: `Infrastructure/BankReconciliation/BankReconciliationService.cs`, `Infrastructure/BankReconciliation/Reports/BankReconciliationReportService.cs` |
| `session_not_found` | 404 | endpoint, service result | 2 files: `Api/Company/BankReconciliationEndpoints.cs`, `Infrastructure/BankReconciliation/Reports/BankReconciliationReportService.cs` |
| `stale_revision` | 412 | service result | 1 file: `Infrastructure/Reporting/Designer/ReportDesignStore.cs` |
| `standard_template_not_found` | 404 | endpoint | 1 file: `Api/Company/PrintStandardTemplateEndpoints.cs` |
| `statement_invalid` | 400 | service result | 1 file: `Infrastructure/BankReconciliation/BankReconciliationService.cs` |
| `statement_line_invalid` | 400 | service result | 1 file: `Infrastructure/BankReconciliation/BankReconciliationService.cs` |
| `statement_source_not_registered` | 409, 501 | endpoint, service result | 2 files: `Api/Company/ReceivablesStatementEndpoints.cs`, `Infrastructure/Reporting/ReceivablesReportDocuments.cs` |
| `statement_source_store_not_configured` | 501 | endpoint | 1 file: `Api/Company/BankReconciliationEndpoints.cs` |
| `stocktake_not_found` | 404 | service result | 1 file: `Infrastructure/Inventory/StocktakeService.cs` |
| `subject_kind_invalid` | 400 | endpoint | 1 file: `Api/Company/AttachmentRetentionEndpoints.cs` |
| `supplier_document_date_invalid` | 400 | field validation | 1 file: `Infrastructure/Purchasing/PurchaseDocumentService.cs` |
| `supplier_document_number_invalid` | 400 | field validation | 1 file: `Infrastructure/Purchasing/PurchaseDocumentService.cs` |
| `template_incompatible` | 409 | service result | 1 file: `Infrastructure/Imports/ImportTemplateService.cs` |
| `template_not_found` | 404 | endpoint, service result | 3 files: `Api/Company/MigrationTemplateEndpoints.cs`, `Infrastructure/CompanyConfiguration/ChartOfAccountsService.cs`, `Infrastructure/Imports/ImportTemplateService.cs` |
| `too_long` | 400 | field validation | 17 files: `Infrastructure/Cash/CashAccountModel.cs`, `Infrastructure/CompanyConfiguration/FiscalCalendarService.cs`, `Infrastructure/CompanyConfiguration/FiscalModel.cs`, ... |
| `too_many` | 400 | field validation | 7 files: `Infrastructure/InterBranch/Api/ClearingBalanceReadService.cs`, `Infrastructure/Inventory/InventoryModel.cs`, `Infrastructure/Inventory/StockDocumentModel.cs`, ... |
| `too_many_attempts` | 429 | endpoint | 2 files: `Api/Auth/AuthEndpoints.cs`, `Api/Inbox/InboxEndpoints.cs` |
| `too_many_decimals` | 400 | field validation | 1 file: `Infrastructure/Ledger/ApprovalModel.cs` |
| `too_many_lines` | 400 | field validation | 2 files: `Infrastructure/CommercialAccounting/CommercialAccountingService.cs`, `Infrastructure/Inventory/TrackingReassignment.cs` |
| `too_many_taxes` | 400 | field validation | 1 file: `Infrastructure/PurchaseAccounting/PurchaseAccountingService.cs` |
| `too_short` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/FiscalModel.cs` |
| `unauthenticated` | 401 | endpoint | 11 files: `Api/Access/AccessEndpoints.cs`, `Api/Auth/AuthEndpoints.cs`, `Api/Company/AggregationEndpoints.cs`, ... |
| `unit_not_found` | 400 | field validation | 1 file: `Infrastructure/Commercial/CommercialDocumentService.cs` |
| `unknown_adapter` | 400, 409 | field validation, service result | 4 files: `Infrastructure/Imports/ImportManagementService.cs`, `Infrastructure/Imports/ImportService.Approval.cs`, `Infrastructure/Imports/ImportService.DryRun.cs`, ... |
| `unknown_country` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/ConfigurationValidation.cs` |
| `unknown_document_type` | 400 | field validation | 1 file: `Infrastructure/Ledger/ApprovalModel.cs` |
| `unknown_flow` | 400 | field validation | 2 files: `Infrastructure/FlowMode/FlowModeModel.cs`, `Infrastructure/FlowMode/FlowModePolicyService.cs` |
| `unknown_permission` | 400 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `unknown_role` | 400 | service result | 1 file: `Infrastructure/Identity/MfaPolicyService.cs` |
| `unknown_time_zone` | 400 | field validation | 1 file: `Infrastructure/CompanyConfiguration/ConfigurationValidation.cs` |
| `unsupported_format` | 400 | field validation | 1 file: `Infrastructure/Reporting/ReportExport.cs` |
| `unsupported_media_type` | 415 | endpoint | 2 files: `Api/Company/BankReconciliationEndpoints.cs`, `Api/Company/CommercialReconciliationEndpoints.cs` |
| `unsupported_value` | 400 | field validation | 2 files: `Infrastructure/CompanyConfiguration/CompanyConfigurationService.cs`, `Infrastructure/CompanyConfiguration/ConfigurationValidation.cs` |
| `upload_busy` | 503 | endpoint | 1 file: `Api/Company/AttachmentEndpoints.cs` |
| `upload_timeout` | 408 | endpoint | 1 file: `Api/Company/AttachmentEndpoints.cs` |
| `use_propose` | 400 | field validation | 1 file: `Infrastructure/Parties/PartyModel.cs` |
| `user_not_found` | 404 | service result | 1 file: `Infrastructure/Access/AccessService.cs` |
| `validation_failed` | 400 | endpoint | 10 files: `Api/Company/CommercialReconciliationEndpoints.cs`, `Api/Company/DocumentMovementEndpoints.cs`, `Api/Company/ExpiryCorrectionEndpoints.cs`, ... |
| `variance_equals_obligation_account` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryAccounting.cs` |
| `variance_equals_receipt_counter_account` | 400 | field validation | 1 file: `Infrastructure/Inventory/InventoryAccounting.cs` |
| `version_conflict` | 409 | service result | 3 files: `Infrastructure/Imports/ImportTemplateService.cs`, `Infrastructure/Pricing/PricingConfigService.cs`, `Infrastructure/Taxes/TaxConfigService.cs` |
| `warehouse_not_found` | 400, 404 | field validation, service result | 3 files: `Infrastructure/Commercial/CommercialDocumentService.cs`, `Infrastructure/CompanyConfiguration/WarehouseManagementService.cs`, `Infrastructure/Costing/CostFlowSnapshot.Items.cs` |
| `weak_password` | 400 | endpoint | 1 file: `Api/Auth/AuthEndpoints.cs` |

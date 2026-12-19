import { ApiError } from "@hasm/api-client";
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { errorText } from "./components";
import { catalog } from "./messages";

/**
 * Release 1 regression (Arabic/English parity of server refusals): every error code literal the API layer can return either has a
 * translation (any `...error.<code>` or `...field.<code>` key, in both languages) or is explicitly accepted below as falling back to
 * the generic, status-based message. The accepted list is closed: a new untranslated code fails this test.
 * LIMITATION: codes passed dynamically (e.g. Error(409, r.Code)) are not visible to this static scan; their translation is tested
 * by the screen that owns them.
 */
const apiDir = join(__dirname, "../../../../backend/Hasm.Api");
const sources = (d: string): string[] => readdirSync(d).flatMap((f) => {
  const p = join(d, f);
  if (statSync(p).isDirectory()) return /^(bin|obj)$/.test(f) ? [] : sources(p);
  return f.endsWith(".cs") ? [p] : [];
});

/**
 * Codes the regexes below cannot see because the service returns the bare literal from a helper (`return "unknown_key";`). Each entry pins the exact
 * source text, so the entry becomes stale (and the test fails) if the code is removed or renamed.
 */
const COUNTER_ANCHOR = 'e.Replace("inventory_account", "counter_account")';        // InventoryAccounting.ValidateForPostingAsync derives the counter-account codes from the inventory-account codes
const NON_LITERAL_CODES: Record<string, string> = {
  unknown_key: 'return "unknown_key";',
  counter_account_not_found: COUNTER_ANCHOR, counter_account_not_postable: COUNTER_ANCHOR, counter_account_inactive: COUNTER_ANCHOR, counter_account_currency_not_base: COUNTER_ANCHOR,
};

const infraDir = join(__dirname, "../../../../backend/Hasm.Infrastructure");
const serviceCodeFiles = (): Map<string, string[]> => {
  const found = new Map<string, string[]>();
  for (const f of sources(infraDir)) {
    const text = readFileSync(f, "utf8");
    const add = (c: string | undefined) => found.set(c!, [...(found.get(c!) ?? []), relative(infraDir, f).replaceAll("\\", "/")]);
    for (const [code, anchor] of Object.entries(NON_LITERAL_CODES)) if (text.includes(anchor)) add(code);
    // Result/abort factories carrying a status enum then the code: Fail(AccessStatus.Conflict, "x"), Fail<T>(ConfigStatus.NotFound, "x"), new Abort(ConfigStatus.Conflict, "x")
    for (const m of text.matchAll(/\b(?:Fail|Abort)(?:<[^>()]*>)?\(\s*(?:new\s+\w+\s*\(\s*)?[A-Za-z]+Status\.[A-Za-z]+\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    for (const m of text.matchAll(/\bnew\s+Abort\(\s*[A-Za-z]+Status\.[A-Za-z]+\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // Abort with a leading argument: new Abort(null, ConfigStatus.Conflict, "x")
    for (const m of text.matchAll(/\bnew\s+Abort\(\s*[^,()]+,\s*[A-Za-z]+Status\.[A-Za-z]+\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // per-field refusals: new FieldError(field, "x")
    for (const m of text.matchAll(/\bnew\s+FieldError\(\s*[^,()]+(?:\([^()]*\))?[^,()]*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // exceptions whose first argument is the client code and which services relay to endpoints
    for (const m of text.matchAll(/\bnew\s+(?:Costing|Pricing|ChartOperation|InventoryOperation|ImportApply|ImportRejected)Exception\(\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // database-message mapping (JournalService): `_ when message.Contains("x") => "x"`, and error-string returns: `return "x";`
    for (const m of text.matchAll(/\bwhen\s+\w+\.Contains\([^)]*\)\s*=>\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    for (const m of text.matchAll(/\breturn\s+"([a-z]+(?:_[a-z0-9]+)+)";/g)) add(m[1]);
    // purchase price refusals relayed by the commercial document service: new PurchasePriceRefusal(-1, "x")
    for (const m of text.matchAll(/\bnew\s+PurchasePriceRefusal\(\s*-?\w+\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // Refuse("x")
    for (const m of text.matchAll(/\bRefuse\(\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    // Service exception helpers: Conflict("x"), Refused("x"), Forbidden("x"), NotFound("x"), Invalid("field", "x")
    for (const m of text.matchAll(/\b(?:Conflict|Refused|Forbidden|NotFound|Bad|Denied)(?:<[^>()]*>)?\(\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
    for (const m of text.matchAll(/\bInvalid\(\s*"[A-Za-z]+"\s*,\s*"([a-z][a-z0-9_]+)"/g)) add(m[1]);
  }
  return found;
};

const SKIP_DIRS = /^(Backup|CompanyDatabase|SystemDatabase|Migrations|Audit|Encryption|Security|Runtime|Identity|Installer|Updates)\//;
const SKIP_LINE = /(\b(SELECT|INSERT|UPDATE|DELETE|FROM|WHERE|CREATE|ALTER|GRANT|JOIN|ORDER BY|RETURNING|COMMENT|VALUES|ON CONFLICT)\b|\$@?"|@"|Log[A-Z]\w*\(|\.Parameters|AddWithValue|GetOrdinal|nameof|AuditEvent|\bconst string\b|^\s*\/\/)/;
const supersetLiterals = (): Map<string, string[]> => {
  const found = new Map<string, string[]>();
  for (const f of sources(infraDir)) {
    const rel = relative(infraDir, f).replaceAll("\\", "/");
    if (SKIP_DIRS.test(rel)) continue;
    for (const raw of readFileSync(f, "utf8").split("\n")) {
      if (SKIP_LINE.test(raw)) continue;
      const line = raw.replace(/\/\/.*$/, "");
      for (const m of line.matchAll(/(?<![\\$@])"([a-z][a-z0-9]*(?:_[a-z0-9]+)+)"/g)) found.set(m[1]!, [...(found.get(m[1]!) ?? []), rel]);
    }
  }
  return found;
};

const serverCodes = (): string[] => {
  const found = new Set<string>();
  for (const f of sources(apiDir)) {
    const text = readFileSync(f, "utf8");
    for (const m of text.matchAll(/\b(?:Error|Bad|Conflict|Forbidden|NotFound)\(\s*(?:\d{3}\s*,\s*|"[A-Za-z]+"\s*,\s*)"([a-z][a-z0-9_]+)"/g)) found.add(m[1]!);
    for (const m of text.matchAll(/\berror\s*=\s*"([a-z][a-z0-9_]+)"/g)) found.add(m[1]!);
  }
  return [...found].sort();
};

/**
 * Service codes deliberately WITHOUT client text. Closed list, each with its reason. Every code here must (a) be declared only in the listed internal
 * areas of Hasm.Infrastructure and (b) those areas must not be referenced from Hasm.Api (the tripwire below). Wiring one of them to an endpoint
 * therefore fails the test and forces a translation instead of a silent generic fallback.
 */
const INTERNAL_AREAS = [/^Costing\/(?!InventoryCostingService|CostingMath)/, /^Backup\//, /^Installer\//, /^Updates\//, /^Approvals\//, /^Cheques\/(?!ChequeRegisterService\.cs$)/, /^Receivables\/(?!AllocationService\.cs|ReceivableCreditLimitCheck\.cs$)/, /^DataMigration\//, /^Licensing\//, /^Diagnostics\/SupportBundle\.cs$/, /^Diagnostics\/KeyRotationCheck\.cs$/, /^Audit\/AuditFileSafety\.cs$/, /^Diagnostics\/SupportBundleSections\.cs$/, /^Alerts\/AlertChannel\.cs$/, /^Alerts\/SmtpAlertSender\.cs$/, /^Alerts\/AlertDispatch(Registration|Worker)\.cs$/, /^Diagnostics\/SupportBundleDataSource\.cs$/, /^BankReconciliation\/ReconciliationReopenWorkflow\.cs$/, /^Security\/EncryptionKeyRetirement\.cs$/, /^Ledger\/FxRates\/ClosingRateConfirmation\.cs$/, /^Ledger\/FxSettlement\/RealizedFxSettlementPlanner\.cs$/, /^Alerts\/(AlertDispatchComposition|OperationalAlert(Evaluator|Poller|Snapshots))\.cs$/, /^Diagnostics\/SupportBundleLiveInputs\.cs$/, /^Ledger\/FxRates\/(FxMonetaryClassificationDeriver|FxRateSourceModel|FxRateSupersede|MasterFxClassificationService|SqlFxRateSourceStore|MasterFxClosingRateReadService)\.cs$/, /^BankReconciliation\/ReconciliationEvidenceAssembler\.cs$/, /^PrintTemplates\/Preview\//, /^Purchasing\/(SqlSupplierInvoiceClearingWriter|SupplierInvoiceClearing|SupplierInvoiceClearingService)\.cs$/, /^Recurring\/(Alerts\/|MasterRecurringReadService\.cs$|RecurringRunRequeue\.cs$|Template\/)/, /^Reporting\/Designer\/(MasterReportPortableService\.cs$|Sql\/)/, /^Identity\/Identity(ReviewedTagging|Rotation)\.cs$/, /^Ledger\/FxRates\/(FxUnsupportedScopeGuard|MasterFxRemeasurementPreparation|MasterFxSettlementPreparation)\.cs$/, /^Purchasing\/(MasterSupplierClearingApplication|SqlSupplierInvoiceClearingReader)\.cs$/, /^Recurring\/(Master2RecurringAlertProjection|MasterRecurringDraftWorkflow|RecurringRunEngine)\.cs$/, /^Recurring\/Scheduler\//]  // 2026-12-18 M1 (PR 827): inert, Hasm.Api-unreferenced areas of the integrated batches; the tripwire below names their entry types;
const INTERNAL_API_TRIPWIRE = /\b(StatusTokenVerifier|StatusTokenPayload|StatusTokenVerdict|ActivationResponseData|CostHistorySnapshot|CostFlowSnapshot|CostFlowComparison|CostReplay\w*|CompensationPlan\w*|ClassificationEvidence|ReplaySchedule|EpochSchedule|CompensationCalculator|CompensationDateGuard|EpochContent|EpochLayerKey|EncryptionKeyRetirementService|PostgresPreflight|PreflightMessages|PreflightConsole|UpdatePackageVerifier|UpdatePackageException|UpdateTrust|UpdateSigningKeys|FirstGrantService|SecondAdministratorBootstrapService|OperatorMfaProof|WindowsPathRules|InstallLayout|AclPolicy|AclPrincipals|PreservationRules|LayoutCheck|AclPlan|PreservedSetMarker|ExistingAreaClassifier|SettingsContentGuard|InstallerWritablePaths|ExistingFolderGate|InstallJournalChain|IAclReader|ChequePolicyService|AgeingReport|LicenceStateService|LicenceEnforcement|TrialCounter|EntitlementVerifier|CanonicalMigrationReader|MigrationStageMachine|MigrationDutyProfileRules|MigrationReconciliation|MigrationAnalyzer|MigrationAnalysisResult|ControlConfigurationSnapshot|PartyControlBinding|ControlAccountClassifier|ControlAnalysisResult|ControlAnalysisService|MigrationReferenceValidator|ApprovalDescriber|UpdateLivePreflightReader|UpdateSpaceCheck|UpdateRoleSnapshotCheck|UpdateAdminPrivilegeCheck|SupportBundle\w*|StatementImportModel|KeyRotationCheck\w*|AuditFileSafety|AuditCopier|AuditExportCommands|AuditCliArgs|AlertChannel\w*|SmtpAlert\w*|AlertMailBuilder|ISmtpTransport|SystemNetSmtpTransport|ISecretSource|FileSecretSource|SecretSourceException|LicenceStatusProjection|CountedActionGate|LicenceCountedActionGate|NoOpCountedActionGate|DestinationProtection|AuditEpochs|CutoverChecks|CutoverEngine|ClosedBackupCommands|ReconciliationReopenWorkflow|ClosingRateConfirmationService|RealizedFxSettlementPlanner|KeyRetirementApprovalGate|RestoreExecuteApprovalGate|AllocationPostingCoordinator|AlertDispatchComposition|OperationalAlertEvaluator|OperationalAlertPoller|OperationalAlertSnapshots|FxMonetaryClassificationDeriver|FxRateSupersedeService|MasterFxClassificationService|SqlFxRateSourceStore|MasterFxClosingRateReadService|ReconciliationEvidenceAssembler|PrintPreviewService|SqlSupplierInvoiceClearingWriter|SupplierInvoiceClearingService|SupplierInvoiceMatcher|RecurringAlertBuilder|MasterRecurringReadService|RecurringRunRequeue|RecurringTemplateService|RecurringTemplateValidator|RecurringTemplateChangePlanner|MasterReportPortableService|SqlReportDesignStore|IdentityReviewedTagging|IdentityRotation|FxUnsupportedScopeGuard|MasterSupplierClearingApplication|MasterPurchaseModeApplication|Master2RecurringAlertProjection|EligibleRecurringDocumentFactory|RecurringAlertObserver|EncryptionKeyRetirement)\b/;
/** A reference to a generated schema-name dictionary (CompanySchema.X / SystemSchema.X: table and column identifiers only, no codes, no engine) is not a use of an internal engine of the same name
 *  (M1 2026-12-18: the close probes name CompanySchema.CompensationPlanExecutionJournal, the compensation journal table). */
const SCHEMA_DICTIONARY_REFERENCE = /\b(?:Hasm\.Infrastructure\.)?(?:CompanyDatabase\.)?(?:Company|System)Schema\.\w+/g;

const INTERNAL_SERVICE_CODES: Record<string, string> = {
  // M1 2026-12-18 (PR 827): codes of the inert areas added to INTERNAL_AREAS by the integrated batches.
  ...Object.fromEntries([
    "classification_written_once", "content_never_changes", "decided_evidence_never_changes", "decision_time_not_future_not_before_entry", "link_set_at_confirmation_only", "linked_posting_rate_must_match", "source_starts_at_revision_1", "status_change_not_allowed", "superseded_needs_confirmed_superseding_rate_same_currency_kind_date",
  ].map((c) => [c, "inert FX rate-source store and supersede rules (Ledger/FxRates/FxRateSupersede, SqlFxRateSourceStore, FxRateSourceModel; company 0081 inert): no Hasm.Api reference, the tripwire and INTERNAL_AREAS pin it; translate when an endpoint is added"])),
  ...Object.fromEntries([
    "clearing_register_guard_refused",
  ].map((c) => [c, "inert supplier-invoice clearing writer (Purchasing/SqlSupplierInvoiceClearingWriter, company 0076 inert): no Hasm.Api reference; translate when an endpoint is added"])),
  ...Object.fromEntries([
    "difference_invalid", "duplicate_match", "match_of_another_session", "voided_match_in_active_set", "session_superseded",
  ].map((c) => [c, "inert bank-reconciliation evidence assembler and reopen workflow (BankReconciliation/ReconciliationEvidenceAssembler, ReconciliationReopenWorkflow): not wired into Hasm.Api; translate when wired"])),
  ...Object.fromEntries([
    "disk_thresholds_invalid", "licence_percent_invalid", "max_raises_invalid", "repeat_after_invalid", "replica_max_age_invalid", "thresholds_missing",
  ].map((c) => [c, "operational alert evaluator and poller configuration (Alerts/OperationalAlertEvaluator, OperationalAlertPoller): host configuration validation, logged by the host, never an API response; no Hasm.Api reference"])),
  ...Object.fromEntries([
    "disposition_not_applicable", "disposition_unknown_user", "operator_required", "report_changed", "report_hash_malformed", "report_refused",
  ].map((c) => [c, "operator CLI of the identity tools (Identity/IdentityReviewedTagging, IdentityRotation): printed by Hasm.Admin to the operator, never an API response; no Hasm.Api reference"])),
  ...Object.fromEntries([
    "recurring_forecast_",
  ].map((c) => [c, "inert master recurring read service (Recurring/MasterRecurringReadService): a prefix of forecast notice codes; no Hasm.Api reference"])),
  // Q-L38: codes of areas that are already internal (INTERNAL_AREAS) and unreferenced by Hasm.Api and Hasm.Admin, added by the integrated batches without an entry.
  ...Object.fromEntries([
    "bind_host_invalid", "certificate_pfx_needs_key_custody", "certificate_subject_required", "database_host_invalid", "database_name_invalid", "database_port_invalid", "https_port_invalid", "preflight_not_passed", "server_host_invalid", "server_host_required", "ssl_root_certificate_invalid", "tls_validation_required", "uninstall_refused_",
  ].map((c) => [c, "install settings builder and uninstall planner (Installer/): operator tooling of the installer, no Hasm.Api reference (the area is internal and unreferenced by Hasm.Api); refusal text is printed by the installer, never an API response"])),
  ...Object.fromEntries([
    "resume_forward_not_offered", "update_already_applied", "update_journal_empty", "update_rolled_back",
  ].map((c) => [c, "update forward-resume (Updates/UpdateForwardResume): refusal codes printed by the Hasm.Admin update command line, never an endpoint response; Hasm.Api does not reference it"])),
  ...Object.fromEntries([
    "actor_invalid", "apply_unit_failed", "counter_authorization_missing", "duty_profile_unknown", "opening_already_applied", "opening_data_immutable", "plan_changed_since_approval", "stage_not_found",
  ].map((c) => [c, "migration apply engine (DataMigration/Apply: ApplyOrchestration, MigrationStageService, OpeningPlan, EvidenceRetention, ReferenceHistoryImport): no Hasm.Api or Hasm.Admin reference exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "compensation_bucket_mixed", "compensation_bucket_unbalanced", "compensation_execution_missing", "compensation_journal_mismatch", "compensation_line_count_mismatch", "compensation_line_invalid", "nothing_to_revalue", "revaluation_allocation_inconsistent",
  ].map((c) => [c, "compensation journal writer/buckets and revaluation write-down (Costing/, not InventoryCostingService or CostingMath): no caller and no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  already_exists: "the export or copy file (or its sidecar) already exists: refusal code of Audit/AuditFileSafety (Phase 4.6 S3b/S4 audit-export and audit-copy path safety), printed only by the Hasm.Admin command-line tool through AuditExportCommands; AuditFileSafety, AuditCopier and AuditExportCommands are not referenced by Hasm.Api (tripwire), never an API error code",
  parent_writable_by_others: "the destination directory is writable by group or others: refusal code of Audit/AuditFileSafety (Phase 4.6 S3b/S4 audit-export and audit-copy path safety), printed only by the Hasm.Admin command-line tool through AuditExportCommands; AuditFileSafety, AuditCopier and AuditExportCommands are not referenced by Hasm.Api (tripwire), never an API error code",
  path_invalid: "the operator's file or directory argument is not a usable path: refusal code of Audit/AuditFileSafety (Phase 4.6 S3b/S4 audit-export and audit-copy path safety), printed only by the Hasm.Admin command-line tool through AuditExportCommands; AuditFileSafety, AuditCopier and AuditExportCommands are not referenced by Hasm.Api (tripwire), never an API error code",
  path_not_absolute: "the operator's path argument is not absolute: refusal code of Audit/AuditFileSafety (Phase 4.6 S3b/S4 audit-export and audit-copy path safety), printed only by the Hasm.Admin command-line tool through AuditExportCommands; AuditFileSafety, AuditCopier and AuditExportCommands are not referenced by Hasm.Api (tripwire), never an API error code",
  path_traversal: "the operator's path argument contains a '..' segment: refusal code of Audit/AuditFileSafety (Phase 4.6 S3b/S4 audit-export and audit-copy path safety), printed only by the Hasm.Admin command-line tool through AuditExportCommands; AuditFileSafety, AuditCopier and AuditExportCommands are not referenced by Hasm.Api (tripwire), never an API error code",
  symbolic_link_refused: "a symbolic link or reparse point is on the operator's path: refusal code of Audit/AuditFileSafety (Phase 4.6 S3b/S4 audit-export and audit-copy path safety), printed only by the Hasm.Admin command-line tool through AuditExportCommands; AuditFileSafety, AuditCopier and AuditExportCommands are not referenced by Hasm.Api (tripwire), never an API error code",
  write_failed: "the new export or copy file could not be written: refusal code of Audit/AuditFileSafety (Phase 4.6 S3b/S4 audit-export and audit-copy path safety), printed only by the Hasm.Admin command-line tool through AuditExportCommands; AuditFileSafety, AuditCopier and AuditExportCommands are not referenced by Hasm.Api (tripwire), never an API error code",
  ...Object.fromEntries([
    "ok_permissions_not_checked", "permissions_open", "unreadable_or_invalid", "open_timeout",
  ].map((c) => [c, "STATUS code printed by the Hasm.Admin key-rotation-check command (Diagnostics/KeyRotationCheck, Phase 4.6 S7): command-line output of an operator tool, never an API error code and never serialised to a client (link_refused is already translated)"])),
  ...Object.fromEntries([
    "status_token_key_invalid", "status_token_key_revoked", "status_token_malformed", "status_token_not_applicable", "status_token_not_yet_valid", "status_token_window_invalid", "status_token_signature_invalid", "status_token_stale", "status_token_unknown_key", "status_token_verification_error", "status_token_wrong_activation", "status_token_wrong_key_binding", "status_token_wrong_licence",
  ].map((c) => [c, "status token verifier and activation response acceptance (Licensing/StatusTokenVerifier, State/LicenceStateService, Phase 4.2 L1 remainder and L6 client part, D-566/D-569): refusal codes of an inert component nothing registers or wires; no Hasm.Api endpoint exists yet (the activation client and status endpoint slices translate); translate when an endpoint exposes them"])),
  ...Object.fromEntries([
    "accounts_not_distinct", "policy_activation_not_authorized",
  ].map((c) => [c, "cheque register / policy services (Cheques/, Phase 3.19, company 0071): no Hasm.Api endpoint exists yet (inert, policy disabled); translate when an endpoint is added; the infrastructure tripwire enforces it"])),
  ...Object.fromEntries([
    "document_already_posted", "document_plan_mismatch", "invalid_plan_input", "plan_closure_invalid", "plan_line_period_missing", "plan_not_found",
    "plan_on_epoch_position", "plan_payload_invalid",
  ].map((c) => [c, "compensation-plan engine (Costing/): no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "impact_history_inconsistent", "impact_history_too_large", "impact_history_unsupported", "invalid_classification_request", "invalid_impact_roots",
    "invalid_impact_source", "invalid_replay_input", "source_branch_changed",
  ].map((c) => [c, "cost-flow/replay engine (Costing/): no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "epoch_execution_missing",
  ].map((c) => [c, "replay epoch event posting id (slice E2b, Costing/EventPostingIdReader): no caller and no Hasm.Api endpoint exists yet (inert); translate when the executor endpoint is added"])),
  ...Object.fromEntries([
    "classification_ambiguous", "classification_unavailable", "classification_unexpected_line", "closure_hash_mismatch", "compensation_inconsistent",
    "compensation_obligation_unsupported", "compensation_reversal_unsupported", "epoch_layer_consumed", "epoch_not_a_suffix", "epoch_order_inconsistent",
    "epoch_partial_transfer_unsupported", "epoch_reversal_in_history", "epoch_scope_wrong_transaction", "epoch_storno_negative", "invalid_compensation_input",
    "invalid_impact_snapshot", "plan_not_stored", "replay_total_out_of_range", "source_fiscal_year_changed", "unposted_effect",
  ].map((c) => [c, "compensation/epoch/replay engine (Costing/, not InventoryCostingService or CostingMath): no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "backup_root_not_a_directory", "backup_root_not_absolute", "backup_root_symbolic_link",
  ].map((c) => [c, "encryption-key retirement tool (Backup/): operator tooling, not referenced by Hasm.Api"])),
  ...Object.fromEntries([
    "approval_payload_hash_mismatch", "approver_not_eligible", "dr_verifier_unavailable", "eligible_approver_exists", "emergency_account_refused", "invalid_evidence", "invalid_token",
  ].map((c) => [c, "independent-approval framework (Approvals/, Phase 4.1 S4a): filing, approval and bootstrap operations used by the administrative tool; the access routes (hardening 2, D-574) relay ONLY the claim refusals, which are translated (error.* texts), so these codes never reach a client; translate any of them when a route relays it"])),
  ...Object.fromEntries([
    "compensation_not_integrated", "epoch_event_posting_mismatch", "epoch_verification_failed", 
    "execution_retry", "executor_not_independent", "grant_does_not_match_the_execution", "grant_required", "plan_not_approved", "replan_isolation_unsupported",
  ].map((c) => [c, "compensation-plan executor (Costing/CompensationPlanExecutor, slice E3): no caller and no Hasm.Api endpoint exists yet (inert); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "dr_token_before_restore_epoch", "dr_token_duplicate_signer", "dr_token_expired", "dr_token_key_invalid", "dr_token_malformed", "dr_token_not_yet_valid",
    "dr_token_operation_not_allowed", "dr_token_replayed", "dr_token_signature_invalid", "dr_token_threshold_not_met", "dr_token_unknown_key", "dr_token_verification_error",
    "dr_token_window_invalid", "dr_token_wrong_installation", "dr_token_wrong_operation", "dr_token_wrong_restore_epoch", "dr_token_wrong_target",
  ].map((c) => [c, "DR token verifier (Approvals/DrTokenVerifier, Phase 4.1 S7, owner decision P9): verdict codes of an inert verifier nothing registers or wires; no Hasm.Api endpoint exists yet; translate when the restore procedure is wired"])),
  ...Object.fromEntries([
    "license_downgraded", "license_expectation_invalid", "license_key_invalid", "license_key_revoked", "license_malformed", "license_not_yet_valid", "license_signature_invalid",
    "license_unknown_key", "license_verification_error", "license_window_invalid",
    "license_wrong_activation", "license_wrong_deployment", "license_wrong_edition", "license_wrong_installation", "license_wrong_key_binding", "license_wrong_product",
  ].map((c) => [c, "entitlement verifier (Licensing/EntitlementVerifier, Phase 4.2): verdict codes of an inert verifier nothing registers or wires; no Hasm.Api endpoint exists yet; translate when licensing is wired"])),
  ...Object.fromEntries([
    "challenge_invalid", "proof_invalid", 
    
    
  ].map((c) => [c, "installation identity and key store (Licensing/Identity, Phase 4.2): refusal causes of an inert component nothing registers or wires; no Hasm.Api endpoint exists yet; translate when licensing is wired"])),
  ...Object.fromEntries([
    "column_type_unsupported", "cutover_not_period_start", "cutover_period_unknown", "date_invalid", "text_invalid_character", "text_too_long", "whitespace_ambiguous",
  ].map((c) => [c, "data-migration engine (DataMigration/, Phase 3.27 M1, D-578): inert, no Hasm.Api endpoint and no caller exists yet; translate when the migration endpoint is added"])),
  ...Object.fromEntries([
    "branch_limit_reached", "challenge_invalid", "company_limit_reached", "license_downgraded", "license_expectation_invalid", "license_key_invalid", "license_key_revoked", "license_malformed", "license_not_yet_valid", "license_operation_unknown", "license_read_only", "license_signature_invalid", "license_unknown_key", "license_verification_error", "license_window_invalid", "license_wrong_activation", "license_wrong_deployment", "license_wrong_edition", "license_wrong_installation", "license_wrong_key_binding", "license_wrong_product", "module_not_licensed", "proof_invalid", "trial_limit_reached", "user_limit_reached", "warehouse_limit_reached",
  ].map((c) => [c, "licence verification and state service (Licensing/, Phase 4.2 L4a, D-577): inert, no Hasm.Api endpoint exists yet (the status endpoint slice translates); translate when an endpoint is added"])),
  unchanged: "not a refusal: the Ok-status 'nothing changed' signal, answered as 200 by the endpoints (ConfigStatus.Ok)",
  ...Object.fromEntries([
    "destination_protection_missing", "destination_retired", "epoch_chain_broken", "epoch_gap", "epoch_mac_invalid", "epoch_unbound", "keys_unavailable", "protection_unverified", "remaining_copies_insufficient", "restore_prefix_unprovable", "restore_set_not_a_prefix",
  ].map((c) => [c, "backup destination-protection and audit-epoch cutover engines (Backup/DestinationProtection.cs, Backup/Cutover/AuditEpochs.cs, Phase CP-9a, code only): refusal tokens of inert engines with no Hasm.Api endpoint and no caller; translate AR and EN when the backup endpoint slice is added"])),
  ...Object.fromEntries([
    "allowlist_downgraded", "allowlist_invalid", "allowlist_key_not_compromised", "allowlist_malformed", "allowlist_signature_invalid", "allowlist_signer_untrusted", "allowlist_unknown_signer", "allowlist_verification_error", "allowlist_wrong_key",
  ].map((c) => [c, "verdict code of the inert HSAL1 signed compromised-key allow-list verifier (Licensing/SignedAllowList, T-LIC-001, D-636): no DI, endpoint or caller exists (D-569 activation blocker); wiring requires translating it first"])),
  ...Object.fromEntries([
    "evidence_seal_mismatch", "period_final_closed", "reopen_already_requested", "reopen_not_enabled", "request_expired", "request_not_approved", "request_not_cancellable", "request_not_found", "session_not_closed", "reason_invalid",
  ].map((c) => [c, "refusal codes of the bank-reconciliation reopen workflow (BankReconciliation/ReconciliationReopenWorkflow, LW-M3): inert, default disabled (reopen_not_enabled), no Hasm.Api endpoint and no caller (tripwire); translate AR and EN when an endpoint is added"])),
  ...Object.fromEntries([
    "backup_root_invalid", "key_id_invalid", "key_not_retirable", "no_backup_root", "operation_not_wired", "report_incomplete", "report_roots_mismatch", "report_stale",
  ].map((c) => [c, "refusal codes of the key-retire and restore-execute approval gates (Approvals/KeyRetireAndRestoreApprovals, Security/EncryptionKeyRetirement) and, for operation_not_wired, also of Approvals/ApprovalService and the Hasm.Admin command line: operator-tool paths, the gates have no Hasm.Api endpoint (tripwire) and ApprovalService reaches clients only through the translated claim refusals, never serialised to a client"])),
};


/**
 * SUPERSET SCAN (review 2). The pattern scan above is the discovery check; it kept missing literal forms, so this one is deliberately broader: EVERY
 * snake_case string literal in Hasm.Infrastructure (outside SKIP_DIRS and lines of SQL, interpolation, logging, parameters and constants) must have
 * (a) AR and EN text under `error.*`/`field.*`, or (b) a label text in both languages under some key ending in `.<code>` (a code that a screen renders as
 * a data label, for example a report line or a closing check), or (c) an entry below with the reason it is never shown as a refusal. Nothing is skipped
 * silently: a new literal fails until one of the three holds. SKIP_DIRS hold schema, audit, encryption-at-rest, identity/MFA, backup, installer-preflight (operator CLI with its own AR/EN text, D-329) and update-package-verifier (Phase 4.4 `Hasm.Admin update-verify`: stable CLI-only refusal codes, no Hasm.Api endpoint; the API tripwire enforces it) internals whose
 * failures are operator-side.
 */
const NOT_A_CLIENT_CODE: Record<string, string> = {
  // M1 2026-12-18 (PR 827): literals of the integrated batches.
  ...Object.fromEntries([
    "advance_for_goods", "audited_attribute", "check_violation", "decision_note_1_500", "decision_shape_check", "duplicate_id", "foreign_cash_bank", "foreign_key", "link_only_for_confirmed_or_superseded", "posting_rate_link_unique", "receivable_payable", "status_in_1_to_4", "stored_approved", "stored_vs_facts",
  ].map((c) => [c, "literal of the inert FX rate-source and monetary-classification engine (Ledger/FxRates/, INTERNAL_AREAS; company 0081 inert): database check names, classification facts and rule identifiers, no Hasm.Api reference; translate when an endpoint is added"])),
  ...Object.fromEntries([
    "alert_secret_file_not_configured", "disk_free_critical", "disk_free_low", "disk_free_unreadable", "licence_posting_blocked", "licence_read_only", "licence_status_unavailable", "replica_copy_missing", "replica_copy_stale", "replica_primary_newest_missing", "replica_unreachable", "snapshot_invalid", "snapshot_missing", "snapshot_too_large", "trial_transactions",
  ].map((c) => [c, "operational alert codes of the host-side alert evaluator and dispatch composition (Alerts/, INTERNAL_AREAS): written to the operator alert channel and logs, never an API response"])),
  ...Object.fromEntries([
    "before_start", "conflicts_with_clear", "recurring_awaiting_approval", "recurring_cycle_failed", "recurring_retry_exhausted", "recurring_run_not_failed", "recurring_stale_claim_expired",
  ].map((c) => [c, "literal of the inert recurring template validator, requeue and alert builder (Recurring/Template/, RecurringRunRequeue, Recurring/Alerts/; scheduler switch OFF): no Hasm.Api reference; translate when an endpoint is added"])),
  ...Object.fromEntries([
    "preview_dictionary_too_large", "preview_input_invalid", "preview_layout_failed", "preview_mark_no_room", "preview_mark_too_wide", "preview_mark_unsafe", "preview_options_invalid", "preview_page_count_invalid", "preview_roll_too_long", "preview_template_invalid", "preview_write_failed",
  ].map((c) => [c, "literal of the inert print preview renderer (PrintTemplates/Preview/, INTERNAL_AREAS): no Hasm.Api reference; translate when the preview route is added"])),
  ...Object.fromEntries([
    "quantity_exceeds_received", "receipt_line_not_valued", "return_kind_not_enabled", "return_recorded_kind_not_enabled", "value_differs_from_receipt_valuation",
  ].map((c) => [c, "literal of the inert supplier-invoice clearing engine (Purchasing/SupplierInvoiceClearing*, company 0076 inert): no Hasm.Api reference; translate when an endpoint is added"])),
  ...Object.fromEntries([
    "design_version_invalid",
  ].map((c) => [c, "literal of the inert portable report-design service (Reporting/Designer/MasterReportPortableService, INTERNAL_AREAS; the designer store answers 501): no Hasm.Api reference"])),
  ...Object.fromEntries([
    "cheque_direction", "cheque_state", "int_list",
  ].map((c) => [c, "report parameter TYPE identifiers (Reporting/ChequeAndAggregationReportDefinitions, ReceivablesReportDefinitions): the kind of a report parameter (its labels are the bilingual texts next to it), not a refusal code"])),
  ...Object.fromEntries([
    "occurred_on",
  ].map((c) => [c, "print dictionary FIELD name of the cheque print source (PrintTemplates/CommercialSources/ChequePrintSource): a template placeholder key, not a refusal code"])),
  // Q-L38: literals of already-internal areas (see INTERNAL_SERVICE_CODES).
  ...Object.fromEntries([
    "analysis_files_mismatch", "analysis_not_passed", "evidence_file_not_analysed", "evidence_manifest_tampered", "evidence_original_missing", "history_on_or_after_cutover", "original_not_encrypted", "original_not_stored", "original_store_mismatch", "source_identity_conflict", "source_system", "stock_item_facts_missing", "stock_layers", "stock_tracked_item_not_supported_v1", "stock_unit_not_base_unit", "stock_valuation_undecided", "tax_detail",
  ].map((c) => [c, "literal inside the internal DataMigration/Apply/ area (not a client refusal code: operator or engine internals, no Hasm.Api reference); translate when an endpoint is added"])),
  ...Object.fromEntries([
    "revaluation_input_invalid",
  ].map((c) => [c, "literal inside the internal Costing/ area (not a client refusal code: operator or engine internals, no Hasm.Api reference); translate when an endpoint is added"])),
  // LW-M14 integration (review H-1): report notice codes and parameter-kind tokens carry their own Arabic and English text inside the report document/definition, and document type identifiers are data values
  ...Object.fromEntries(["facts_only", "item_group_live", "matches_not_listed", "partial_scope"].map((c) => [c, "report notice code of the LW-M14 report documents: the notice carries its own Arabic and English text inside the document (ReportNotice), a data value shown inside the report, not a refusal"])),
  ...Object.fromEntries(["bank_account", "item_group"].map((c) => [c, "parameter-kind token of an LW-M14 report definition (ReportParameter): the parameter's Arabic and English labels are carried by the definition itself, not an error code"])),
  ...Object.fromEntries(["book_quantity", "counted_quantity"].map((c) => [c, "field key of the stocktake print source and of the standard print templates (LW-M14): a data field name whose Arabic and English headings are carried by the template column, not an error code"])),
  ...Object.fromEntries(["purchase_order", "purchase_return", "sales_invoice", "sales_return", "supplier_invoice"].map((c) => [c, "commercial document type identifier (data value): printed through the bilingual labels of CommercialDocumentPrintSource and the document-type catalogues, never an error code"])),
  ...Object.fromEntries(["c_0eaee2af", "c_2da65358", "c_639a3d1d", "c_9ca283f4", "c_d186c153"].map((c) => [c, "obfuscated SQL column identifier of the inert Inventory/Reservations/SqlReservationResolutionStore (generated-name constants, no client code, never an error code); file-bound by the test 'the SQL column identifiers exist only in SqlReservationResolutionStore'"])),
  alert_dispatch_worker_stopped: "InvalidOperationException message of Alerts/AlertDispatchWorker.StartAsync after StopAsync (review L-3 of LW-M12): host composition only, never an API response",
  alert_dispatch_options_invalid: "construction-time argument check of Alerts/AlertDispatchWorker (LW-M11): an ArgumentException message for the host composition, never an API response; the worker is not wired to any Hasm.Api endpoint",
  company_list_failed: "component-health note text of Diagnostics/SupportBundleDataSource (LW-M11): recorded inside the support bundle by the operator tool Hasm.Admin, never an API response",
  snapshot_failed: "component-health note text of Diagnostics/SupportBundleDataSource (LW-M11): recorded inside the support bundle by the operator tool Hasm.Admin, never an API response",
  skipped_beyond_window: "status value of a recurring preview cycle (Recurring/Api/RecurringApiModel): a data value shown as a cycle state, not a refusal",
  journal_unreadable: "step-failure reason of Installer/Execution/InstallExecutor (LW-M11): recorded in the install journal and shown by operator tooling, never an API response",
  companies_over_limit: "licence status notice code of Licensing/Gate/LicenceStatusProjection (Phase 4.2 L4b/L4c): a value in the projected status view, not an error, and not thrown; the type is not referenced by Hasm.Api (tripwire), never an API error code until wired, and wiring it requires translating the code",
  seats_over_limit: "licence status notice code of Licensing/Gate/LicenceStatusProjection (Phase 4.2 L4b/L4c): a value in the projected status view, not an error, and not thrown; the type is not referenced by Hasm.Api (tripwire), never an API error code until wired, and wiring it requires translating the code",
  trial_evidence_inconsistent: "licence status notice code of Licensing/Gate/LicenceStatusProjection (Phase 4.2 L4b/L4c): a value in the projected status view, not an error, and not thrown; the type is not referenced by Hasm.Api (tripwire), never an API error code until wired, and wiring it requires translating the code",
  not_enforced: "decision code of Licensing/Gate/CountedActionGate (Phase 4.2 L4b/L4c): returned in CountedActionDecision, not thrown; the type is not referenced by Hasm.Api (tripwire), never an API error code until wired, and wiring it requires translating the code",
  ...Object.fromEntries([
    "previous_period", "previous_year",
  ].map((c) => [c, "values of the `comparison` filter of the report designer producers (Reporting/Designer/ReportProducers: `previous_period` and `previous_year` select a ComparisonMode); request-parameter literals, never returned as an error code (LW-M6 integration review M-2)"])),
  credit_limit_exceeded: "refusal code of Receivables/ReceivableCreditLimitCheck (Phase 3.17 R4, Refuse mode only; default warn-only): thrown as CreditLimitExceededException by a check that is not wired to any approval path; the type is not referenced by Hasm.Api (tripwire), never an API error code until wired, and wiring it requires translating the code",
  ...Object.fromEntries([
    "attribute_not_allowed", "attribute_value_invalid", "attrs_not_object", "body_empty", "body_not_json", "body_not_object", "body_too_large", "claim_expired", "depth_exceeded", "duplicate_key", "each_too_deep", "factory_exception", "factory_invalid_outcome", "limits_invalid", "list_not_allowed", "list_value_missing", "nested_each_not_supported", "node_not_object", "node_type_missing", "node_type_unknown", "nodes_missing", "nodes_not_array", "output_too_large", "placeholder_malformed", "placeholder_not_allowed", "placeholder_value_missing", "recurring_factory_not_registered", "render_input_invalid", "reversal_scan_failed", "review_refused", "sealed_body_integrity_failed", "source_retention_failed", "source_retention_mismatch", "statement_hash_mismatch", "statement_number_not_evidenced", "statement_unparsable", "tag_not_allowed", "text_missing", "text_unprocessable", "too_many_nodes", "too_many_repeat_items", "transition_not_allowed", "version_unsupported", "void_tag_has_children",
  ].map((c) => [c, "refusal or outcome code of the LW-M3 service layer (BankReconciliation/ReconciliationSessionManager and Rules, PrintTemplates/PrintTemplateLifecycle and PrintTemplateRendering, Recurring/RecurringRunEngine and RecurringRunLedgerStore): inert, not wired, none of these types is referenced by Hasm.Api (tripwire), so never an API error code until an activation slice wires them, and wiring one requires translating its codes"])),
  ...Object.fromEntries([
    "alert_channel_options_invalid", "alert_subscriber_limit",
  ].map((c) => [c, "construction/subscription refusal of the in-process alert channel (Alerts/AlertChannel, Phase 4.6 S6, LW-47): inert component, not registered in DI and not referenced by Hasm.Api (tripwire); internal programming errors, never an API error code; translate if an operator screen ever shows them"])),
  ...Object.fromEntries([
    "secret_file_link_refused", "secret_file_malformed", "secret_file_missing", "secret_file_permissions", "secret_file_too_large", "secret_file_unreadable", "secret_path_invalid",
  ].map((c) => [c, "refusal code of the SMTP credential file reader (Alerts/SmtpAlertSender FileSecretSource, Phase 4.6 S6, LW-47): returned in the inert SMTP sender's result for the operator log only; not referenced by Hasm.Api (tripwire), never an API error code; the runbook (docs/RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md) explains them"])),
  ...Object.fromEntries([
    "smtp_alert_code_invalid", "smtp_attempts_invalid", "smtp_backoff_invalid", "smtp_below_minimum_severity", "smtp_credentials_invalid", "smtp_credentials_missing", "smtp_credentials_unavailable", "smtp_disabled", "smtp_failed_after_retries", "smtp_failed_permanent", "smtp_from_invalid", "smtp_host_invalid", "smtp_implicit_tls_unsupported", "smtp_mail_build_failed", "smtp_permanent", "smtp_plaintext_in_use", "smtp_plaintext_requires_alert_channel", "smtp_plaintext_setting_conflict", "smtp_port_invalid", "smtp_rate_invalid", "smtp_rate_limited", "smtp_recipients_invalid", "smtp_secret_names_invalid", "smtp_sent", "smtp_subject_invalid", "smtp_subject_prefix_invalid", "smtp_timeout_invalid", "smtp_tls_required", "smtp_transient",
  ].map((c) => [c, "configuration-validation, result or alert code of the SMTP alert sender (Alerts/SmtpAlertSender, Phase 4.6 S6, LW-47): inert (no DI, endpoint or scheduler uses it; wiring is planned with 4.5), not referenced by Hasm.Api (tripwire); codes reach only the operator log and alert channel, never an API error code; the runbook explains them; translate if an operator screen ever shows them"])),
  ...Object.fromEntries([
    "open_item_inconsistent",
  ].map((c) => [c, "INTERNAL code of the SQL open-item reader (Receivables/OpenItemReader.PageOpenAsync, V-19): carried only by OpenItemException, which the receivables read endpoints map to the translated 409 invariant_violation; it is never serialised to a client"])),
  ...Object.fromEntries([
    "allocation_not_posted", "allocation_posting_invalid_request", "allocation_posting_mapping_unavailable", "allocation_posting_not_enabled", "allocation_posting_unbalanced",
  ].map((c) => [c, "refusal codes of the allocation posting coordinator (Receivables/Posting/AllocationPostingCoordinator, returned in AllocationPostingResult): inert, the gate is closed by default, no Hasm.Api endpoint or route references it (tripwire) and nothing registers it; wiring it requires translating AR and EN first"])),
  ...Object.fromEntries([
    "as_of_in_future", "as_of_required", "body_required", "closing_rate_already_confirmed", "estimate_note_not_allowed", "estimate_note_required", "estimate_note_too_long", "estimated_rate_not_confirmable", "evidence_too_long", "independent_confirmation_required", "rate_already_confirmed", "rate_kind_invalid", "rate_kind_not_closing", "rate_kind_not_confirmable", "rate_not_confirmed", "rate_not_found", "source_reference_too_long", "source_required", "spot_rate_confirmation_not_supported",
  ].map((c) => [c, "refusal codes of the closing-rate confirmation service (Ledger/FxRates/ClosingRateConfirmation, PHASE-3.18 slice c): inert, in-memory port only (the production store needs a Class B company migration), no Hasm.Api endpoint and no caller (tripwire); translate AR and EN when an endpoint is added"])),
  ...Object.fromEntries([
    "fx_settlement_exceeds_remaining", "fx_settlement_invalid_amount", "fx_settlement_invalid_item", "fx_settlement_invalid_rate",
  ].map((c) => [c, "refusal codes of the realized-FX settlement planner (Ledger/FxSettlement/RealizedFxSettlementPlanner): a pure inert planner with no caller and no Hasm.Api endpoint (tripwire); translate AR and EN when posting is wired"])),
  ...Object.fromEntries([
    "hyperinflationary_currency_not_supported",
  ].map((c) => [c, "block reason of the FX presentation translation (Ledger/Fx/FxContract, FxPresentationBlockedException): inert contract behind the default-OFF revaluation gate, no Hasm.Api endpoint; translate AR and EN when the FX report/revaluation endpoint is added"])),
  ...Object.fromEntries([
    "final_closed_period", "reopen_refused", "reopen_integrity_refused", "seal_mismatch",
  ].map((c) => [c, "audit-event names and details written by the bank-reconciliation reopen workflow (BankReconciliation/ReconciliationReopenWorkflow only: reopen_integrity_refused and seal_mismatch are audit strings never returned; final_closed_period and reopen_refused are audit strings and, where also a refusal, belong to that inert workflow). The workflow (BankReconciliation/ReconciliationReopenWorkflow, LW-M3): inert, default disabled (reopen_not_enabled), no Hasm.Api endpoint and no caller (tripwire); translate AR and EN when an endpoint is added"])),
  ...Object.fromEntries([
    "dr_registry_duplicate_key", "dr_registry_epoch_in_future", "dr_registry_installation_invalid", "dr_registry_key_invalid", "dr_registry_malformed", "dr_registry_ok", "dr_registry_too_few_keys", "dr_store_unavailable",
  ].map((c) => [c, "registry and store verdict codes of the DR token verifier (Approvals/DrTokenVerifier, Phase 4.1 S7): verdicts of an inert verifier nothing registers or wires, no Hasm.Api endpoint; translate when the restore procedure is wired"])),
  ...Object.fromEntries([
    "allowlist_downgraded", "allowlist_invalid", "allowlist_key_not_compromised", "allowlist_malformed", "allowlist_signature_invalid", "allowlist_signer_untrusted", "allowlist_unknown_signer", "allowlist_valid", "allowlist_verification_error", "allowlist_wrong_key",
  ].map((c) => [c, "verdict code of the inert HSAL1 signed compromised-key allow-list verifier (Licensing/SignedAllowList, T-LIC-001, D-636): no DI, endpoint or caller exists (D-569 activation blocker); wiring requires translating it first"])),
  ...Object.fromEntries([
    "already_active", "authorization_invalid", "dr_reset_done", "dr_token_required", "emergency_changed", "emergency_is_administrator", "emergency_row_not_authentic", "minutes_invalid", "no_emergency_account", "not_active", "not_disabled", "reason_invalid", "rotation_required", "state_transition_refused", "target_is_emergency", "target_mfa_not_resettable",
  ].map((c) => [c, "internal code of the emergency-account and DR-reset services (Approvals/EmergencyAccount, Approvals/DrReset, T-IDN-002/003): operator CLI only, no Hasm.Api endpoint; dr_verifier_unavailable gating; translate if an endpoint is added"])),
  ...Object.fromEntries([
    "activation_response_mismatch",
  ].map((c) => [c, "REFUSAL code of the inert activation response acceptance (Licensing/State/LicenceStateService.AcceptActivationResponse, Phase 4.2 L6 client part): returned as a result value (new(false, code)), not thrown by a service, so the thrown-code list does not hold it; no Hasm.Api endpoint exists yet and the activation client slice must translate it before exposing it (status_token_* and license_* refusals sit in INTERNAL_SERVICE_CODES)"])),
  ...Object.fromEntries([
    "activation_response_accepted", "status_token_imported", "status_token_valid",
  ].map((c) => [c, "success verdict of the inert status token verifier and activation response acceptance (Phase 4.2 L1 remainder / L6 client part): outcome code, never a refusal shown to a client"])),
  ...Object.fromEntries(["bundle_decrypt_failed", "bundle_destination_invalid", "bundle_entry_name_invalid", "bundle_log_dir_invalid", "bundle_malformed", "bundle_passphrase_too_short", "bundle_passphrase_weak", "bundle_write_failed"]
    .map((c) => [c, "Phase 4.6 S5 support bundle (Hasm.Infrastructure/Diagnostics/SupportBundle): stable code printed by the Hasm.Admin command line only; no Hasm.Api endpoint yet"])),
  ...Object.fromEntries(["before_issue_date", "duplicate_cheque", "nothing_open", "customer_reference_invalid", "representative_invalid"].map((c) => [c, "refusal literals of the inert cheque register, allocation and sales document services (Cheques/, Receivables/, Sales/SalesDocumentService; Phase 3.16, 3.17, 3.19): no Hasm.Api endpoint reaches them yet; translate when an endpoint is added; the infrastructure tripwire enforces it"])),
  ...Object.fromEntries([
    "epoch_differs_from_the_signed_epoch", "execution_refused_by_database",
  ].map((c) => [c, "compensation-plan executor (Costing/CompensationPlanExecutor, slice E3): internal verdict or detail literal of an inert component with no Hasm.Api endpoint; translate when an endpoint is added"])),
  ...Object.fromEntries([
    "dr_token_accepted",
  ].map((c) => [c, "DR token verifier (Approvals/DrTokenVerifier, Phase 4.1 S7): the success verdict of an inert verifier nothing wires; not a refusal"])),
  ...Object.fromEntries([
    "license_valid", "license_subscription_read_only", "license_version_not_entitled",
  ].map((c) => [c, "entitlement verifier (Licensing/EntitlementVerifier, Phase 4.2): evaluation verdict of an inert verifier nothing wires; translate when licensing is wired"])),
  ...Object.fromEntries([
    "proof_message_invalid", "key_store_corrupt", "key_store_invalid_purpose", "key_store_no_wrap_source", "key_store_permissions", "key_store_unavailable",
    "key_store_unsupported_platform", "key_store_weak_wrap_source", "key_store_wrap_source_unavailable", "state_lock_permissions", "state_lock_timeout", "state_lock_unavailable",
  ].map((c) => [c, "installation identity and key store (Licensing/Identity, Phase 4.2): refusal causes of an inert component nothing registers or wires; translate when licensing is wired"])),
  ...Object.fromEntries([
    "approver_is_target", "confirmed_hash_mismatch", "cooling_off_exceeds_expiry", "evidence_required", "first_grant_not_available",
    "invalid_executor", "invalid_payload", "mfa_not_fresh", "not_open", "not_pending", "operation_not_wired", "unknown_operation",
  ].map((c) => [c, "independent-approval framework (Approvals/, Phase 4.1 S4a): refusal codes of the filing, approval and bootstrap operations used by the administrative tool and the tests; the access routes relay only the claim refusals, which are translated; translate any of these when a route relays it"])),
  ...Object.fromEntries([
    "account_code", "actor_invalid", "amount_base", "amount_fc", "amount_not_positive", "amount_precision_exceeds_currency", "amount_scale_exceeded", "apply_not_authorized", "base_currency_amount_mismatch", "branch_code", "control_account_code", "control_balance_mismatch", "control_kind_mismatch", "cutover_period_not_open", "document_date", "document_on_or_after_cutover", "document_ref", "due_before_document", "due_date", "duplicate_balance_key", "duplicate_source_ref", "duty_profile_changed", "duty_profile_invalid", "duty_profile_needs_more_users", "duty_profile_unknown", "duty_separation_fallback_not_approved", "duty_separation_violation", "evidence_changed_since_approval", "evidence_digest_missing", "extra_cell", "invalid_transition", "inventory_account_code", "inventory_control_foreign_currency", "item_code", "layer_date", "layer_on_or_after_cutover", "missing_column", "multi_currency_not_entitled", "not_stage_preparer", "opening_already_applied", "opening_data_immutable", "opening_payables", "opening_receivables", "opening_stock", "opening_trial_balance", "party_code", "plan_changed_since_approval", "plan_hash_missing", "post_apply_reconciliation_failed", "profile_change_during_migration", "profile_change_self_approval", "profile_unchanged", "quantity_invalid", "quantity_not_positive", "quantity_scale_exceeded", "reconciliation_failed", "recovery_not_rehearsed", "side_invalid", "source_ref", "stage_not_editable", "subledger_account_not_control", "template_unknown", "template_version_unsupported", "trial_balance_not_balanced", "unit_code", "unknown_column", "value_base", "value_required", "warehouse_code", "xlsx_cell_not_text", "xlsx_hidden_worksheet", "xlsx_multiple_worksheets",
  ].map((c) => [c, "data-migration engine (DataMigration/, Phase 3.27 M1, D-578): column names, template ids and stage-machine refusal tokens of an inert engine with no Hasm.Api endpoint; translate the refusals when the endpoint is added"])),
  ...Object.fromEntries([
    "commercial_issue_counter_not_reviewed", "control_account_unmapped", "control_balance_abnormal_sign", "control_kind_conflict", "control_mapping_ambiguous", "control_mapping_missing", "control_reference_inactive_only",
    "customer_control_account_missing", "customer_role_inactive", "customer_role_missing", "party_control_account_mismatch", "subledger_bound_not_migratable_v1",
    "supplier_control_account_missing", "supplier_role_inactive", "supplier_role_missing",
  ].map((c) => [c, "data-migration control-account analysis (DataMigration/Analysis, Phase 3.27 M2b, code only): findings of an inert read-only analysis with no Hasm.Api endpoint and no caller; translate AR and EN when the analysis endpoint slice is added"])),
  ...Object.fromEntries([
    "already_counted", "backup_not_own", "backup_own", "backup_provenance_invalid", "business_transaction", "cancellation_no_refund", "cash_transfer_reversal", "cash_voucher_reversal", "commercial_document", "commercial_reversal", "correction_of_counted_event", "correction_target_not_counted_counts", "correction_without_target_counts", "genuine_opening_data", "journal_manual", "journal_reversal", "key_store_corrupt", "key_store_invalid_purpose", "key_store_no_wrap_source", "key_store_permissions", "key_store_unavailable", "key_store_unsupported_platform", "key_store_weak_wrap_source", "key_store_wrap_source_unavailable", "license_absent", "license_high_water_unpersisted", "license_imported", "license_state_conflict", "license_state_invalid", "license_state_unavailable", "license_subscription_read_only", "license_unlicensed_over_limit", "license_valid", "license_version_not_entitled", "master_data_import", "opening_balance", "opening_data_outside_bounds_counts", "proof_message_invalid", "state_lock_permissions", "state_lock_timeout", "state_lock_unavailable", "stock_reversal", "system_entry", "system_generated", "trial_counter_inconsistent", "trial_event_invalid", "trial_event_key_not_server_derived", "trial_event_nature_mismatch", "unknown_nature_counts",
  ].map((c) => [c, "licence state service (Licensing/, Phase 4.2 L4a, D-577): state tokens, Trial event natures, key-store causes and lock causes of an inert service with no Hasm.Api endpoint; the status endpoint slice translates what it returns"])),
  ...Object.fromEntries([
    "backup_not_verified",
  ].map((c) => [c, "shared token of the inert data-migration engine (DataMigration/) and licence enforcement (Licensing/): no Hasm.Api endpoint exists yet; translate when an endpoint is added"])),
  ...Object.fromEntries([
    "login_invalid", "not_exactly_one_administrator", "operator_is_target", "operator_mfa_invalid", "operator_mfa_throttled", "operator_mfa_unavailable", "operator_not_enrolled_administrator",
    "target_already_administrator", "target_changed", "target_mfa_state_not_none", "target_not_active", "target_not_found",
  ].map((c) => [c, "second-administrator bootstrap and named-operator proof (Approvals/, owner decision OQ-9 option A): refusal causes of the OFFLINE administrative tool only (audited as event 1353 and printed to the operator); no Hasm.Api endpoint exists and none may be added"])),
  ...Object.fromEntries([
    "alternate_units", "base_unit_code", "group_code", "has_expiry", "is_lot", "is_serial", "parent_code", "purchase_unit_code", "sales_unit_code",
    "will_be_created", "will_create", "exists_identical",
  ].map((c) => [c, "import adapter column / dry-run preview identifier (data of the preview, not a refusal)"])),
  ...Object.fromEntries([
    "scanner_error", "scanner_not_configured", "scanner_timeout", "scanner_unreachable",
  ].map((c) => [c, "malware-scanner reason token (AttachmentGuard, AttachmentService.Guard), written only into the quarantine audit detail, never returned by an endpoint"])),
  ...Object.fromEntries([
    "commercial_issue_counter",
  ].map((c) => [c, "reason token of the issue-counter override, written only into the stock posting audit detail (S4d3-5e), never returned by an endpoint"])),
  ...Object.fromEntries([
    "company_total_equals_entries", "entry_equals_consumptions", "fifo_layers_equal_position", "last_average_equals_last_stocked_entry",
    "layer_consumption_equals_outflow", "no_negative_balances", "position_equals_entries", "position_equals_last_entry", "transfer_value_conserved",
    "tracking_equals_position", "untracked_item_with_tracking_balance",
  ].map((c) => [c, "cost-position invariant names of the costing self-check (diagnostics, never returned by an endpoint)"])),
  ...Object.fromEntries([
    "inventory_valuation", "multi_currency", "opening_balances", "posted_business_transactions", "inventory_valuation_differences", "pending_accounting_postings",
    "pending_adjustments", "year_end_closing", "general_ledger_postings", "commercial_accounting_pending",
  ].map((c) => [c, "policy-lock / probe domain identifiers (internal evaluation, shown through their own domain labels)"])),
  ...Object.fromEntries([
    "stock_adjustment_reversal", "stock_document", "stock_document_reversal", "counter_account", "inventory_account",
  ].map((c) => [c, "source-type / account-role identifiers used inside codes and audit details, not codes"])),
  ...Object.fromEntries([
    "total_unclassified_assets", "total_unclassified_equity", "total_unclassified_expenses", "total_unclassified_liabilities", "total_unclassified_revenue",
    "incomplete_classification", "missing_in_trial_balance",
  ].map((c) => [c, "financial-statement notice / reconciliation identifiers (the notice text is built by the report itself)"])),
  ...Object.fromEntries([
    "decryption_failed", "file_missing", "hash_mismatch", "row_changed", "authentication_failed",
  ].map((c) => [c, "audit-only failure reasons (attachment integrity / re-wrap / cash-number decryption); the client receives integrity_failure or a generic refusal"])),
  ...Object.fromEntries([
    "cash_account_binding_frozen", "cash_account_gl_currency", "cash_account_gl_not_asset", "cash_account_gl_not_found", "cash_account_gl_not_postable",
    "cash_base_currency_not_selected",
  ].map((c) => [c, "database trigger message texts, mapped by CashAccountService to other codes before leaving the service"])),
  ...Object.fromEntries(["before_registry", "after_registry"].map((c) => [c, "failure-injection points of the cross-database protocol tests"])),
  ...Object.fromEntries([
    "already_carried_forward_reverse_first", "already_closed_reverse_first", "create_the_next_fiscal_year_first", "final_closed_reopen_through_approval",
    "first_period_final_closed", "no_balance_sheet_balances", "no_profit_and_loss_activity", "post_the_year_end_closing_first", "profit_loss_account_not_configured",
  ].map((c) => [c, "fiscal-closing check detail: the screen prints the detail as returned (FOLLOW-UP: translate details on FiscalClosing.tsx)"])),
  supplier_document_date_invalid: "purchase-document service (Purchasing/PurchaseDocumentService): no Hasm.Api endpoint exists yet; the tripwire enforces it",
  supplier_document_number_invalid: "purchase-document service (Purchasing/PurchaseDocumentService): no Hasm.Api endpoint exists yet; the tripwire enforces it",
  no_applicable_rule: "pricing trace entry (explanation data, not a refusal)",
  ...Object.fromEntries([
    "approval_fingerprint_mismatch", "plan_exists_for_document", "plan_not_open", "plan_not_proposed", "classification_history_too_large",
    "classification_inconsistent", "classification_query_budget_unavailable", "open_decision", "impact_query_budget_unavailable",
  ].map((c) => [c, "compensation/classification/cost-flow engine (Costing/): not referenced by Hasm.Api; the infrastructure tripwire enforces it"])),
  ...Object.fromEntries([
    "already_infected", "no_quota", "no_storage", "release_request_pending",
  ].map((c) => [c, "attachment rescan and quota outcome notes (Attachments/AttachmentService.ScanWorkflow, Guard): outcome or held-file notes stored as results or audit text, not thrown refusals; no Hasm.Api endpoint exposes the rescan or quota workflow yet (its refusal codes are translated)"])),
};

const NOT_CLIENT_FUNCTION_HASH = /^f_[0-9a-f]{8}$/;      // approved database-function replacement ids (migration safety), not codes

/** Accepted generic fallbacks, with the reason. Nothing here is hidden: each is reported in the PR description. */
const GENERIC_FALLBACK: Record<string, string> = {
  unauthenticated: "401 is mapped to error.session_expired by status (a specific text would hide the sign-in prompt)",
  missing_request_header: "CSRF header is always sent by the shared api-client; not user-reachable",
};

const catalogKeys = { ar: Object.keys(catalog.ar), en: Object.keys(catalog.en) };
const translated = (code: string, lang: "ar" | "en") => {
  const pattern = new RegExp(`(^|\\.)(error|field)(\\.[a-z_]+)*\\.${code}$`);
  return catalogKeys[lang].some((key) => pattern.test(key));
};

describe("server error codes are translated in Arabic and English", () => {
  const codes = serverCodes();

  it("discovers the codes the API layer can return", () => {
    expect(codes.length).toBeGreaterThan(25);
    expect(codes).toContain("revision_conflict");
  });

  it("covers every code, or lists it as an accepted generic fallback", () => {
    const missing = codes.filter((c) => !(translated(c, "ar") && translated(c, "en")) && !(c in GENERIC_FALLBACK));
    expect(missing).toEqual([]);
  });

  it("keeps the accepted list free of stale entries", () => {
    expect(Object.keys(GENERIC_FALLBACK).filter((c) => !codes.includes(c) || (translated(c, "ar") && translated(c, "en")))).toEqual([]);
  });

  it("has no code translated in one language only", () => {
    expect(codes.filter((c) => translated(c, "ar") !== translated(c, "en"))).toEqual([]);
  });

  it.each(["ar", "en"] as const)("falls back to a translated, status-based message for an unknown code (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    const text = (status: number) => errorText(t, new ApiError(status, "totally_unknown_code", {}));
    expect(text(403)).toBe(catalog[lang]["error.forbidden"]);
    expect(text(401)).toBe(catalog[lang]["error.session_expired"]);
    expect(text(503)).toBe(catalog[lang]["error.company_unavailable"]);
    expect(text(500)).toBe(catalog[lang]["error.generic"]);
    expect(errorText(t, new Error("boom"))).toBe(catalog[lang]["error.network"]);
    for (const s of [403, 401, 503, 500]) expect(text(s)).not.toMatch(/^[a-z]+\.[a-z_.]+$/);
  });

  it.each(["ar", "en"] as const)("weak_password lists the broken password rules, translated and separated by the language's separator (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    const text = errorText(t, new ApiError(400, "weak_password", { problems: ["too_short", "too_repetitive", "made_up_rule"] }));
    expect(text).toContain(catalog[lang]["error.weak_password"]!);
    expect(text).toContain(`(${catalog[lang]["error.password.too_short"]}${catalog[lang]["list.separator"]}${catalog[lang]["error.password.too_repetitive"]})`);
    expect(text).not.toContain("made_up_rule");
    expect(text).not.toContain("error.password");
    expect(errorText(t, new ApiError(400, "weak_password", {}))).toBe(catalog[lang]["error.weak_password"]);
  });
});

describe("service-thrown client-visible codes are translated in Arabic and English (D-310)", () => {
  const byCode = serviceCodeFiles();
  const codes = [...byCode.keys()].sort();
  const covered = (c: string) => translated(c, "ar") && translated(c, "en");

  it("discovers the service codes (guards against the scan silently matching nothing)", () => {
    expect(codes.length).toBeGreaterThan(200);
    expect(codes).toEqual(expect.arrayContaining(["preference_limit", "role_name_taken", "min_stock_exists", "unknown_key", "value_too_large", "insufficient_stock"]));
    // one code per scan pattern: if a pattern stops matching, its code disappears and this fails (the texts exist, so the coverage test alone would not notice)
    expect(codes).toEqual(expect.arrayContaining(["warehouse_has_open_documents", "user_not_member", "inventory_account_not_postable", "policy_mismatch", "valuation_method_mismatch", "no_price", "invalid_tax", "account_automatic_only", "group_missing", "source_not_found", "book_changed", "purchase_price_stale"]));
  });

  it("has text for every code, or lists it as internal with a reason", () => {
    expect(codes.filter((c) => !covered(c) && !(c in INTERNAL_SERVICE_CODES))).toEqual([]);
  });

  it("has no code translated in one language only", () => {
    expect(codes.filter((c) => translated(c, "ar") !== translated(c, "en"))).toEqual([]);
  });

  it("keeps the internal list free of stale entries (still present, still untranslated, still only in internal areas)", () => {
    const stale = Object.keys(INTERNAL_SERVICE_CODES).filter((c) => c !== "unchanged" && (!byCode.has(c) || covered(c) || !byCode.get(c)!.every((f) => INTERNAL_AREAS.some((r) => r.test(f)))));
    expect(stale).toEqual([]);
    expect(byCode.has("unchanged") && !covered("unchanged")).toBe(true);
  });

  it("pins who may reference ApprovalService: only the access routes that relay its claim refusals, whose codes are translated (audit 5.2 SA-01/SA-03, D-574)", () => {
    const rel = (root: string, f: string) => relative(root, f).replaceAll("\\", "/");
    const named = (f: string) => /\bApprovalService\b/.test(readFileSync(f, "utf8"));
    expect(sources(apiDir).filter(named).map((f) => rel(apiDir, f))).toEqual(["Access/AccessEndpoints.cs"]);
    expect(sources(infraDir).filter((f) => !/^Approvals\//.test(rel(infraDir, f)) && named(f)).map((f) => rel(infraDir, f)).sort())
      // Updates/UpdateApproval.cs (Phase 4.4 CT-1, D-232): the update-apply gate of the administrative tool. Its refusal codes (approval_not_found, not_approved, payload_mismatch, expired, ...) are printed ONLY by Hasm.Admin on the command
      // line, never returned by an endpoint, so they need no Arabic or English text; no API route or client can reach it. The pin is extended, not weakened: the API list above is unchanged.
      .toEqual(["Access/AccessService.cs", "Identity/MfaPolicyService.cs", "SystemDatabase/SystemRuntimePrivileges.cs", "Updates/UpdateApproval.cs"]);
    // every code ClaimAsync can relay through those routes has an Arabic and English text
    for (const c of ["approval_required", "approval_unavailable", "approval_refused", "approval_payload_too_large", "approver_is_beneficiary", "approval_not_found", "not_approved", "expired", "already_executed", "payload_mismatch", "operation_mismatch", "epoch_mismatch", "approver_no_longer_eligible", "requester_no_longer_eligible", "approval_integrity_failed", "approval_key_unavailable", "cooling_off", "conflict", "executor_is_approver", "executor_is_target", "role_holders_changed_since_request", "reactivation_approval_required", "executor_required"])
      expect(covered(c), c).toBe(true);
    // the MFA-policy screen (own key prefix) shows the approval text for a refused downgrade, never "you do not have permission" (review M-1)
    for (const lang of ["ar", "en"] as const) {
      const t = (k: string) => catalog[lang][k] ?? k;
      for (const c of ["approval_required", "approval_not_found", "expired", "already_executed", "payload_mismatch", "conflict"])
        expect(errorText(t, new ApiError(403, c, {}), "mfapolicy.error."), `${lang} ${c}`).toBe(catalog[lang][`error.${c}`]);
    }
  });

  it("keeps the internal areas unreferenced by Hasm.Api (wiring one of them requires translating its codes)", () => {
    expect(sources(apiDir).filter((f) => INTERNAL_API_TRIPWIRE.test(readFileSync(f, "utf8")))).toEqual([]);
  });

  it("pins that Hasm.Api reaches the inert recurring engine, scheduler and template store only through the default-off scheduler composition (M1-R M1): their outcomes go to logs, never to a response", () => {
    const users = sources(apiDir).filter((f) => /\b(SqlRecurringTemplateStore|RecurringRunEngine|RecurringScheduler|RecurringTickDriver|PgAdvisoryRecurringLeaseStore|IRecurringLeaseStore)\b/.test(readFileSync(f, "utf8"))).map((f) => relative(apiDir, f).replaceAll("\\", "/"));
    expect(users).toEqual(["Company/RecurringSchedulerApiSetup.cs"]);
  });
  it("pins that the inert reservation endpoints stay unmapped: mapping them requires AR/EN text for hours, quantity, expiry_invalid and every reservation code first", () => {
    // ReservationService is referenced by Hasm.Api (ReservationEndpoints), so no tripwire name can guard it; this pin does. hours/quantity/expiry_invalid have shared texts
    // (messages.errors.ts), but the other reservation codes (ReservationCodes, validation fields reason/purposeRef/idempotencyKey/warehouseId/itemId, required, too_long, invalid_guid, invalid_value) need reviewed AR/EN texts before activation.
    const mappers = sources(apiDir).filter((f) => /\bMapReservationEndpoints\s*\(/.test(readFileSync(f, "utf8").replace(/\/\/.*$/gm, "")) && !f.endsWith("ReservationEndpoints.cs"));
    expect(mappers.map((f) => relative(apiDir, f)), "ReservationEndpoints is being mapped: add and review AR and EN text for every reservation code first").toEqual([]);
  });

  it("file-binds the closing-rate and allocation-posting codes: they may be produced only by their inert services", () => {
    const sup = supersetLiterals();
    const bound: Record<string, string> = { "Ledger/FxRates/ClosingRateConfirmation.cs": "body_required rate_not_found source_required as_of_required rate_kind_invalid", "Receivables/Posting/AllocationPostingCoordinator.cs": "allocation_not_posted allocation_posting_not_enabled" };
    for (const [file, list] of Object.entries(bound)) for (const c of list.split(" ")) expect([...new Set(sup.get(c) ?? [])], c).toEqual([file]);
  });

  it("the tripwire names added for the inert FX/reopen/allocation/key-retire services are types that exist (a stale name guards nothing)", () => {
    const declared = sources(infraDir).map((f) => readFileSync(f, "utf8")).join("\n");
    const names = ["ReconciliationReopenWorkflow", "ClosingRateConfirmationService", "RealizedFxSettlementPlanner", "KeyRetirementApprovalGate", "RestoreExecuteApprovalGate", "AllocationPostingCoordinator"];
    expect(names.filter((n) => !new RegExp(`\\b(class|record|interface|struct|enum)\\s+${n}\\b`).test(declared)), "stale tripwire name").toEqual([]);
    expect(names.filter((n) => !INTERNAL_API_TRIPWIRE.test(n))).toEqual([]);
  });

  it("has an anchor for every non-literal code", () => {
    for (const code of Object.keys(NON_LITERAL_CODES)) expect(byCode.get(code), code).toBeDefined();
  });

  it.each(["ar", "en"] as const)("shows the shared text on a screen with its own key prefix, and the screen's own key wins (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    const err = new ApiError(409, "min_stock_exists", {});
    expect(errorText(t, err, "stock.error.")).toBe(catalog[lang]["error.min_stock_exists"]);
    const own = (k: string) => (k === "stock.error.min_stock_exists" ? "own" : t(k));
    expect(errorText(own, err, "stock.error.")).toBe("own");
    expect(errorText(t, new ApiError(404, "not_found", {}), "stock.error.")).toBe(catalog[lang]["error.generic"]);
  });

  it.each(["ar", "en"] as const)("does not borrow older screen-specific generic texts for another screen (%s)", (lang) => {
    const t = (k: string) => catalog[lang][k] ?? k;
    for (const code of ["entitlement_denied", "invalid_scope", "not_found"]) {
      expect(errorText(t, new ApiError(409, code, {}), "stock.error."), code).toBe(catalog[lang]["error.generic"]);
    }
  });

  const label = (c: string, l: "ar" | "en") => Object.keys(catalog[l]).some((k) => k.endsWith(`.${c}`));

  it("superset: every snake_case literal of the services has text, a label, or a reviewed reason", () => {
    const sup = supersetLiterals();
    expect(sup.size).toBeGreaterThan(700);
    const open = [...sup.keys()].filter((c) => !NOT_CLIENT_FUNCTION_HASH.test(c) && !covered(c) && !(label(c, "ar") && label(c, "en")) && !(c in INTERNAL_SERVICE_CODES) && !(c in NOT_A_CLIENT_CODE));
    expect(open.sort()).toEqual([]);
  }, 30000);

  it("the SQL column identifiers exist only in SqlReservationResolutionStore (file-bound NOT_A_CLIENT_CODE entries)", () => {
    const sup = supersetLiterals();
    for (const c of ["c_0eaee2af", "c_2da65358", "c_639a3d1d", "c_9ca283f4", "c_d186c153"]) {
      expect([...new Set(sup.get(c))], c).toEqual(["Inventory/Reservations/SqlReservationResolutionStore.cs"]);
    }
  }, 30000);

  it("superset: the reviewed reasons are not stale (the literal still exists and still has no error/field text)", () => {
    const sup = supersetLiterals();
    expect(Object.keys(NOT_A_CLIENT_CODE).filter((c) => !sup.has(c) && !byCode.has(c) || covered(c))).toEqual([]);
  }, 30000);


  it("keeps the internal areas unreferenced from the rest of Hasm.Infrastructure (a service Hasm.Api reaches must not borrow an untranslated engine)", () => {
    const users = sources(infraDir).filter((f) => {
      const rel = relative(infraDir, f).replaceAll("\\", "/");
      return !SKIP_DIRS.test(rel) && rel !== "Access/PermissionCatalog.cs" && !INTERNAL_AREAS.some((r) => r.test(rel)) && !/^Costing\/(Cost(Flow|History|Replay|Impact)|Compensation|Epoch|Classification|Replay)/.test(rel) && INTERNAL_API_TRIPWIRE.test(readFileSync(f, "utf8").replace(SCHEMA_DICTIONARY_REFERENCE, ""));
    });
    expect(users.map((f) => relative(infraDir, f))).toEqual([]);
  });
});

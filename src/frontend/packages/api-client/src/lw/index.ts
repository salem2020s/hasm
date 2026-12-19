// LW-V4 (P-M4-1) reporting integration layer. Cloud adds ONE re-export line to packages/api-client/src/index.ts (see docs/evidence/lw-v4/CLOUD-REQUESTS.md).
export { EXPORT_FORMATS, LW_ROUTES, LW_ROUTE_GROUPS, RouteBuildError, buildLwPath, matchLwPath } from "./routes";
export type { BuildInput, ExportFormat, FileMode, LwRouteDef, LwRouteId, MatchedLwPath, QueryValue, RouteBuildReason } from "./routes";
export { createReportTransport } from "./reportTransport";
export * from "./entityLookup";
export * from "./matchStaging";
export type { LwReportTransport, ReportSource } from "./reportTransport";
export { STATEMENT_MAX_BYTES, createUploadTransport } from "./uploadTransport";
export type { UploadResult, UploadTransport, UploadTransportOptions } from "./uploadTransport";
export { ConflictBodyConsumedError, conflictRefFromResponse, errorFromResponse, isForbidden, isGated, parseConflictRef, toApiError } from "./errors";
export type { ConflictRef, ImportConflictRef, ServerErrorBody, SessionConflictRef } from "./errors";
// Q-L11 operate adapters and their production transport (Q-L14 wiring). The generic request helpers (`send`, `guid`, `revision`, `isAbort`) stay internal to ./ops.
export { OPS_GATE_CODES, OPS_ROUTE_PREFIXES, OpsBuildError, PRINT_BODY_MAX_CHARS, PRINT_TEMPLATE_REFUSAL_CODES, RECONCILIATION_REFUSAL_CODES, RECURRING_REFUSAL_CODES, createBankReconciliationAdapter, createOpsTransport, createPrintTemplateAdapter, createRecurringAdapter, opsGate } from "./ops";
export type { BankMatch, BankReconciliationAdapter, CallOptions, CreatePrintTemplateInput, MatchInput, OpsBuildReason, OpsGateCode, OpsRequest, OpsSource, OpsTransport, PrintPaper, PrintTemplate, PrintTemplateAdapter, PrintTemplateCheck, PrintTemplateVersion, RecurrenceRuleInput, RecurrenceUnit, RecurringAdapter, RecurringPreviewInput, RecurringPreviewResult, ReconciliationFlag, ReconciliationReviewResult, ReconciliationSession, ReconciliationSessionState } from "./ops";

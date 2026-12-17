import { OpsBuildError, guid, send, type CallOptions, type OpsTransport } from "./transport";

/**
 * Q-L11 recurring runs operate adapter (docs/api-contracts/recurring-documents.md; Hasm.Api/Company/RecurringEndpoints.cs). Run list and run read are in `../routes.ts` (R17) and are not
 * repeated. Gates: 501 `recurring_not_enabled` on every route (RecurringApiSetup.cs:60); retry is FAIL CLOSED and always answers 501 `recurring_retry_not_available` after the permission and
 * shape checks (RecurringEndpoints.cs:60-70, review M-3 of LW-M12): the adapter exposes it so a screen can show the gate, it is never a success path. Preview is a pure dry run (writes nothing).
 */
const BASE = "/api/v1/company/recurring";
export type RecurrenceUnit = "day" | "week" | "month" | "year";
const UNITS: readonly string[] = ["day", "week", "month", "year"];

/** RuleProps = unit, every, start, end (RecurringEndpoints.cs:19); dates are `yyyy-MM-dd`. */
export interface RecurrenceRuleInput { unit: RecurrenceUnit; every: number; start: string; end?: string | null }
export interface RecurringPreviewInput { rule: RecurrenceRuleInput; timeZoneId: string; catchUpWindowDays?: number; maxCycles?: number }
/** RecurringApiBodies.Preview (RecurringApiModel.cs:55-59); disposition is `due` or `skipped_beyond_window` (RecurringPreview.Compute). */
export interface RecurringPreviewResult { today: string | null; truncated: boolean; cycles: { cycleIndex: number; cycleDate: string; disposition: "due" | "skipped_beyond_window" | string }[] }

/** Codes named in source: recurring_run_not_found (GetRun), invalid_time_zone / scan_limit_exceeded / recurring_rule_invalid (Preview field codes of 400 `invalid_request`). */
export const RECURRING_REFUSAL_CODES = ["recurring_run_not_found", "invalid_time_zone", "scan_limit_exceeded", "recurring_rule_invalid", "forbidden"] as const;

export interface RecurringAdapter {
  /** POST /runs/{id}/retry (Retry permission, no body): ALWAYS rejects with `ApiError` 501 `recurring_retry_not_available` today, or 501 `recurring_not_enabled`, 403 `forbidden`. */
  retryRun(runId: string, options?: CallOptions): Promise<never>;
  /** POST /templates/{id}/preview (View permission): dry run of the due cycles of a rule supplied in the request; cycles already in the template's run ledger are excluded by the server. */
  preview(templateId: string, input: RecurringPreviewInput, options?: CallOptions): Promise<RecurringPreviewResult>;
}

const DATE = /^\d{4}-\d{2}-\d{2}$/;
const int = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v);

export function createRecurringAdapter(transport: OpsTransport): RecurringAdapter {
  return {
    retryRun: async (runId, o) => send<never>(transport, { method: "POST", path: `${BASE}/runs/${guid(runId, "runId")}/retry`, signal: o?.signal }),
    async preview(templateId, input, o) {
      const path = `${BASE}/templates/${guid(templateId, "templateId")}/preview`;
      const r = input.rule;
      if (!UNITS.includes(r.unit)) throw new OpsBuildError("invalid_field", "rule.unit");
      if (!int(r.every)) throw new OpsBuildError("invalid_field", "rule.every");
      if (!DATE.test(r.start)) throw new OpsBuildError("invalid_field", "rule.start");
      if (r.end !== undefined && r.end !== null && !DATE.test(r.end)) throw new OpsBuildError("invalid_field", "rule.end");
      if (typeof input.timeZoneId !== "string" || input.timeZoneId.trim() === "" || input.timeZoneId.length > 64) throw new OpsBuildError("invalid_field", "timeZoneId");
      if (input.catchUpWindowDays !== undefined && (!int(input.catchUpWindowDays) || input.catchUpWindowDays < 0 || input.catchUpWindowDays > 3660)) throw new OpsBuildError("invalid_field", "catchUpWindowDays");
      if (input.maxCycles !== undefined && (!int(input.maxCycles) || input.maxCycles < 1 || input.maxCycles > 1000)) throw new OpsBuildError("invalid_field", "maxCycles");
      const rule: Record<string, unknown> = { unit: r.unit, every: r.every, start: r.start };
      if (r.end !== undefined) rule.end = r.end;
      const body: Record<string, unknown> = { rule, timeZoneId: input.timeZoneId };
      if (input.catchUpWindowDays !== undefined) body.catchUpWindowDays = input.catchUpWindowDays;
      if (input.maxCycles !== undefined) body.maxCycles = input.maxCycles;
      return send(transport, { method: "POST", path, body, signal: o?.signal });
    },
  };
}

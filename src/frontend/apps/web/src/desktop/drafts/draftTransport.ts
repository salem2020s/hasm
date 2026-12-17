import type { DraftRecord } from "./types";
import type { SyncOutcome as Outcome } from "./syncMachine";

/**
 * Typed transport of the offline-draft sync (Phase 4.7 S3/S4). It speaks ONLY the routes and codes that exist:
 *  - docs/api-contracts/offline-drafts.md and src/backend/Hasm.Api/LocalWork/OfflineDraftsEndpoints.cs (eligible-types, validate; UNMAPPED today),
 *  - the online commercial document create/update (src/backend/Hasm.Api/Company/CommercialEndpoints.cs; status mapping in CompanyConfigurationEndpoints.Map).
 * No route, header or error code is invented. Codes of the form `http_<status>` and `network` / `invalid_response` are CLIENT-SIDE labels for
 * failures that carry no server code; they are never sent. Authentication (cookie or bearer) belongs to the injected `request` port (platform adapter).
 */

export const ELIGIBLE_TYPES_PATH = "/api/v1/company/drafts/eligible-types";
export const VALIDATE_PATH = "/api/v1/company/drafts/validate";
export const COMMERCIAL_DOCUMENTS_PATH = "/api/v1/company/commercial-documents";

export interface HttpRequest {
  readonly method: "GET" | "POST" | "PUT";
  readonly path: string;
  readonly headers: Readonly<Record<string, string>>;
  /** JSON text or undefined. */
  readonly body?: string;
  readonly signal?: AbortSignal;
}
/** `json` is null when the body is empty or not JSON. A rejected promise means the network failed or the request was aborted. */
export interface HttpResponse {
  readonly status: number;
  readonly json: unknown;
}
export type HttpPort = (req: HttpRequest) => Promise<HttpResponse>;

/** Session problems stop the whole queue without consuming a draft's attempts (the user must sign in / select the company). */
export type AuthRequired = { readonly kind: "auth_required"; readonly code: "unauthorized" | "company_not_selected" };
export type PutResult = Outcome | AuthRequired;

export type ValidateResult =
  | { readonly kind: "proceed"; readonly keyExists: boolean; readonly replayOfDocumentId: string | null }
  | { readonly kind: "stop"; readonly outcome: Outcome }
  | AuthRequired;

export interface EligibleType {
  readonly docType: string;
  readonly modes: readonly number[];
}
export type EligibleResult =
  | { readonly kind: "ok"; readonly types: readonly EligibleType[] }
  | { readonly kind: "unavailable"; readonly code: string }
  | AuthRequired;

export interface DraftTransport {
  eligibleTypes(signal?: AbortSignal): Promise<EligibleResult>;
  validate(draft: DraftRecord, signal?: AbortSignal): Promise<ValidateResult>;
  put(draft: DraftRecord, signal?: AbortSignal): Promise<PutResult>;
}

type Json = Record<string, unknown>;
const asObj = (j: unknown): Json | null => (j !== null && typeof j === "object" && !Array.isArray(j) ? (j as Json) : null);
const errorCode = (j: unknown): string | null => {
  const e = asObj(j)?.error;
  return typeof e === "string" && e.length > 0 ? e : null;
};
const currentRevisionOf = (j: unknown): number | null => {
  const r = asObj(j)?.currentRevision;
  return typeof r === "number" && Number.isInteger(r) && r >= 0 ? r : null;
};
const failed = (code: string | null): Outcome => ({ kind: "failed", code });
const review = (code: string): Outcome => ({ kind: "needs_review", code });

/** Statuses shared by every route: session, transient and framework refusals. Returns null when the status is route specific. */
function commonMapping(status: number, json: unknown): PutResult | null {
  const code = errorCode(json);
  if (status === 401) return { kind: "auth_required", code: "unauthorized" };
  if (status === 409 && code === "company_not_selected") return { kind: "auth_required", code: "company_not_selected" };
  // D-577 (Q-L43): a licence read-only company refuses a new draft and an edit. The draft is PRESERVED (pending, flagged, no retry loop, never discarded or needs_review); the server's own code
  // is `draft_license_read_only` (409) from the dry run and the gate's `license_read_only` (403) from the write path.
  if ((status === 409 && code === "draft_license_read_only") || (status === 403 && code === "license_read_only")) return { kind: "license_read_only" };
  if (status === 403) return failed(code ?? "forbidden"); // forbidden / entitlement_denied: the machine retries then parks
  if (status === 413) return review("payload_too_large"); // request body limit (1 MiB), retry cannot help
  if (status === 408 || status === 429) return failed(`http_${status}`);
  if (status === 501) return failed(code ?? "http_501"); // a closed server gate (for example a not yet wired route): retry later
  if (status >= 500) return failed(`http_${status}`);
  return null;
}

/** Online commercial create (POST) or update (PUT with If-Match): PUT mapping. Exported pure for the contract table test. */
export function mapPutResponse(status: number, json: unknown): PutResult {
  if (status >= 200 && status < 300) {
    const o = asObj(json);
    if (o === null) return failed("invalid_response");
    return o.replayed === true ? { kind: "replayed" } : { kind: "accepted" };
  }
  const common = commonMapping(status, json);
  if (common) return common;
  const code = errorCode(json);
  switch (status) {
    case 400: return review(code ?? "invalid_request"); // invalid_request (+fields), invalid_if_match
    case 404: return review(code ?? "not_found");
    case 409:
      if (code === "idempotency_key_reused") return { kind: "key_reused" };
      return review(code ?? "conflict"); // document_not_draft and field-level conflicts
    case 412: return { kind: "conflict", currentRevision: currentRevisionOf(json) }; // revision_conflict
    case 428: return review(code ?? "precondition_required");
    default: return review(`http_${status}`); // any other 4xx is a deterministic client refusal
  }
}

/** Dry run `POST /drafts/validate`. Exported pure for the contract table test. */
export function mapValidateResponse(status: number, json: unknown): ValidateResult {
  if (status >= 200 && status < 300) {
    const o = asObj(json);
    const code = o?.code;
    if (o?.accepted === true && (code === "ok" || code === "draft_key_exists")) {
      const replay = typeof o.replayOfDocumentId === "string" ? o.replayOfDocumentId : null;
      return { kind: "proceed", keyExists: code === "draft_key_exists", replayOfDocumentId: replay };
    }
    return { kind: "stop", outcome: failed("invalid_response") };
  }
  const common = commonMapping(status, json);
  if (common) return common.kind === "auth_required" ? common : { kind: "stop", outcome: common };
  const code = errorCode(json);
  switch (status) {
    case 400: return { kind: "stop", outcome: review(code ?? "invalid_request") }; // invalid_request, draft_type_not_eligible, draft_sources_unsupported
    case 404:
      // only the coded answer is the contract's draft_not_found; a bare 404 means the (still unmapped) dry-run route does not exist: advisory step skipped, the real put decides
      return code === "draft_not_found" ? { kind: "stop", outcome: review(code) } : { kind: "proceed", keyExists: false, replayOfDocumentId: null };
    case 409:
      if (code === "draft_conflict") return { kind: "stop", outcome: { kind: "conflict", currentRevision: currentRevisionOf(json) } };
      if (code === "draft_license_read_only") return { kind: "stop", outcome: { kind: "license_read_only" } };
      return { kind: "stop", outcome: review(code ?? "draft_needs_review") }; // draft_needs_review
    default: return { kind: "stop", outcome: review(`http_${status}`) };
  }
}

export function mapEligibleResponse(status: number, json: unknown): EligibleResult {
  if (status >= 200 && status < 300) {
    const list = asObj(json)?.types;
    if (!Array.isArray(list)) return { kind: "unavailable", code: "invalid_response" };
    const types: EligibleType[] = [];
    for (const t of list) {
      const o = asObj(t);
      if (!o || typeof o.docType !== "string" || !Array.isArray(o.modes)) return { kind: "unavailable", code: "invalid_response" };
      types.push({ docType: o.docType, modes: o.modes.filter((m): m is number => typeof m === "number") });
    }
    return { kind: "ok", types };
  }
  const common = commonMapping(status, json);
  if (common?.kind === "auth_required") return common;
  return { kind: "unavailable", code: errorCode(json) ?? `http_${status}` };
}

/**
 * Complete mapping table (documentation and test source): every status and server code of the three routes and the SyncOutcome it yields.
 * `outcome` names the SyncOutcome kind (or auth_required / proceed / unavailable); the resulting DraftSyncState follows `syncMachine.transition`.
 */
export const CONTRACT_MAPPING: ReadonlyArray<{ route: "put" | "validate" | "eligible"; status: number; code: string | null; outcome: string }> = [
  { route: "put", status: 200, code: null, outcome: "accepted (replayed=true: replayed)" },
  { route: "put", status: 400, code: "invalid_request | invalid_if_match | any", outcome: "needs_review(code)" },
  { route: "put", status: 401, code: null, outcome: "auth_required(unauthorized)" },
  { route: "put", status: 403, code: "forbidden | entitlement_denied", outcome: "failed(code)" },
  { route: "put", status: 403, code: "license_read_only", outcome: "license_read_only (draft preserved, D-577)" },
  { route: "put", status: 409, code: "draft_license_read_only", outcome: "license_read_only (draft preserved, D-577)" },
  { route: "put", status: 404, code: "not_found | any", outcome: "needs_review(code)" },
  { route: "put", status: 409, code: "company_not_selected", outcome: "auth_required(company_not_selected)" },
  { route: "put", status: 409, code: "idempotency_key_reused", outcome: "key_reused" },
  { route: "put", status: 409, code: "document_not_draft | any", outcome: "needs_review(code)" },
  { route: "put", status: 412, code: "revision_conflict", outcome: "conflict(currentRevision)" },
  { route: "put", status: 413, code: null, outcome: "needs_review(payload_too_large)" },
  { route: "put", status: 428, code: "precondition_required", outcome: "needs_review(code)" },
  { route: "put", status: 429, code: null, outcome: "failed(http_429)" },
  { route: "put", status: 501, code: "any", outcome: "failed(code)" },
  { route: "put", status: 500, code: null, outcome: "failed(http_<status>) for every 5xx" },
  { route: "validate", status: 200, code: "ok", outcome: "proceed" },
  { route: "validate", status: 200, code: "draft_key_exists", outcome: "proceed(keyExists)" },
  { route: "validate", status: 400, code: "invalid_request | draft_type_not_eligible | draft_sources_unsupported", outcome: "needs_review(code)" },
  { route: "validate", status: 401, code: null, outcome: "auth_required(unauthorized)" },
  { route: "validate", status: 403, code: "forbidden", outcome: "failed(forbidden)" },
  { route: "validate", status: 403, code: "license_read_only", outcome: "license_read_only (draft preserved, D-577)" },
  { route: "validate", status: 404, code: "draft_not_found", outcome: "needs_review(code)" },
  { route: "validate", status: 404, code: null, outcome: "proceed (route not mapped: dry run skipped, the put decides)" },
  { route: "validate", status: 409, code: "company_not_selected", outcome: "auth_required(company_not_selected)" },
  { route: "validate", status: 409, code: "draft_conflict", outcome: "conflict(currentRevision)" },
  { route: "validate", status: 409, code: "draft_needs_review", outcome: "needs_review(code)" },
  { route: "validate", status: 409, code: "draft_license_read_only", outcome: "license_read_only" },
  { route: "validate", status: 413, code: null, outcome: "needs_review(payload_too_large)" },
  { route: "validate", status: 500, code: null, outcome: "failed(http_<status>) for every 5xx, 408, 429, 501" },
  { route: "eligible", status: 200, code: null, outcome: "ok(types)" },
  { route: "eligible", status: 401, code: null, outcome: "auth_required" },
  { route: "eligible", status: 403, code: "forbidden", outcome: "unavailable(forbidden): the engine does not filter by type" },
];

const JSON_HEADERS = { "content-type": "application/json", accept: "application/json" } as const;

function objectInput(draft: DraftRecord): Json {
  const o = asObj(draft.input);
  if (o === null) throw new Error("draft_input_invalid");
  return o;
}

/** Create/update body of the online path: a new draft uses the draft id as its idempotency key (types.ts DraftRecord.id). */
function putBody(draft: DraftRecord): Json {
  const input = objectInput(draft);
  return draft.documentId === null ? { ...input, idempotencyKey: draft.id } : { ...input };
}

export function createDraftTransport(request: HttpPort): DraftTransport {
  async function call(req: HttpRequest): Promise<HttpResponse | { networkError: true }> {
    try {
      return await request(req);
    } catch (e) {
      if (req.signal?.aborted) throw e; // an abort is the caller's decision, never a failed attempt
      return { networkError: true };
    }
  }
  const networkFailure = (): Outcome => failed("network");

  return {
    async eligibleTypes(signal) {
      const r = await call({ method: "GET", path: ELIGIBLE_TYPES_PATH, headers: { accept: "application/json" }, signal });
      if ("networkError" in r) return { kind: "unavailable", code: "network" };
      return mapEligibleResponse(r.status, r.json);
    },
    async validate(draft, signal) {
      const input = objectInput(draft);
      const body = { input: draft.documentId === null ? { ...input, idempotencyKey: draft.id } : { ...input }, documentId: draft.documentId, baseRevision: draft.baseRevision };
      const r = await call({ method: "POST", path: VALIDATE_PATH, headers: JSON_HEADERS, body: JSON.stringify(body), signal });
      if ("networkError" in r) return { kind: "stop", outcome: networkFailure() };
      return mapValidateResponse(r.status, r.json);
    },
    async put(draft, signal) {
      const body = JSON.stringify(putBody(draft));
      const req: HttpRequest = draft.documentId === null
        ? { method: "POST", path: COMMERCIAL_DOCUMENTS_PATH, headers: JSON_HEADERS, body, signal }
        : { method: "PUT", path: `${COMMERCIAL_DOCUMENTS_PATH}/${encodeURIComponent(draft.documentId)}`, headers: { ...JSON_HEADERS, "if-match": `"${draft.baseRevision}"` }, body, signal };
      const r = await call(req);
      if ("networkError" in r) return networkFailure();
      return mapPutResponse(r.status, r.json);
    },
  };
}

export type { Outcome as SyncOutcome };

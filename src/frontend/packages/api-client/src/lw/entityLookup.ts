import { MAX_LOOKUP_IDS, type EntityLabelsResponse, type EntityLookupQuery, type EntityLookupResponse } from "../index";

/**
 * C3 WP-C3-1 (docs/evidence/design/CLEARANCE-C3-*.md sections 4 R-1..R-7, 5.3, 5.4, 8 item 2): the adapter between the report parameter pickers and the N-4 lookup routes.
 * It calls the TYPED authenticated client methods only (`lookupEntities`, `lookupEntityLabels`), never `createReportTransport` (its allow-list refuses `/lookup/**`) and
 * never `fetch`: cookie on Web, bearer on Tauri are the client's business. It decides nothing about permissions: every refusal of the server is the same
 * `ApiError 403` and reaches the caller unchanged. There is no raw-id fallback: a kind this adapter does not support is `EntityLookupUnavailableError`, never an id input.
 * Consumers import this file by path; the export line in `lw/index.ts` is a separate request.
 */
export type EntityKind =
  | "bankAccount" | "bankSession" | "party" | "branch" | "warehouse" | "item" | "itemGroup" | "account" | "costCenter" | "fiscalYear" | "document";

/** The kinds the server supports. `recurringTemplate` is registered server-side but has no store, so it is deliberately absent (clearance rule R-3). */
export const ENTITY_KINDS: readonly EntityKind[] = [
  "bankAccount", "bankSession", "party", "branch", "warehouse", "item", "itemGroup", "account", "costCenter", "fiscalYear", "document",
];

export interface EntityLookupClient {
  lookupEntities(kind: string, q?: EntityLookupQuery): Promise<EntityLookupResponse>;
  lookupEntityLabels(kind: string, ids: readonly string[], q?: { scope?: string; lang?: "en" | "ar" }): Promise<EntityLabelsResponse>;
}

export interface EntityOption { readonly id: string; readonly label: string }
export interface EntitySearchResult {
  readonly items: readonly EntityOption[];
  /** True when the server reported a next page. The screen only says "refine the search" (no total exists, no paging). */
  readonly hasMore: boolean;
}

export type EntityUnavailableReason = "unsupported_kind" | "scope_mismatch" | "invalid_scope";
/** The picker cannot work for this input (shown as the "unavailable" state, never as a raw-id input). Not a server refusal: those stay `ApiError`. */
export class EntityLookupUnavailableError extends Error {
  readonly reason: EntityUnavailableReason;
  constructor(reason: EntityUnavailableReason) {
    super(`entity_lookup_unavailable: ${reason}`);
    this.name = "EntityLookupUnavailableError";
    this.reason = reason;
  }
}

const GUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;

/** `c:<company id N-format>` (32 lower-case hex digits, no hyphens); no branch part (rule R-6). */
export function lookupScopeOf(companyId: string): string {
  if (typeof companyId !== "string" || !GUID.test(companyId)) throw new EntityLookupUnavailableError("invalid_scope");
  return `c:${companyId.replaceAll("-", "").toLowerCase()}`;
}

export const isEntityKind = (kind: string): kind is EntityKind => (ENTITY_KINDS as readonly string[]).includes(kind);

export interface EntityLookup {
  /** One bounded first page of options. Sends the trimmed text (omitted when empty), `lang` and `scope`; never `limit` and never `cursor`. */
  search(kind: string, text: string): Promise<EntitySearchResult>;
  /** Authorized labels of the ids, as a map id -> label. An id the caller may not see is ABSENT (identical to unknown). One request per chunk of at most 100 distinct ids; no request for an empty list. */
  labels(kind: string, ids: readonly string[]): Promise<ReadonlyMap<string, string>>;
}

export function createEntityLookup(opts: { client: EntityLookupClient; scope: string; lang: "en" | "ar" }): EntityLookup {
  const { client, scope, lang } = opts;
  if (!/^c:[0-9a-f]{32}(\/b:[0-9a-f]{32})?$/.test(scope)) throw new EntityLookupUnavailableError("invalid_scope");
  return {
    async search(kind, text) {
      if (!isEntityKind(kind)) throw new EntityLookupUnavailableError("unsupported_kind");
      const trimmed = typeof text === "string" ? text.trim() : "";
      const q: EntityLookupQuery = { scope, lang };
      if (trimmed) q.text = trimmed;
      const res = await client.lookupEntities(kind, q);
      if (res.scope !== scope) throw new EntityLookupUnavailableError("scope_mismatch");
      return { items: res.items.map((i) => ({ id: i.id, label: i.label })), hasMore: res.nextCursor !== null && res.nextCursor !== undefined };
    },
    async labels(kind, ids) {
      if (!isEntityKind(kind)) throw new EntityLookupUnavailableError("unsupported_kind");
      const distinct = [...new Set(ids)];
      const out = new Map<string, string>();
      for (let i = 0; i < distinct.length; i += MAX_LOOKUP_IDS) {
        const res = await client.lookupEntityLabels(kind, distinct.slice(i, i + MAX_LOOKUP_IDS), { scope, lang });
        for (const l of res.labels) out.set(l.id, l.label);
      }
      return out;
    },
  };
}

import { OpsBuildError, guid, revision, send, type CallOptions, type OpsTransport } from "./transport";

/**
 * Q-L11 print template management adapter (docs/api-contracts/print-templates.md; Hasm.Api/Company/PrintTemplateEndpoints.cs). Lists and single-template reads are in `../routes.ts`
 * (R18) and are not repeated; this adapter adds the version read and the write/operate routes. Every route answers 501 `print_not_enabled` while the four print permissions are not
 * registered (PrintSetup.cs:84); a permission refusal is 403 `forbidden`; the body object travels as `{body: {...}}` (ReadTemplateBody, PrintTemplateEndpoints.cs:104-114).
 */
const BASE = "/api/v1/company/print/templates";
/** PrintTemplateService.MaxBodyChars (PrintTemplateService.cs:39); the server answers 400 `body` / `too_large` beyond it. */
export const PRINT_BODY_MAX_CHARS = 1_048_576;
/** PrintGate.TryPaper (PrintSetup.cs:120). */
export type PrintPaper = "a4" | "a5" | "thermal";
const PAPERS: readonly string[] = ["a4", "a5", "thermal"];

/** PrintTemplateEndpoints.View (line 38). */
export interface PrintTemplate { id: string; code: string; documentType: string; paper: string; nameAr: string | null; nameEn: string | null; isActive: boolean; revision: number; latestVersion: number }
/** PrintTemplateEndpoints.VersionBody (lines 40-44): `body` is the stored JSON object. */
export interface PrintTemplateVersion { templateId: string; version: number; body: Record<string, unknown>; bodySha256: string; createdBy: string; createdAtUtc: string }
/** `lifecycle.Check` answer (line 127). */
export interface PrintTemplateCheck { valid: boolean; issues: { code: string; where: string }[] }

export interface CreatePrintTemplateInput { code: string; documentType: string; paper: PrintPaper; nameAr?: string | null; nameEn?: string | null }

/** Codes named in source: print_template_not_found, print_template_version_not_found (endpoints), print_template_inactive, document_type_not_registered, print_template_invalid (lifecycle), invalid_if_match, precondition_required, revision_conflict. */
export const PRINT_TEMPLATE_REFUSAL_CODES = [
  "print_template_not_found", "print_template_version_not_found", "print_template_inactive", "document_type_not_registered", "print_template_invalid", "template_invalid",
  "invalid_if_match", "precondition_required", "revision_conflict", "forbidden",
] as const;

export interface PrintTemplateAdapter {
  /** GET /{id}/versions/{version} (any print permission; version >= 1). */
  getVersion(templateId: string, version: number, options?: CallOptions): Promise<PrintTemplateVersion>;
  /** POST "" (Design permission) -> 201 template. */
  create(input: CreatePrintTemplateInput, options?: CallOptions): Promise<PrintTemplate>;
  /** POST /{id}/check `{body}` (Design permission): pure, nothing persisted. */
  check(templateId: string, body: Record<string, unknown>, options?: CallOptions): Promise<PrintTemplateCheck>;
  /** POST /{id}/versions `{body}` (Publish permission) -> 201 version; immutable afterwards. */
  publish(templateId: string, body: Record<string, unknown>, options?: CallOptions): Promise<PrintTemplateVersion>;
  /** POST /{id}/retire with `If-Match` = template revision (Retire permission); no body. */
  retire(templateId: string, templateRevision: number, options?: CallOptions): Promise<PrintTemplate>;
  /** POST /{id}/reactivate with `If-Match` = template revision (Retire permission); no body. */
  reactivate(templateId: string, templateRevision: number, options?: CallOptions): Promise<PrintTemplate>;
}

function bodyObject(body: unknown): Record<string, unknown> {
  if (typeof body !== "object" || body === null || Array.isArray(body)) throw new OpsBuildError("invalid_field", "body");
  if (JSON.stringify(body).length > PRINT_BODY_MAX_CHARS) throw new OpsBuildError("invalid_field", "body");
  return body as Record<string, unknown>;
}

export function createPrintTemplateAdapter(transport: OpsTransport): PrintTemplateAdapter {
  return {
    async getVersion(templateId, version, o) {
      const id = guid(templateId, "id");
      if (!Number.isSafeInteger(version) || version < 1) throw new OpsBuildError("invalid_field", "version");
      const path = `${BASE}/${id}/versions/${version}`;
      return send(transport, { method: "GET", path, signal: o?.signal });
    },
    async create(input, o) {
      if (!PAPERS.includes(input.paper)) throw new OpsBuildError("invalid_field", "paper");
      const body: Record<string, unknown> = { code: input.code, documentType: input.documentType, paper: input.paper };
      if (input.nameAr !== undefined) body.nameAr = input.nameAr;
      if (input.nameEn !== undefined) body.nameEn = input.nameEn;
      return send(transport, { method: "POST", path: BASE, body, signal: o?.signal });
    },
    check: async (id, body, o) => send(transport, { method: "POST", path: `${BASE}/${guid(id, "id")}/check`, body: { body: bodyObject(body) }, signal: o?.signal }),
    publish: async (id, body, o) => send(transport, { method: "POST", path: `${BASE}/${guid(id, "id")}/versions`, body: { body: bodyObject(body) }, signal: o?.signal }),
    retire: async (id, rev, o) => send(transport, { method: "POST", path: `${BASE}/${guid(id, "id")}/retire`, ifMatch: revision(rev), signal: o?.signal }),
    reactivate: async (id, rev, o) => send(transport, { method: "POST", path: `${BASE}/${guid(id, "id")}/reactivate`, ifMatch: revision(rev), signal: o?.signal }),
  };
}

import { existsSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { COMMERCIAL_DOCUMENTS_PATH, CONTRACT_MAPPING, createDraftTransport, ELIGIBLE_TYPES_PATH, type HttpRequest, mapEligibleResponse, mapPutResponse, mapValidateResponse, VALIDATE_PATH } from "./draftTransport";
import { newDraft } from "./syncMachine";

const newD = newDraft({ id: "d-1", docType: "purchase_order", input: { docType: "purchase_order", note: "n" }, now: 1 });
const editD = newDraft({ id: "d-2", docType: "purchase_order", input: { note: "e" }, now: 1, documentId: "11111111-1111-1111-1111-111111111111", baseRevision: 5 });

describe("mapPutResponse (online create/update)", () => {
  const cases: Array<[number, unknown, unknown]> = [
    [200, { id: "x", replayed: false }, { kind: "accepted" }],
    [201, { id: "x" }, { kind: "accepted" }],
    [200, { id: "x", replayed: true }, { kind: "replayed" }],
    [200, null, { kind: "failed", code: "invalid_response" }],
    [400, { error: "invalid_request", fields: [{ field: "lines", code: "lines_required" }] }, { kind: "needs_review", code: "invalid_request" }],
    [400, { error: "invalid_if_match" }, { kind: "needs_review", code: "invalid_if_match" }],
    [403, { error: "forbidden" }, { kind: "failed", code: "forbidden" }],
    [403, { error: "entitlement_denied" }, { kind: "failed", code: "entitlement_denied" }],
    [404, { error: "not_found" }, { kind: "needs_review", code: "not_found" }],
    [409, { error: "idempotency_key_reused" }, { kind: "key_reused" }],
    [409, { error: "draft_license_read_only", fields: [] }, { kind: "license_read_only" }],   // D-577: preserved, not needs_review
    [403, { error: "license_read_only" }, { kind: "license_read_only" }],
    [403, { error: "forbidden" }, { kind: "failed", code: "forbidden" }],                  // an ordinary refusal stays an ordinary refusal
    [409, { error: "document_not_draft" }, { kind: "needs_review", code: "document_not_draft" }],
    [409, { error: "x", fields: [{ field: "a", code: "b" }] }, { kind: "needs_review", code: "x" }],
    [412, { error: "revision_conflict", currentRevision: 9 }, { kind: "conflict", currentRevision: 9 }],
    [412, { error: "revision_conflict" }, { kind: "conflict", currentRevision: null }],
    [413, null, { kind: "needs_review", code: "payload_too_large" }],
    [428, { error: "precondition_required" }, { kind: "needs_review", code: "precondition_required" }],
    [408, null, { kind: "failed", code: "http_408" }],
    [429, null, { kind: "failed", code: "http_429" }],
    [501, { error: "cheque_writes_not_enabled" }, { kind: "failed", code: "cheque_writes_not_enabled" }],
    [500, null, { kind: "failed", code: "http_500" }],
    [503, null, { kind: "failed", code: "http_503" }],
    [418, null, { kind: "needs_review", code: "http_418" }],
    [401, null, { kind: "auth_required", code: "unauthorized" }],
    [409, { error: "company_not_selected" }, { kind: "auth_required", code: "company_not_selected" }],
  ];
  it.each(cases)("status %i %j -> %j", (status, json, expected) => {
    expect(mapPutResponse(status, json)).toEqual(expected);
  });
});

describe("mapValidateResponse (dry run) covers the whole server vocabulary", () => {
  it("accepted codes proceed", () => {
    expect(mapValidateResponse(200, { accepted: true, code: "ok", replayOfDocumentId: null })).toEqual({ kind: "proceed", keyExists: false, replayOfDocumentId: null });
    expect(mapValidateResponse(200, { accepted: true, code: "draft_key_exists", replayOfDocumentId: "g" })).toEqual({ kind: "proceed", keyExists: true, replayOfDocumentId: "g" });
  });
  const stops: Array<[number, unknown, unknown]> = [
    [200, { accepted: false, code: "ok" }, { kind: "failed", code: "invalid_response" }],
    [200, { accepted: true, code: "surprise" }, { kind: "failed", code: "invalid_response" }],
    [400, { error: "invalid_request", fields: [] }, { kind: "needs_review", code: "invalid_request" }],
    [400, { error: "draft_type_not_eligible", fields: [] }, { kind: "needs_review", code: "draft_type_not_eligible" }],
    [400, { error: "draft_sources_unsupported", fields: [] }, { kind: "needs_review", code: "draft_sources_unsupported" }],
    [403, { error: "forbidden" }, { kind: "failed", code: "forbidden" }],
    [403, { error: "license_read_only" }, { kind: "license_read_only" }],
    [404, { error: "draft_not_found" }, { kind: "needs_review", code: "draft_not_found" }],
    [409, { error: "draft_conflict", fields: [], currentRevision: 7 }, { kind: "conflict", currentRevision: 7 }],
    [409, { error: "draft_needs_review", fields: [] }, { kind: "needs_review", code: "draft_needs_review" }],
    [409, { error: "draft_license_read_only", fields: [] }, { kind: "license_read_only" }],
    [413, null, { kind: "needs_review", code: "payload_too_large" }],
    [500, null, { kind: "failed", code: "http_500" }],
  ];
  it.each(stops)("status %i %j -> stop %j", (status, json, outcome) => {
    expect(mapValidateResponse(status, json)).toEqual({ kind: "stop", outcome });
  });
  it("a bare 404 (route not mapped) skips the dry run instead of parking the draft", () => {
    expect(mapValidateResponse(404, null)).toEqual({ kind: "proceed", keyExists: false, replayOfDocumentId: null });
  });
  it("session problems", () => {
    expect(mapValidateResponse(401, null)).toEqual({ kind: "auth_required", code: "unauthorized" });
    expect(mapValidateResponse(409, { error: "company_not_selected" })).toEqual({ kind: "auth_required", code: "company_not_selected" });
  });
});

describe("mapEligibleResponse", () => {
  it("parses the list", () => {
    expect(mapEligibleResponse(200, { types: [{ docType: "purchase_order", modes: [1, 2] }] })).toEqual({ kind: "ok", types: [{ docType: "purchase_order", modes: [1, 2] }] });
    expect(mapEligibleResponse(200, { types: [] })).toEqual({ kind: "ok", types: [] });
  });
  it("refusals", () => {
    expect(mapEligibleResponse(403, { error: "forbidden" })).toEqual({ kind: "unavailable", code: "forbidden" });
    expect(mapEligibleResponse(401, null)).toEqual({ kind: "auth_required", code: "unauthorized" });
    expect(mapEligibleResponse(200, { types: [{ docType: 1 }] })).toEqual({ kind: "unavailable", code: "invalid_response" });
    expect(mapEligibleResponse(500, null)).toEqual({ kind: "unavailable", code: "http_500" });
  });
});

describe("CONTRACT_MAPPING", () => {
  it("documents every route and the server vocabulary", () => {
    const text = JSON.stringify(CONTRACT_MAPPING);
    for (const code of ["draft_type_not_eligible", "draft_sources_unsupported", "draft_conflict", "draft_needs_review", "draft_license_read_only", "draft_key_exists", "draft_not_found", "invalid_request", "forbidden", "idempotency_key_reused", "revision_conflict"]) expect(text).toContain(code);
    expect(new Set(CONTRACT_MAPPING.map((r) => r.route))).toEqual(new Set(["put", "validate", "eligible"]));
  });
});

describe("createDraftTransport requests", () => {
  const record = () => {
    const reqs: HttpRequest[] = [];
    const request = async (r: HttpRequest) => { reqs.push(r); return { status: 200, json: { replayed: false, accepted: true, code: "ok", types: [] } }; };
    return { reqs, transport: createDraftTransport(request) };
  };
  it("create: POST with the draft id as idempotency key and no If-Match", async () => {
    const { reqs, transport } = record();
    expect(await transport.put(newD)).toEqual({ kind: "accepted" });
    expect(reqs[0].method).toBe("POST");
    expect(reqs[0].path).toBe(COMMERCIAL_DOCUMENTS_PATH);
    expect(JSON.parse(reqs[0].body!)).toEqual({ docType: "purchase_order", note: "n", idempotencyKey: "d-1" });
    expect(reqs[0].headers["if-match"]).toBeUndefined();
  });
  it("edit: PUT to the document with If-Match of the base revision", async () => {
    const { reqs, transport } = record();
    await transport.put(editD);
    expect(reqs[0].method).toBe("PUT");
    expect(reqs[0].path).toBe(`${COMMERCIAL_DOCUMENTS_PATH}/11111111-1111-1111-1111-111111111111`);
    expect(reqs[0].headers["if-match"]).toBe('"5"');
    expect(JSON.parse(reqs[0].body!)).toEqual({ note: "e" });
  });
  it("validate: body { input, documentId, baseRevision } on the contract path", async () => {
    const { reqs, transport } = record();
    await transport.validate(editD);
    expect(reqs[0].path).toBe(VALIDATE_PATH);
    expect(JSON.parse(reqs[0].body!)).toEqual({ input: { note: "e" }, documentId: "11111111-1111-1111-1111-111111111111", baseRevision: 5 });
    await transport.validate(newD);
    expect(JSON.parse(reqs[1].body!)).toEqual({ input: { docType: "purchase_order", note: "n", idempotencyKey: "d-1" }, documentId: null, baseRevision: null });
  });
  it("eligible types: GET", async () => {
    const { reqs, transport } = record();
    expect(await transport.eligibleTypes()).toEqual({ kind: "ok", types: [] });
    expect(reqs[0]).toMatchObject({ method: "GET", path: ELIGIBLE_TYPES_PATH });
  });
  it("a rejected request is a network failure; an abort is rethrown", async () => {
    const down = createDraftTransport(async () => { throw new Error("offline"); });
    expect(await down.put(newD)).toEqual({ kind: "failed", code: "network" });
    expect(await down.validate(newD)).toEqual({ kind: "stop", outcome: { kind: "failed", code: "network" } });
    expect(await down.eligibleTypes()).toEqual({ kind: "unavailable", code: "network" });
    const ctl = new AbortController();
    ctl.abort();
    const aborting = createDraftTransport(async () => { throw new DOMException("aborted", "AbortError"); });
    await expect(aborting.put(newD, ctl.signal)).rejects.toThrow();
  });
  it("a draft whose input is not an object is refused locally", async () => {
    const { transport } = record();
    await expect(transport.put({ ...newD, input: "text" })).rejects.toThrow("draft_input_invalid");
  });
});

describe("Q-L25 server-code pins (the mapped codes exist in the server source; none is invented)", () => {
  const repoRoot = (() => { let d = resolve(process.cwd()); while (!existsSync(join(d, "src", "backend", "Hasm.Infrastructure"))) { const up = resolve(d, ".."); if (up === d) throw new Error("repo root not found"); d = up; } return d; })();
  const read = (p: string) => readFileSync(join(repoRoot, p), "utf8");
  it("the dry-run codes are the OfflineDraftCodes constants", () => {
    const model = read("src/backend/Hasm.Infrastructure/OfflineDrafts/OfflineDraftModel.cs");
    for (const code of ["draft_conflict", "draft_needs_review", "draft_license_read_only", "draft_key_exists", "draft_not_found", "draft_type_not_eligible", "draft_sources_unsupported"]) expect(model).toContain(`"${code}"`);
  });
  it("idempotency_key_reused and revision_conflict are emitted by the commercial create/update", () => {
    const src = [read("src/backend/Hasm.Infrastructure/Commercial/CommercialDocumentService.cs")].join("\n");
    expect(src).toContain('"idempotency_key_reused"');
    expect(src).toContain('"revision_conflict"');
  });
});

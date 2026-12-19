import { describe, expect, it } from "vitest";
import { ApiError } from "../index";
import { ConflictBodyConsumedError, conflictRefFromResponse, errorFromResponse, isForbidden, isGated, parseConflictRef, toApiError } from "./errors";

const res = (status: number, body: string | null, headers: Record<string, string> = {}) => new Response(body, { status, headers: { "Content-Type": "application/json", ...headers } });

describe("LW-V4 error mapping", () => {
  it("preserves the server code and status exactly", () => {
    const e = toApiError(501, { error: "statement_source_store_not_configured" });
    expect(e).toBeInstanceOf(ApiError);
    expect([e.status, e.code]).toEqual([501, "statement_source_store_not_configured"]);
    expect(toApiError(403, { error: "forbidden" }).code).toBe("forbidden");
    expect(toApiError(409, { error: "mixed_base_currency" }).status).toBe(409);
  });

  it("keeps validation fields and the current revision, drops malformed fields", () => {
    const e = toApiError(400, { error: "validation_failed", fields: [{ field: "to", code: "invalid_range" }, { field: 1 }, "x"], currentRevision: 7 });
    expect(e.details.fields).toEqual([{ field: "to", code: "invalid_range" }]);
    expect(e.details.currentRevision).toBe(7);
    expect(toApiError(400, { error: "invalid_selection", fields: [] }).details.fields).toBeUndefined();
  });

  it("falls back to request_failed for a body without a usable code", () => {
    expect(toApiError(500, undefined).code).toBe("request_failed");
    expect(toApiError(500, { error: 42 }).code).toBe("request_failed");
    expect(toApiError(500, { error: "" }).code).toBe("request_failed");
    expect(toApiError(500, "text").code).toBe("request_failed");
  });

  it("reads Retry-After as seconds only when positive", () => {
    expect(toApiError(429, { error: "export_busy" }, "12").details.retryAfterSeconds).toBe(12);
    expect(toApiError(429, { error: "export_busy" }, "0").details.retryAfterSeconds).toBeUndefined();
    expect(toApiError(429, { error: "export_busy" }, "soon").details.retryAfterSeconds).toBeUndefined();
    expect(toApiError(429, { error: "export_busy" }, null).details.retryAfterSeconds).toBeUndefined();
  });

  it("maps a failed Response, JSON or not", async () => {
    const a = await errorFromResponse(res(429, JSON.stringify({ error: "export_rate_limited" }), { "Retry-After": "30" }));
    expect([a.status, a.code, a.details.retryAfterSeconds]).toEqual([429, "export_rate_limited", 30]);
    const b = await errorFromResponse(new Response("<html>", { status: 502 }));
    expect([b.status, b.code]).toEqual([502, "request_failed"]);
  });

  it("classifies gated and forbidden without treating them as success", () => {
    expect(isGated(new ApiError(501, "report_designer_not_enabled"))).toBe(true);
    expect(isGated(new ApiError(403, "forbidden"))).toBe(false);
    expect(isForbidden(new ApiError(403, "forbidden"))).toBe(true);
    expect(isForbidden(new Error("x"))).toBe(false);
  });
});

describe("C2 conflict references (R-1, R-4)", () => {
  const G = "11111111-2222-3333-4444-555555555555";
  it("reads the original import of a repeated file", () => {
    expect(parseConflictRef(409, { error: "statement_file_already_imported", importId: G, importedAtUtc: "2026-12-01T10:00:00.123+00:00" }))
      .toEqual({ kind: "statement_file_already_imported", importId: G, importedAtUtc: "2026-12-01T10:00:00.123+00:00" });
  });
  it("fails closed on a malformed import reference (both fields null, never a guessed value)", () => {
    for (const bad of [{ importId: "x", importedAtUtc: "2026-12-01T10:00:00Z" }, { importId: G, importedAtUtc: "yesterday" }, { importId: G }, { importId: 5, importedAtUtc: 7 }, { importId: G, importedAtUtc: "2026-13-45T10:00:00Z" }]) {
      expect(parseConflictRef(409, { error: "statement_file_already_imported", ...bad })).toEqual({ kind: "statement_file_already_imported", importId: null, importedAtUtc: null });
    }
  });
  it("reads the open session or null when absent or not a GUID", () => {
    expect(parseConflictRef(409, { error: "session_already_open", existingSessionId: G })).toEqual({ kind: "session_already_open", existingSessionId: G });
    expect(parseConflictRef(409, { error: "session_already_open" })).toEqual({ kind: "session_already_open", existingSessionId: null });
    expect(parseConflictRef(409, { error: "session_already_open", existingSessionId: "../x" })).toEqual({ kind: "session_already_open", existingSessionId: null });
  });
  it("ignores other statuses, codes and shapes", () => {
    expect(parseConflictRef(403, { error: "session_already_open", existingSessionId: G })).toBeNull();
    expect(parseConflictRef(409, { error: "revision_conflict" })).toBeNull();
    expect(parseConflictRef(409, null)).toBeNull();
    expect(parseConflictRef(409, [1])).toBeNull();
  });
  it("reads a Response without consuming it", async () => {
    const r = res(409, JSON.stringify({ error: "session_already_open", existingSessionId: G }));
    expect(await conflictRefFromResponse(r)).toEqual({ kind: "session_already_open", existingSessionId: G });
    expect((await errorFromResponse(r)).code).toBe("session_already_open");
    expect(await conflictRefFromResponse(res(409, "not json"))).toBeNull();
  });
  it("detects a consumed body: it THROWS instead of returning a silent null (call it before errorFromResponse)", async () => {
    const r = res(409, JSON.stringify({ error: "session_already_open", existingSessionId: G }));
    await errorFromResponse(r);
    await expect(conflictRefFromResponse(r)).rejects.toBeInstanceOf(ConflictBodyConsumedError);
    const r2 = res(409, JSON.stringify({ error: "session_already_open", existingSessionId: G }));
    await r2.text();
    await expect(conflictRefFromResponse(r2)).rejects.toMatchObject({ name: "ConflictBodyConsumedError", message: "conflict_body_consumed" });
  });
});

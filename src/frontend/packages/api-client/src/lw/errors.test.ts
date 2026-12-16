import { describe, expect, it } from "vitest";
import { ApiError } from "../index";
import { errorFromResponse, isForbidden, isGated, toApiError } from "./errors";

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

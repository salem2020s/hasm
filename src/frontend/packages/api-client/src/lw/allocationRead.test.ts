/// <reference types="node" />
import { readFileSync } from "node:fs";
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../index";
import { AllocationBuildError, AllocationShapeError, createAllocationReadAdapter, mapAllocationReadError, parseAllocationRecord } from "./allocationRead";

const D = "11111111-1111-4111-8111-111111111111";
const A = "22222222-2222-4222-8222-222222222222";
const rec = (o: Record<string, unknown> = {}) => ({ id: A, kind: "approval", direction: "receivable", sourceKind: "cash_voucher", voucherId: D, sourceDocumentId: null, targetDocumentId: D, partyId: D, currency: "USD", amount: "0.123456", refId: null, allocationId: null, reason: "r", actorId: null, createdAtUtc: "2026-12-01T10:00:00Z", remaining: "0.1", ...o });

describe("allocationRead adapter (C4 WP-C4-1)", () => {
  it("requests exactly the documented list path once and keeps amounts as strings", async () => {
    const get = vi.fn(async (_p: string, _s?: AbortSignal) => ({ documentId: D, partialScope: true, allocations: [rec({ amount: "0.2" }), rec({ amount: "123456789012345678.123456", remaining: null })] }));
    const out = await createAllocationReadAdapter(get).documentAllocations(D);
    expect(get).toHaveBeenCalledTimes(1);
    expect(get.mock.calls[0]![0]).toBe(`/api/v1/company/receivables/documents/${D}/allocations`);
    expect(out.partialScope).toBe(true);
    expect(out.allocations.map((r) => r.amount)).toEqual(["0.2", "123456789012345678.123456"]);
    expect(out.allocations.every((r) => typeof r.amount === "string")).toBe(true);
    expect(out.allocations[1]!.remaining).toBeNull();
  });
  it("keeps server order and adds no total or sort", async () => {
    const ids = ["33333333-3333-4333-8333-333333333333", A, D];
    const get = async () => ({ documentId: D, partialScope: false, allocations: ids.map((id) => rec({ id })) });
    expect((await createAllocationReadAdapter(get).documentAllocations(D)).allocations.map((r) => r.id)).toEqual(ids);
  });
  it("detail: one GET, record and state (null for un-allocation rows)", async () => {
    const get = vi.fn(async () => ({ record: rec({ kind: "unallocation_request" }), state: null }));
    const out = await createAllocationReadAdapter(get).allocationDetail(A);
    expect(get).toHaveBeenCalledWith(`/api/v1/company/receivables/allocations/${A}`, undefined);
    expect(out.state).toBeNull();
    const active = await createAllocationReadAdapter(async () => ({ record: rec(), state: "active" })).allocationDetail(A);
    expect(active.state).toBe("active");
  });
  it("refuses non-GUID ids before any request (no path injection)", async () => {
    const get = vi.fn(async () => ({}));
    const ad = createAllocationReadAdapter(get);
    for (const bad of ["", "abc", `${D}/../x`, `${D}?x=1`, "%2e%2e", `${D} `]) {
      await expect(ad.documentAllocations(bad)).rejects.toBeInstanceOf(AllocationBuildError);
      await expect(ad.allocationDetail(bad)).rejects.toBeInstanceOf(AllocationBuildError);
    }
    expect(get).not.toHaveBeenCalled();
  });
  it("passes the abort signal to the transport", async () => {
    const get = vi.fn(async (_p: string, _s?: AbortSignal) => ({ documentId: D, partialScope: false, allocations: [] }));
    const c = new AbortController();
    await createAllocationReadAdapter(get).documentAllocations(D, c.signal);
    expect(get.mock.calls[0]![1]).toBe(c.signal);
  });
  it("an unexpected body is a shape error, never an empty list", async () => {
    const ad = (b: unknown) => createAllocationReadAdapter(async () => b);
    for (const b of [null, [], {}, { documentId: D, partialScope: "yes", allocations: [] }, { documentId: D, partialScope: false }, { documentId: D, partialScope: false, allocations: "x" }]) await expect(ad(b).documentAllocations(D), JSON.stringify(b)).rejects.toBeInstanceOf(AllocationShapeError);
    await expect(ad({ record: null, state: "active" }).allocationDetail(A)).rejects.toBeInstanceOf(AllocationShapeError);
    await expect(ad(5).allocationDetail(A)).rejects.toBeInstanceOf(AllocationShapeError);
  });
  it("a JSON number amount is refused (its digits are already lost), never converted", () => {
    expect(() => parseAllocationRecord(rec({ amount: 0.1 }))).toThrow(AllocationShapeError);
    expect(() => parseAllocationRecord(rec({ remaining: 5 }))).toThrow(AllocationShapeError);
    expect(() => parseAllocationRecord(rec({ currency: null }))).toThrow(AllocationShapeError);
  });
  it("server ApiErrors propagate from the transport unchanged", async () => {
    const e = new ApiError(403, "forbidden");
    await expect(createAllocationReadAdapter(async () => { throw e; }).documentAllocations(D)).rejects.toBe(e);
  });
});

describe("mapAllocationReadError (DS-17 section 4)", () => {
  it("maps each documented answer to its own state", () => {
    expect(mapAllocationReadError(new ApiError(401, "unauthorized"))).toEqual({ kind: "session" });
    expect(mapAllocationReadError(new ApiError(403, "forbidden"))).toEqual({ kind: "denied" });
    expect(mapAllocationReadError(new ApiError(404, "not_found"))).toEqual({ kind: "not_available" });
    expect(mapAllocationReadError(new ApiError(404, "allocation_source_not_found"))).toEqual({ kind: "not_available" });
    expect(mapAllocationReadError(new ApiError(409, "allocation_voucher_party_missing"))).toEqual({ kind: "voucher_party_missing" });
    expect(mapAllocationReadError(new ApiError(400, "validation_failed", { fields: [{ field: "documentId", code: "invalid" }] }))).toEqual({ kind: "validation", fields: [{ field: "documentId", code: "invalid" }] });
    expect(mapAllocationReadError(new ApiError(501, "allocation_writes_not_enabled"))).toEqual({ kind: "gated", code: "allocation_writes_not_enabled" });
    expect(mapAllocationReadError(new ApiError(503, "x"))).toEqual({ kind: "error", code: "x", status: 503 });
  });
  it("an unlisted 409 or 400 is a generic error with its code, never success or a guessed state", () => {
    expect(mapAllocationReadError(new ApiError(409, "other"))).toEqual({ kind: "error", code: "other", status: 409 });
    expect(mapAllocationReadError(new ApiError(400, "weird"))).toEqual({ kind: "error", code: "weird", status: 400 });
  });
  it("shape and network failures are errors with status 0", () => {
    expect(mapAllocationReadError(new AllocationShapeError("x"))).toEqual({ kind: "error", code: "response_shape", status: 0 });
    expect(mapAllocationReadError(new TypeError("fetch failed"))).toEqual({ kind: "error", code: "request_failed", status: 0 });
  });
});

describe("source hygiene", () => {
  const src = readFileSync(new URL("./allocationRead.ts", import.meta.url), "utf8").split("\n").filter((l) => !/^\s*(\*|\/\*|\/\/)/.test(l)).join("\n");
  it("has no write method, no suggestion route, no number conversion and no direct network call", () => {
    expect(src).not.toMatch(/\b(POST|PUT|PATCH|DELETE)\b/);
    expect(src).not.toMatch(/allocation-suggestion/);
    expect(src).not.toMatch(/\b(Number|parseFloat|parseInt)\s*\(|\bunary\b|\+\s*[a-z]+\.(amount|remaining)/);
    expect(src).not.toMatch(/\bfetch\s*\(|XMLHttpRequest|Authorization|X-Hasm-Request/);
  });
});

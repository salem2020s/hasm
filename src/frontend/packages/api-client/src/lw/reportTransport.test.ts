import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../index";
import { createReportTransport, type ReportSource } from "./reportTransport";
import { STATEMENT_MAX_BYTES, createUploadTransport } from "./uploadTransport";

const G = "11111111-2222-3333-4444-555555555555";
function fakeSource(answer: unknown = { ok: true }) {
  const getJson = vi.fn(async (_path: string): Promise<unknown> => answer);
  const download = vi.fn(async (_path: string, _accept?: string) => new Blob(["a"]));
  const source: ReportSource = { getJson: getJson as unknown as ReportSource["getJson"], download };
  return Object.assign(source, { getJson, download });
}
const code = async (p: Promise<unknown>) => { try { await p; } catch (e) { return e instanceof ApiError ? `${e.status} ${e.code}` : `other ${String(e)}`; } return "resolved"; };

describe("LW-V4 report transport (fake authenticated source)", () => {
  it("forwards a documented route to the authenticated client unchanged", async () => {
    const src = fakeSource({ items: [] });
    const t = createReportTransport(src);
    await expect(t.getJson("/api/v1/company/reports/tax-report?from=2026-01-01&to=2026-01-31")).resolves.toEqual({ items: [] });
    expect(src.getJson).toHaveBeenCalledWith("/api/v1/company/reports/tax-report?from=2026-01-01&to=2026-01-31");
  });

  it("refuses an undocumented route or key with 400 path_not_allowed BEFORE any call", async () => {
    const src = fakeSource();
    const t = createReportTransport(src);
    expect(await code(t.getJson("/api/v1/company/journal"))).toBe("400 path_not_allowed");
    expect(await code(t.getJson("/api/v1/aggregation/trial-balance?from=a&to=b&companyId=x"))).toBe("400 path_not_allowed");
    expect(await code(t.getJson("/api/v1/admin/users"))).toBe("400 path_not_allowed");
    expect(await code(t.download("/api/v1/company/cheques/report?format=csv&secret=1"))).toBe("400 path_not_allowed");
    expect(src.getJson).not.toHaveBeenCalled();
    expect(src.download).not.toHaveBeenCalled();
  });

  it("downloads with the Accept type of the requested format and refuses downloads of JSON-only routes", async () => {
    const src = fakeSource();
    const t = createReportTransport(src);
    await t.download("/api/v1/company/cheques/report?format=xlsx&lang=ar");
    expect(src.download).toHaveBeenCalledWith("/api/v1/company/cheques/report?format=xlsx&lang=ar", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    await t.download("/api/v1/company/stock-balances/valuation?format=pdf");
    expect(src.download).toHaveBeenLastCalledWith("/api/v1/company/stock-balances/valuation?format=pdf", "application/pdf");
    expect(await code(t.download("/api/v1/company/report-designer/designs"))).toBe("400 path_not_allowed");
    expect(await code(t.getJson("/api/v1/company/cheques/report?format=csv"))).toBe("400 path_not_allowed");
  });

  it("passes server refusals through unchanged (403, 501, 409 are never turned into data)", async () => {
    for (const [status, c] of [[403, "forbidden"], [501, "report_designer_not_enabled"], [409, "company_not_selected"]] as const) {
      const src: ReportSource = { getJson: (async () => { throw new ApiError(status, c); }) as ReportSource["getJson"], download: async () => new Blob() };
      expect(await code(createReportTransport(src).getJson("/api/v1/company/report-designer/designs"))).toBe(`${status} ${c}`);
    }
  });
});

describe("LW-V4 upload transport (fake fetch)", () => {
  const path = `/api/v1/company/bank-reconciliation/accounts/${G}/statements`;
  const okFetch = (status = 201, body: unknown = { importId: "i1", created: 2 }) => vi.fn(async (..._a: Parameters<typeof fetch>) => new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } }));

  it("sends the raw CSV with text/csv, the anti-CSRF header and the cookie (web), and keeps the status", async () => {
    const f = okFetch(201);
    const file = new Blob(["date,amount\n2026-01-01,1.00\n"], { type: "text/csv" });
    const r = await createUploadTransport({ baseUrl: "https://api.test/", fetchImpl: f }).postCsv(path, file);
    expect(r).toEqual({ status: 201, body: { importId: "i1", created: 2 } });
    const [url, init] = f.mock.calls[0]!;
    expect(url).toBe(`https://api.test${path}`);
    expect(init?.method).toBe("POST");
    expect(init?.credentials).toBe("include");
    expect(init?.body).toBe(file);
    expect(init?.headers).toMatchObject({ "Content-Type": "text/csv", "X-Hasm-Request": "1" });
    expect((init?.headers as Record<string, string>)["Authorization"]).toBeUndefined();
  });

  it("distinguishes 200 (all duplicates) from 201", async () => {
    const r = await createUploadTransport({ baseUrl: "", fetchImpl: okFetch(200, { created: 0, duplicates: 3 }) }).postCsv(path, new Blob(["x"]));
    expect(r.status).toBe(200);
  });

  it("desktop sends the in-memory bearer and omits credentials", async () => {
    const f = okFetch();
    await createUploadTransport({ baseUrl: "", fetchImpl: f, client: "desktop", bearer: () => "tok" }).postCsv(path, new Blob(["x"]));
    const init = f.mock.calls[0]![1]!;
    expect(init.credentials).toBe("omit");
    expect((init.headers as Record<string, string>)["Authorization"]).toBe("Bearer tok");
  });

  it("refuses a file over 10 MiB and any other path before sending", async () => {
    const f = okFetch();
    const t = createUploadTransport({ baseUrl: "", fetchImpl: f });
    const big = { size: STATEMENT_MAX_BYTES + 1 } as Blob;
    expect(await code(t.postCsv(path, big))).toBe("413 payload_too_large");
    expect(await code(t.postCsv("/api/v1/company/imports", new Blob(["x"])))).toBe("400 path_not_allowed");
    expect(await code(t.postCsv(`/api/v1/company/bank-reconciliation/accounts/${G}/statements?x=1`, new Blob(["x"])))).toBe("400 path_not_allowed");
    expect(await code(t.postCsv("/api/v1/company/bank-reconciliation/accounts/------------------------------------/statements", new Blob(["x"])))).toBe("400 path_not_allowed");
    expect(f).not.toHaveBeenCalled();
  });

  it("maps every refusal with the server code and calls onUnauthenticated on 401 only", async () => {
    for (const [status, c] of [[409, "statement_file_already_imported"], [413, "payload_too_large"], [415, "unsupported_media_type"], [501, "statement_source_store_not_configured"], [403, "forbidden"]] as const) {
      const onUnauthenticated = vi.fn();
      const t = createUploadTransport({ baseUrl: "", fetchImpl: okFetch(status, { error: c }), onUnauthenticated });
      expect(await code(t.postCsv(path, new Blob(["x"])))).toBe(`${status} ${c}`);
      expect(onUnauthenticated).not.toHaveBeenCalled();
    }
    const onUnauthenticated = vi.fn();
    expect(await code(createUploadTransport({ baseUrl: "", fetchImpl: okFetch(401, { error: "unauthenticated" }), onUnauthenticated }).postCsv(path, new Blob(["x"])))).toBe("401 unauthenticated");
    expect(onUnauthenticated).toHaveBeenCalledTimes(1);
  });
});

/// <reference types="node" />
import { readFileSync } from "node:fs";
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../../index";
import { fakeTransport, ID } from "./fakeTransport.testutil";
import { createReportDesignAdapter, isDesignerRefusal, type ReportDesignInput } from "./reportDesigns";
import { OpsBuildError } from "./transport";

const R = "/api/v1/company/report-designer";
const design: ReportDesignInput = { schemaVersion: 1, baseDefinitionId: "trial-balance", nameAr: "ت", nameEn: "T", columns: [{ key: "debit", subtotal: true }] };
const kind = async (p: Promise<unknown>) => { try { await p; } catch (e) { return e instanceof OpsBuildError ? `build ${e.reason} ${e.field}` : e instanceof ApiError ? `${e.status} ${e.code}` : `other ${String(e)}`; } return "resolved"; };

describe("report designer adapter", () => {
  it("builds the eight JSON routes with the contract methods, paths, bodies and If-Match", async () => {
    const t = fakeTransport({});
    const a = createReportDesignAdapter(t);
    await a.definitions(); await a.listDesigns(); await a.getDesign(ID); await a.getDesign(ID, 3);
    await a.createDesign(design); await a.newVersion(ID, 4, design); await a.share(ID, 5, true); await a.disable(ID, 6, false); await a.run(ID); await a.run(ID, { version: 2, filters: { from: "2026-01-01", detail: true } });
    const calls = t.calls.map((c) => `${c.method} ${c.path}${c.ifMatch !== undefined ? ` if-match ${c.ifMatch}` : ""}`);
    expect(calls).toEqual([
      `GET ${R}/definitions`, `GET ${R}/designs`, `GET ${R}/designs/${ID}`, `GET ${R}/designs/${ID}?version=3`, `POST ${R}/designs`, `POST ${R}/designs/${ID}/versions if-match 4`,
      `POST ${R}/designs/${ID}/share if-match 5`, `POST ${R}/designs/${ID}/disable if-match 6`, `POST ${R}/designs/${ID}/run`, `POST ${R}/designs/${ID}/run`,
    ]);
    expect(t.calls[6]!.body).toEqual({ shared: true });
    expect(t.calls[7]!.body).toEqual({ disabled: false });
    expect(t.calls[8]!.body).toBeUndefined();
    expect(t.calls[9]!.body).toEqual({ version: 2, filters: { from: "2026-01-01", detail: true } });
  });
  it("keeps every served cell exactly: no Number conversion (0.1, 0.2, 0.123456 stay strings)", async () => {
    const served = { rows: [{ kind: "detail", level: 0, cells: ["0.1", "0.2", "0.123456", null, true, { ar: "أ", en: "a" }] }] };
    const out = await createReportDesignAdapter(fakeTransport(served)).run(ID) as unknown as typeof served;
    expect(out.rows[0]!.cells).toEqual(["0.1", "0.2", "0.123456", null, true, { ar: "أ", en: "a" }]);
    const src = readFileSync(new URL("./reportDesigns.ts", import.meta.url), "utf8");
    expect(src).not.toMatch(/Number\(|parseFloat|parseInt|\bunary \+/);
  });
  it("export is a DESCRIPTOR only: nothing is sent, the path carries format, lang and columns", () => {
    const t = fakeTransport({});
    const req = createReportDesignAdapter(t).exportRequest(ID, { format: "xlsx", lang: "ar", columns: ["a b", "c"] }, { version: 2 });
    expect(req).toEqual({ method: "POST", path: `${R}/designs/${ID}/export?format=xlsx&lang=ar&columns=a%20b,c`, body: { version: 2 } });
    expect(t.calls).toHaveLength(0);
    expect(() => createReportDesignAdapter(t).exportRequest(ID, { format: "docx" as never })).toThrow(OpsBuildError);
    expect(() => createReportDesignAdapter(t).exportRequest(ID, { format: "csv", lang: "fr" as never })).toThrow(OpsBuildError);
    expect(() => createReportDesignAdapter(t).exportRequest("x", { format: "csv" })).toThrow(OpsBuildError);
  });
  it("blocks a missing or invalid If-Match, a bad id, an oversized body and bad flags before anything is sent", async () => {
    const t = fakeTransport({});
    const a = createReportDesignAdapter(t);
    expect(await kind(a.newVersion(ID, -1, design))).toBe("build invalid_revision If-Match");
    expect(await kind(a.newVersion(ID, undefined as never, design))).toBe("build invalid_revision If-Match");
    expect(await kind(a.share(ID, 1.5, true))).toBe("build invalid_revision If-Match");
    expect(await kind(a.share("not-a-guid", 1, true))).toBe("build invalid_guid id");
    expect(await kind(a.disable(ID, 1, "yes" as never))).toBe("build invalid_field disabled");
    expect(await kind(a.getDesign(ID, 0))).toBe("build invalid_field version");
    expect(await kind(a.run(ID, { version: 1.2 }))).toBe("build invalid_field version");
    const big = { ...design, nameEn: "x".repeat(70_000) };
    expect(await kind(a.createDesign(big))).toBe("build invalid_field design");
    expect(await kind(a.createDesign([] as never))).toBe("build invalid_field design");
    expect(await kind(a.run(ID, { filters: { f: "x".repeat(17_000) } }))).toBe("build invalid_field body");
    expect(t.calls).toHaveLength(0);
  });
  it("counts the body in BYTES (Arabic text is two bytes per letter)", async () => {
    const t = fakeTransport({});
    const nearLimit = { ...design, nameAr: "ع".repeat(35_100) };
    expect(await kind(createReportDesignAdapter(t).createDesign(nearLimit))).toBe("build invalid_field design");
    expect(await kind(createReportDesignAdapter(t).createDesign({ ...design, nameAr: "ع".repeat(1000) }))).toBe("resolved");
  });
  it("passes server refusals through unchanged (400, 403, 404, 412, 413, 428, 429, 501)", async () => {
    for (const [status, code] of [[400, "design_unknown_column"], [403, "forbidden"], [404, "design_not_found"], [412, "revision_conflict"], [413, "payload_too_large"], [428, "precondition_required"], [429, "export_busy"], [501, "report_designer_not_enabled"]] as const) {
      const a = createReportDesignAdapter(fakeTransport(new ApiError(status, code)));
      expect(await kind(a.run(ID)), `${status}`).toBe(`${status} ${code}`);
      expect(isDesignerRefusal(code)).toBe(true);
    }
    expect(isDesignerRefusal("formula_syntax")).toBe(true);
    expect(isDesignerRefusal("formula_x1")).toBe(false);
    expect(isDesignerRefusal("made_up")).toBe(false);
  });
  it("an aborted signal sends nothing", async () => {
    const t = fakeTransport({}); const ac = new AbortController(); ac.abort();
    await expect(createReportDesignAdapter(t).listDesigns({ signal: ac.signal })).rejects.toBeDefined();
    expect(t.calls).toHaveLength(0);
  });
  it("the file names no route outside section 1A (grep test)", () => {
    const src = readFileSync(new URL("./reportDesigns.ts", import.meta.url), "utf8");
    const lines = src.split("\n").filter((l) => l.includes("${BASE}"));
    const paths = lines.map((l) => /\$\{BASE\}\/(.*?)`, /.exec(l)![1]!.replace(/\$\{guid\(id, "id"\)\}/g, "{id}").replace(/\$\{version === undefined \? "" : `\?version=\$\{version\}`\}/, "[?version]").replace(/\$\{params\.join\("&"\)\}/, "{params}"));
    const allowed = new Set(["definitions", "designs", "designs/{id}[?version]", "designs/{id}/versions", "designs/{id}/share", "designs/{id}/disable", "designs/{id}/run", "designs/{id}/export?{params}"]);
    expect(paths.length).toBe(9);
    for (const p of paths) expect(allowed.has(p), p).toBe(true);
    expect(src).not.toMatch(/fetch\(|XMLHttpRequest/);
    void vi;
  });
});

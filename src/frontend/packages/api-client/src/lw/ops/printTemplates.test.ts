import { describe, expect, it } from "vitest";
import { createPrintTemplateAdapter, PRINT_BODY_MAX_CHARS } from "./printTemplates";
import { fakeTransport, ID, refusal } from "./fakeTransport.testutil";
import { isAbort, opsGate } from "./transport";

const T = "/api/v1/company/print/templates";
const body = { v: 1, nodes: [] };

describe("print template adapter", () => {
  it("creates a template with only the documented fields", async () => {
    const t = fakeTransport({ id: ID, revision: 1 });
    await createPrintTemplateAdapter(t).create({ code: "inv", documentType: "sales_invoice", paper: "a4", nameEn: "Invoice" });
    expect(t.calls[0]).toMatchObject({ method: "POST", path: T, body: { code: "inv", documentType: "sales_invoice", paper: "a4", nameEn: "Invoice" } });
    expect(Object.keys(t.calls[0]!.body as object).sort()).toEqual(["code", "documentType", "nameEn", "paper"]);
  });

  it("refuses an unknown paper and a non-object or oversized body before sending", async () => {
    const t = fakeTransport();
    const a = createPrintTemplateAdapter(t);
    await expect(a.create({ code: "x", documentType: "d", paper: "letter" as never })).rejects.toMatchObject({ field: "paper" });
    await expect(a.check(ID, [] as never)).rejects.toMatchObject({ field: "body" });
    await expect(a.publish(ID, { v: "x".repeat(PRINT_BODY_MAX_CHARS) })).rejects.toMatchObject({ field: "body" });
    await expect(a.getVersion(ID, 0)).rejects.toMatchObject({ field: "version" });
    expect(t.calls).toHaveLength(0);
  });

  it("checks and publishes the body wrapped as {body}", async () => {
    const t = fakeTransport({ valid: true, issues: [] }, { templateId: ID, version: 2 });
    const a = createPrintTemplateAdapter(t);
    expect((await a.check(ID, body)).valid).toBe(true);
    await a.publish(ID, body);
    expect(t.calls[0]).toMatchObject({ path: `${T}/${ID}/check`, body: { body } });
    expect(t.calls[1]).toMatchObject({ path: `${T}/${ID}/versions`, body: { body } });
  });

  it("retires and reactivates with If-Match and no body; reads a version", async () => {
    const t = fakeTransport({}, {}, { version: 3 });
    const a = createPrintTemplateAdapter(t);
    await a.retire(ID, 4);
    await a.reactivate(ID, 5);
    await a.getVersion(ID, 3);
    expect(t.calls[0]).toMatchObject({ method: "POST", path: `${T}/${ID}/retire`, ifMatch: 4 });
    expect(t.calls[1]).toMatchObject({ path: `${T}/${ID}/reactivate`, ifMatch: 5 });
    expect("body" in t.calls[0]!).toBe(false);
    expect(t.calls[2]).toMatchObject({ method: "GET", path: `${T}/${ID}/versions/3` });
    await expect(a.retire(ID, -2)).rejects.toMatchObject({ reason: "invalid_revision" });
  });

  it("passes 4xx refusals with fields and the stale revision", async () => {
    const t = fakeTransport(refusal(409, "print_template_inactive"), refusal(412, "revision_conflict"), refusal(400, "template_invalid", [{ field: "body", code: "x" }]), refusal(428, "precondition_required"));
    const a = createPrintTemplateAdapter(t);
    await expect(a.publish(ID, body)).rejects.toMatchObject({ status: 409, code: "print_template_inactive" });
    await expect(a.retire(ID, 1)).rejects.toMatchObject({ status: 412, code: "revision_conflict" });
    await expect(a.publish(ID, body)).rejects.toMatchObject({ status: 400, details: { fields: [{ field: "body", code: "x" }] } });
    await expect(a.reactivate(ID, 1)).rejects.toMatchObject({ status: 428 });
  });

  it("surfaces 501 print_not_enabled", async () => {
    const t = fakeTransport(refusal(501, "print_not_enabled"));
    expect(opsGate(await createPrintTemplateAdapter(t).check(ID, body).catch((e) => e))).toBe("print_not_enabled");
  });

  it("forwards abort and never sends after it", async () => {
    const t = fakeTransport({});
    const a = createPrintTemplateAdapter(t);
    const c = new AbortController();
    c.abort();
    expect(isAbort(await a.publish(ID, body, { signal: c.signal }).catch((e) => e))).toBe(true);
    expect(t.calls).toHaveLength(0);
  });
});

import { describe, expect, it } from "vitest";
import { createRecurringAdapter } from "./recurring";
import { fakeTransport, ID, refusal } from "./fakeTransport.testutil";
import { isAbort, opsGate } from "./transport";

const R = "/api/v1/company/recurring";
const rule = { unit: "month" as const, every: 1, start: "2026-01-31" };

describe("recurring adapter", () => {
  it("previews with the rule and optional window and cap", async () => {
    const t = fakeTransport({ today: "2026-12-17", truncated: false, cycles: [{ cycleIndex: 1, cycleDate: "2026-02-28", disposition: "due" }] });
    const r = await createRecurringAdapter(t).preview(ID, { rule: { ...rule, end: null }, timeZoneId: "Asia/Riyadh", catchUpWindowDays: 30, maxCycles: 12 });
    expect(r.cycles[0]!.disposition).toBe("due");
    expect(t.calls[0]).toEqual({ method: "POST", path: `${R}/templates/${ID}/preview`, body: { rule: { ...rule, end: null }, timeZoneId: "Asia/Riyadh", catchUpWindowDays: 30, maxCycles: 12 }, signal: undefined });
  });

  it("omits optional fields that were not given", async () => {
    const t = fakeTransport({});
    await createRecurringAdapter(t).preview(ID, { rule, timeZoneId: "UTC" });
    expect(t.calls[0]!.body).toEqual({ rule, timeZoneId: "UTC" });
  });

  it("refuses by the source's bounds before sending", async () => {
    const t = fakeTransport();
    const a = createRecurringAdapter(t);
    const ok = { rule, timeZoneId: "UTC" };
    await expect(a.preview(ID, { ...ok, rule: { ...rule, unit: "decade" as never } })).rejects.toMatchObject({ field: "rule.unit" });
    await expect(a.preview(ID, { ...ok, rule: { ...rule, every: 1.5 } })).rejects.toMatchObject({ field: "rule.every" });
    await expect(a.preview(ID, { ...ok, rule: { ...rule, start: "2026-1-1" } })).rejects.toMatchObject({ field: "rule.start" });
    await expect(a.preview(ID, { ...ok, rule: { ...rule, end: "x" } })).rejects.toMatchObject({ field: "rule.end" });
    await expect(a.preview(ID, { ...ok, timeZoneId: " " })).rejects.toMatchObject({ field: "timeZoneId" });
    await expect(a.preview(ID, { ...ok, timeZoneId: "z".repeat(65) })).rejects.toMatchObject({ field: "timeZoneId" });
    await expect(a.preview(ID, { ...ok, catchUpWindowDays: 3661 })).rejects.toMatchObject({ field: "catchUpWindowDays" });
    await expect(a.preview(ID, { ...ok, maxCycles: 0 })).rejects.toMatchObject({ field: "maxCycles" });
    await expect(a.preview(ID, { ...ok, maxCycles: 1001 })).rejects.toMatchObject({ field: "maxCycles" });
    expect(t.calls).toHaveLength(0);
  });

  it("passes the 400 field refusals of the server", async () => {
    const t = fakeTransport(refusal(400, "invalid_request", [{ field: "timeZoneId", code: "invalid_time_zone" }]), refusal(403, "forbidden"));
    const a = createRecurringAdapter(t);
    await expect(a.preview(ID, { rule, timeZoneId: "Mars/Base" })).rejects.toMatchObject({ status: 400, details: { fields: [{ field: "timeZoneId", code: "invalid_time_zone" }] } });
    await expect(a.preview(ID, { rule, timeZoneId: "UTC" })).rejects.toMatchObject({ status: 403, code: "forbidden" });
  });

  it("retry is a body-less POST that is gated 501 recurring_retry_not_available", async () => {
    const t = fakeTransport(refusal(501, "recurring_retry_not_available"), refusal(501, "recurring_not_enabled"), refusal(403, "forbidden"));
    const a = createRecurringAdapter(t);
    const e = await a.retryRun(ID).catch((x) => x);
    expect(opsGate(e)).toBe("recurring_retry_not_available");
    expect(t.calls[0]).toEqual({ method: "POST", path: `${R}/runs/${ID}/retry`, signal: undefined });
    expect(opsGate(await a.retryRun(ID).catch((x) => x))).toBe("recurring_not_enabled");
    await expect(a.retryRun(ID)).rejects.toMatchObject({ status: 403 });
    await expect(a.retryRun("bad")).rejects.toMatchObject({ reason: "invalid_guid" });
  });

  it("forwards abort and never sends after it", async () => {
    const t = fakeTransport({});
    const a = createRecurringAdapter(t);
    const c = new AbortController();
    c.abort();
    expect(isAbort(await a.preview(ID, { rule, timeZoneId: "UTC" }, { signal: c.signal }).catch((e) => e))).toBe(true);
    expect(isAbort(await a.retryRun(ID, { signal: c.signal }).catch((e) => e))).toBe(true);
    expect(t.calls).toHaveLength(0);
  });
});

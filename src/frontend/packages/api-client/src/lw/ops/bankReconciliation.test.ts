import { describe, expect, it } from "vitest";
import { ApiError } from "../../index";
import { createBankReconciliationAdapter } from "./bankReconciliation";
import { fakeTransport, ID, ID2, refusal } from "./fakeTransport.testutil";
import { OpsBuildError, isAbort, opsGate } from "./transport";

const B = "/api/v1/company/bank-reconciliation";

describe("bank reconciliation adapter", () => {
  it("opens a session without a body", async () => {
    const t = fakeTransport({ id: ID2, state: "open", revision: 0 });
    const s = await createBankReconciliationAdapter(t).openSession(ID);
    expect(s.state).toBe("open");
    expect(t.calls).toEqual([{ method: "POST", path: `${B}/accounts/${ID}/sessions`, signal: undefined }]);
    expect("body" in t.calls[0]!).toBe(false);
  });

  it("matches with the exact three body fields", async () => {
    const t = fakeTransport({ id: ID2, matchedAmount: 12.5 });
    await createBankReconciliationAdapter(t).match(ID, { statementLineId: ID2, journalLineId: ID, amount: 12.5 });
    expect(t.calls[0]).toMatchObject({ method: "POST", path: `${B}/sessions/${ID}/matches`, body: { statementLineId: ID2, journalLineId: ID, amount: 12.5 } });
  });

  it("refuses by shape before sending: bad guid, amount rules of the manager", async () => {
    const t = fakeTransport();
    const a = createBankReconciliationAdapter(t);
    await expect(a.openSession("nope")).rejects.toBeInstanceOf(OpsBuildError);
    await expect(a.openSession("00000000-0000-0000-0000-000000000000")).rejects.toMatchObject({ reason: "invalid_guid" });
    const base = { statementLineId: ID2, journalLineId: ID };
    for (const amount of [0, -1, 1.23456, 1e16, NaN, Infinity, 1e-7]) await expect(a.match(ID, { ...base, amount })).rejects.toMatchObject({ reason: "invalid_field", field: "amount" });
    await expect(a.match(ID, { ...base, amount: 1.2345 })).resolves.toBeDefined();
    expect(t.calls).toHaveLength(1);
  });

  it("review sends If-Match and no body; a missing or malformed revision is refused locally", async () => {
    const t = fakeTransport({ session: { state: "reviewed" }, newFlags: 0, openFlags: 0 });
    const a = createBankReconciliationAdapter(t);
    await a.review(ID, 3);
    expect(t.calls[0]).toMatchObject({ method: "POST", path: `${B}/sessions/${ID}/review`, ifMatch: 3 });
    expect("body" in t.calls[0]!).toBe(false);
    await expect(a.review(ID, -1)).rejects.toMatchObject({ reason: "invalid_revision" });
    await expect(a.review(ID, 1.5)).rejects.toMatchObject({ reason: "invalid_revision" });
    expect(t.calls).toHaveLength(1);
  });

  it("voids a match and acknowledges a flag with a trimmed note of 1..500 characters", async () => {
    const t = fakeTransport({}, {});
    const a = createBankReconciliationAdapter(t);
    await a.voidMatch(ID);
    await a.acknowledgeFlag(ID2, "  checked  ");
    expect(t.calls[0]).toMatchObject({ path: `${B}/matches/${ID}/void` });
    expect(t.calls[1]).toMatchObject({ path: `${B}/flags/${ID2}/acknowledge`, body: { note: "checked" } });
    await expect(a.acknowledgeFlag(ID2, "   ")).rejects.toMatchObject({ field: "note" });
    await expect(a.acknowledgeFlag(ID2, "x".repeat(501))).rejects.toMatchObject({ field: "note" });
    await expect(a.acknowledgeFlag(ID2, "x".repeat(500))).resolves.toBeDefined();
  });

  it("passes 4xx refusals through with the server code", async () => {
    const t = fakeTransport(refusal(409, "reviewer_not_independent"), refusal(412, "revision_conflict"), refusal(403, "forbidden"), refusal(409, "session_reviewed"));
    const a = createBankReconciliationAdapter(t);
    await expect(a.review(ID, 1)).rejects.toMatchObject({ status: 409, code: "reviewer_not_independent" });
    await expect(a.review(ID, 1)).rejects.toMatchObject({ status: 412, code: "revision_conflict" });
    await expect(a.openSession(ID)).rejects.toMatchObject({ status: 403, code: "forbidden" });
    await expect(a.voidMatch(ID)).rejects.toBeInstanceOf(ApiError);
  });

  it("surfaces the 501 gate as a recognised gate code", async () => {
    const t = fakeTransport(refusal(501, "reconciliation_not_enabled"), refusal(501, "something_else"));
    const a = createBankReconciliationAdapter(t);
    const e1 = await a.openSession(ID).catch((e) => e);
    expect(opsGate(e1)).toBe("reconciliation_not_enabled");
    expect(opsGate(await a.openSession(ID).catch((e) => e))).toBeNull();
  });

  it("forwards the abort signal and never sends when already aborted", async () => {
    const t = fakeTransport({});
    const a = createBankReconciliationAdapter(t);
    const c = new AbortController();
    await a.openSession(ID, { signal: c.signal });
    expect(t.calls[0]!.signal).toBe(c.signal);
    c.abort();
    const e = await a.voidMatch(ID, { signal: c.signal }).catch((x) => x);
    expect(isAbort(e)).toBe(true);
    expect(t.calls).toHaveLength(1);
  });
});

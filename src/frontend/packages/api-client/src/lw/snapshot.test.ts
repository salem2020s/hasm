import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../index";
import { SnapshotShapeError, createSnapshotReader, isWorkbenchReadPath, parseReport, type SnapshotSource } from "./snapshot";

const A = "11111111-2222-3333-4444-555555555555";
const S = "99999999-2222-3333-4444-555555555555";
const U = "aaaaaaaa-2222-3333-4444-555555555555";
const C = "/api/v1/company/bank-reconciliation";

const sessionBody = (state = "open", revision = 3) => ({ id: S, bankAccountId: A, state, isOpen: state === "open", openedBy: U, openedAtUtc: "2026-12-01T10:00:00Z", reviewedBy: null, closedBy: null, closedAtUtc: null, revision });
const flag = { id: "f1", matchId: "m1", sessionId: S, journalLineId: "j1", isOpen: true, recordedBy: U, recordedAtUtc: "2026-12-02T10:00:00Z", reviewedBy: null, reviewedAtUtc: null, reviewNote: null };
const reportBody = (state = "open") => ({
  bankAccountId: A, sessionId: S, sessionState: state, sessionIsOpen: state === "open", matchesIncluded: true,
  currencies: [{ currency: "USD", unmatchedStatementNet: "0.1", unmatchedLedgerNet: "0.2", difference: "-0.1", unmatchedStatementLines: 1, unmatchedLedgerLines: 1, isFullyMatched: false,
    statementLines: [{ id: "s1", date: "2026-01-31", amount: "-250.00", remainingAmount: "-250.00", reference: "Rent" }, { id: "s2", date: "2026-02-01", amount: "1200.000000", remainingAmount: "1200.000000", reference: null }],
    ledgerLines: [{ id: "l1", date: "2026-01-31", remainingAmount: "-250", reference: null }] }],
  openFlags: [flag], matches: [{ id: "m1", statementLineId: "s1", journalLineId: "j1", matchedAmount: "100.0000", matchedAtUtc: "2026-12-02T10:00:00Z", statementLineDate: "2026-01-31", statementLineReference: "Rent", journalLineDate: "2026-02-01", journalLineReference: "JE-7" }],
});

function source(handler: (path: string) => unknown) {
  const calls: string[] = [];
  const getJson = vi.fn(async (path: string) => { calls.push(path); const r = handler(path); if (r instanceof Error) throw r; return r; });
  return { src: { getJson: getJson as unknown as SnapshotSource["getJson"] }, calls };
}
const standard = (path: string) => path.includes("/sessions/") ? sessionBody() : path.includes("/report") ? reportBody() : path.includes("/flags") ? { items: [flag], total: 1 } : new Error("unexpected " + path);

describe("snapshot reader", () => {
  it("reads the session first, then the report, and keeps every figure as the served string", async () => {
    const { src, calls } = source(standard);
    const snap = await createSnapshotReader(src, () => 42).read(A, S);
    expect(calls).toEqual([`${C}/sessions/${S}`, `${C}/accounts/${A}/report?sessionId=${S}`]);
    expect(snap.session.revision).toBe(3);
    expect(snap.session.openedBy).toBe(U);
    expect(snap.consistent).toBe(true);
    expect(snap.readAt).toBe(42);
    const usd = snap.report.currencies[0]!;
    expect([usd.unmatchedStatementNet, usd.unmatchedLedgerNet, usd.difference]).toEqual(["0.1", "0.2", "-0.1"]);
    expect(usd.statementLines.map((l) => l.amount)).toEqual(["-250.00", "1200.000000"]);
    expect(usd.ledgerLines[0]!.remainingAmount).toBe("-250");
    expect(snap.report.matches[0]!.matchedAmount).toBe("100.0000");
    expect([...snap.report.partlyMatchedStatementLineIds]).toEqual(["s1"]);
    expect(snap.report.openFlags).toHaveLength(1);
  });

  it("re-reads the pair ONCE when the states disagree, then reports inconsistent (no loop)", async () => {
    let n = 0;
    const { src, calls } = source((p) => p.includes("/sessions/") ? sessionBody("reviewed") : (n++, reportBody("open")));
    const snap = await createSnapshotReader(src).read(A, S);
    expect(calls).toHaveLength(4);
    expect(n).toBe(2);
    expect(snap.consistent).toBe(false);
    let m = 0;
    const second = source((p) => p.includes("/sessions/") ? sessionBody("reviewed") : reportBody(m++ === 0 ? "open" : "reviewed"));
    const ok = await createSnapshotReader(second.src).read(A, S);
    expect(second.calls).toHaveLength(4);
    expect(ok.consistent).toBe(true);
  });

  it("refuses ids that are not GUIDs before any request", async () => {
    const { src, calls } = source(standard);
    const r = createSnapshotReader(src);
    for (const [a, s] of [["x", S], [A, "../x"], [A, ""], [`${A}/..`, S]] as const) await expect(r.read(a, s)).rejects.toMatchObject({ status: 400, code: "path_not_allowed" });
    await expect(r.flags("nope", true)).rejects.toMatchObject({ status: 400 });
    expect(calls).toHaveLength(0);
  });

  it("refuses a figure served as a JSON number or a missing string (never displayed from a number)", async () => {
    const bad = reportBody();
    (bad.currencies[0] as unknown as Record<string, unknown>).difference = -0.1;
    expect(() => parseReport(bad)).toThrow(SnapshotShapeError);
    const bad2 = reportBody();
    (bad2.currencies[0]!.statementLines[0] as unknown as Record<string, unknown>).amount = 250;
    expect(() => parseReport(bad2)).toThrow(expect.objectContaining({ field: "report.currencies[0].statementLines[0].amount" }));
    const bad3 = reportBody();
    (bad3.matches[0] as unknown as Record<string, unknown>).matchedAmount = 100;
    expect(() => parseReport(bad3)).toThrow(SnapshotShapeError);
    expect(() => parseReport({ ...reportBody(), sessionState: "weird" })).toThrow(SnapshotShapeError);
    expect(() => parseReport({ ...reportBody(), currencies: null })).toThrow(SnapshotShapeError);
    const { src } = source((p) => p.includes("/sessions/") ? { ...sessionBody(), revision: "3" } : reportBody());
    await expect(createSnapshotReader(src).read(A, S)).rejects.toBeInstanceOf(SnapshotShapeError);
  });

  it("accepts a report without a session list (matches null)", () => {
    const r = parseReport({ ...reportBody(), matchesIncluded: false, matches: null });
    expect(r.matches).toEqual([]);
    expect(r.partlyMatchedStatementLineIds.size).toBe(0);
  });

  it("passes server refusals through unchanged", async () => {
    for (const [status, code] of [[403, "forbidden"], [404, "session_not_found"], [501, "reconciliation_not_enabled"]] as const) {
      const { src } = source(() => new ApiError(status, code));
      await expect(createSnapshotReader(src).read(A, S)).rejects.toMatchObject({ status, code });
    }
  });

  it("refresh keeps the previous unit when a read fails, replaces it as one unit otherwise", async () => {
    const good = source(standard);
    const reader = createSnapshotReader(good.src);
    const first = await reader.read(A, S);
    let calls = 0;
    const flaky = source((p) => p.includes("/sessions/") ? sessionBody("open", 4) : (calls++, new ApiError(503, "database_unavailable")));
    const kept = await createSnapshotReader(flaky.src).refresh(first, A, S);
    expect(kept.stale).toBe(true);
    expect(kept.snapshot).toBe(first);
    expect(kept.snapshot.session.revision).toBe(3);
    expect(kept.error).toMatchObject({ status: 503 });
    const fresh = await reader.refresh(first, A, S);
    expect(fresh.stale).toBe(false);
    expect(fresh.snapshot).not.toBe(first);
  });

  it("refresh maps an AbortError to stale: true with the error carried, never a rejection (documented)", async () => {
    const first = await createSnapshotReader(source(standard).src).read(A, S);
    const abort = new DOMException("aborted", "AbortError");
    const r = await createSnapshotReader(source(() => abort).src).refresh(first, A, S);
    expect(r.stale).toBe(true);
    expect(r.snapshot).toBe(first);
    expect(r.error).toBe(abort);
    expect((r.error as Error).name).toBe("AbortError");
  });

  it("reads flags with the documented query only", async () => {
    const { src, calls } = source(standard);
    const f = await createSnapshotReader(src).flags(A, false);
    expect(calls).toEqual([`${C}/flags?bankAccountId=${A}&onlyOpen=false`]);
    expect(f.total).toBe(1);
    expect(f.items[0]!.id).toBe("f1");
    await expect(createSnapshotReader(source(() => ({ items: [], total: "1" })).src).flags(A, true)).rejects.toBeInstanceOf(SnapshotShapeError);
  });
});

describe("route allow-list (F6)", () => {
  it("allows exactly the session, JSON report and flags reads", () => {
    expect(isWorkbenchReadPath(`${C}/sessions/${S}`)).toBe(true);
    expect(isWorkbenchReadPath(`${C}/accounts/${A}/report?sessionId=${S}`)).toBe(true);
    expect(isWorkbenchReadPath(`${C}/flags?bankAccountId=${A}&onlyOpen=true`)).toBe(true);
  });
  it("refuses the forbidden routes and anything else", () => {
    const refused = [
      `${C}/accounts/${A}/difference`, `${C}/accounts/${A}/statement-lines/unmatched`, `${C}/sessions/${S}/close`, `${C}/sessions/${S}/reopen-requests`,
      `${C}/sessions/${S}/decision`, `${C}/sessions/${S}/execute`, `${C}/accounts/${A}/report?sessionId=${S}&format=csv`, `${C}/accounts/${A}/suggestions`,
      `${C}/accounts/${A}/statements`, `${C}/sessions/${S}?x=1`, "/api/v1/company/journal", `${C}/sessions/../x`,
    ];
    for (const p of refused) expect(isWorkbenchReadPath(p), p).toBe(false);
  });
});

describe("C2 fields (R-2, R-9)", () => {
  it("keeps remainingAmount and the match line fields as served", () => {
    const r = parseReport(reportBody());
    expect(r.currencies[0]!.statementLines.map((l) => l.remainingAmount)).toEqual(["-250.00", "1200.000000"]);
    expect(r.matches[0]).toMatchObject({ statementLineDate: "2026-01-31", statementLineReference: "Rent", journalLineDate: "2026-02-01", journalLineReference: "JE-7" });
  });
  it("refuses a remainingAmount that is a number, missing or not an exact decimal", () => {
    for (const bad of [60, undefined, "", "1e3", "NaN", ".5", "1,5", " 1", "٣"]) {
      const b = reportBody() as unknown as { currencies: { statementLines: Record<string, unknown>[] }[] };
      b.currencies[0]!.statementLines[0]!.remainingAmount = bad;
      expect(() => parseReport(b), String(bad)).toThrow(expect.objectContaining({ field: "report.currencies[0].statementLines[0].remainingAmount" }));
    }
  });
  it("accepts real calendar dates including a leap day", () => {
    const b = reportBody() as unknown as { matches: Record<string, unknown>[] };
    Object.assign(b.matches[0]!, { statementLineDate: "2024-02-29", journalLineDate: "2026-12-31" });
    expect(parseReport(b).matches[0]).toMatchObject({ statementLineDate: "2024-02-29", journalLineDate: "2026-12-31" });
  });
  it("refuses a statement line amount that is not an exact decimal string (review L3)", () => {
    for (const bad of [250, "1e3", "", "NaN"]) {
      const b = reportBody() as unknown as { currencies: { statementLines: Record<string, unknown>[] }[] };
      b.currencies[0]!.statementLines[0]!.amount = bad;
      expect(() => parseReport(b), String(bad)).toThrow(expect.objectContaining({ field: "report.currencies[0].statementLines[0].amount" }));
    }
  });
  it("accepts null line fields but refuses a malformed date or a non-string reference", () => {
    const ok = reportBody() as unknown as { matches: Record<string, unknown>[] };
    Object.assign(ok.matches[0]!, { statementLineDate: null, journalLineReference: null });
    expect(parseReport(ok).matches[0]).toMatchObject({ statementLineDate: null, journalLineReference: null });
    for (const [k, v] of [["journalLineDate", "2026-02-01T00:00:00Z"], ["journalLineDate", "2026-02-30"], ["statementLineDate", "2026-13-45"], ["statementLineDate", "2025-02-29"], ["statementLineDate", "2026-00-10"], ["statementLineDate", 20260131], ["statementLineReference", 7]] as const) {
      const b = reportBody() as unknown as { matches: Record<string, unknown>[] };
      b.matches[0]![k] = v;
      expect(() => parseReport(b)).toThrow(expect.objectContaining({ field: `report.matches[0].${k}` }));
    }
  });
});

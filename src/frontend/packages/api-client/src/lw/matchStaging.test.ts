import { describe, expect, it, vi } from "vitest";
import { ApiError } from "../index";
import { clearSelection, initialStaging, invalidPairs, mapMatchRefusal, oppositeDirections, removePair, runMatches, selectStatement, setMaxGroupSize, setPairAmount, stagePairs, toggleLedger, type StagedPair, type StagingState } from "./matchStaging";

const g = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, "0")}`;
const S = { id: g(1), text: "-250.00" };
const L = (n: number, text: string) => ({ id: g(10 + n), text });
const staged = (st: string, ls: string[]): StagingState => {
  let s = selectStatement(initialStaging(3), { id: g(1), text: st });
  ls.forEach((t, i) => { s = toggleLedger(s, L(i, t)); });
  return stagePairs(s);
};
const pair = (n: number, amount: string): StagedPair => ({ statementLineId: g(1), journalLineId: g(10 + n), statementText: "100", ledgerText: "100", amountText: amount });

describe("selection and staging (F1: pure, no request)", () => {
  it("the statement table is a single selection and a second click on the same row clears it", () => {
    let s = selectStatement(initialStaging(), S);
    expect(s.statement?.id).toBe(g(1));
    s = selectStatement(s, { id: g(2), text: "5" });
    expect(s.statement?.id).toBe(g(2));
    s = selectStatement(s, { id: g(2), text: "5" });
    expect(s.statement).toBeNull();
  });
  it("the ledger table is a multi selection capped at maxGroupSize; a further line is ignored", () => {
    let s = initialStaging(2);
    s = toggleLedger(s, L(1, "1")); s = toggleLedger(s, L(2, "2")); s = toggleLedger(s, L(3, "3"));
    expect(s.ledger.map((l) => l.text)).toEqual(["1", "2"]);
    s = toggleLedger(s, L(1, "1"));
    expect(s.ledger.map((l) => l.text)).toEqual(["2"]);
  });
  it("maxGroupSize is clamped to 1..6 and a smaller cap drops an oversized selection", () => {
    expect(initialStaging(0).maxGroupSize).toBe(1);
    expect(initialStaging(-3).maxGroupSize).toBe(1);
    expect(initialStaging(99).maxGroupSize).toBe(6);
    expect(initialStaging(1.5).maxGroupSize).toBe(2);
    let s = initialStaging(3); s = toggleLedger(toggleLedger(s, L(1, "1")), L(2, "2"));
    expect(setMaxGroupSize(s, 1).ledger).toEqual([]);
    expect(setMaxGroupSize(s, 2).ledger).toHaveLength(2);
  });
  it("stages one pair per ledger line with the OQ-13 default: equal magnitude and sign gives the statement magnitude string, otherwise empty", () => {
    const eq = staged("-250.00", ["-250.0000"]);
    expect(eq.pairs.map((p) => p.amountText)).toEqual(["250.00"]);
    const partial = staged("-250.00", ["-100.0000", "-150"]);
    expect(partial.pairs.map((p) => p.amountText)).toEqual(["", ""]);
    const opposite = staged("250.00", ["-250.00"]);
    expect(opposite.pairs[0]!.amountText).toBe("");
    expect(oppositeDirections(opposite.pairs[0]!)).toBe(true);
    expect(oppositeDirections(eq.pairs[0]!)).toBe(false);
  });
  it("a changed selection drops the staged pairs and clearSelection resets all", () => {
    const s = staged("100", ["100"]);
    expect(s.pairs).toHaveLength(1);
    expect(toggleLedger(s, L(2, "5")).pairs).toEqual([]);
    expect(selectStatement(s, { id: g(7), text: "1" }).pairs).toEqual([]);
    expect(clearSelection(s)).toMatchObject({ statement: null, ledger: [], pairs: [] });
  });
  it("staging needs both a statement line and a ledger line", () => {
    expect(stagePairs(selectStatement(initialStaging(), S)).pairs).toEqual([]);
    expect(stagePairs(toggleLedger(initialStaging(), L(1, "1"))).pairs).toEqual([]);
  });
  it("setPairAmount and removePair ignore out-of-range indexes and never mutate", () => {
    const s = staged("100", ["100", "100"]);
    const before = JSON.stringify(s);
    expect(setPairAmount(s, 5, "1")).toBe(s);
    expect(setPairAmount(s, -1, "1")).toBe(s);
    expect(removePair(s, 2)).toBe(s);
    expect(setPairAmount(s, 1, "7").pairs[1]!.amountText).toBe("7");
    expect(removePair(s, 0).pairs).toHaveLength(1);
    expect(JSON.stringify(s)).toBe(before);
  });
});

describe("runMatches (F2, F2c, F10)", () => {
  it("sends the exact raw body strings, amount as an unquoted number, never a negative or rounded value", async () => {
    const send = vi.fn(async (_b: string, _s?: AbortSignal) => ({}));
    const pairs = [pair(1, "0.1"), pair(2, "0.2"), pair(3, "0.1234"), pair(4, "250.00")];
    const r = await runMatches(pairs, send);
    expect(r.kind).toBe("done");
    expect(send.mock.calls.map((c) => c[0])).toEqual(pairs.map((p) => `{"statementLineId":"${p.statementLineId}","journalLineId":"${p.journalLineId}","amount":${p.amountText}}`));
    for (const c of send.mock.calls) { expect(String(c[0])).not.toMatch(/"amount":[-"]|0\.30000000000000004/); }
  });
  it("posts in order and stops at the first refusal: pair 1 posted, pairs 2 and 3 stay staged", async () => {
    const send = vi.fn()
      .mockResolvedValueOnce({})
      .mockRejectedValueOnce(new ApiError(409, "ledger_line_over_matched"))
      .mockResolvedValue({});
    const pairs = [pair(1, "1"), pair(2, "2"), pair(3, "3")];
    const r = await runMatches(pairs, send);
    expect(send).toHaveBeenCalledTimes(2);
    expect(r).toMatchObject({ kind: "stopped", posted: [0], failedIndex: 1, transportError: false });
    if (r.kind !== "stopped") throw new Error("x");
    expect(r.remaining).toEqual(pairs.slice(1));
    expect(r.refusal).toMatchObject({ placement: "amount_field", messageKey: "error.ledger_line_over_matched" });
  });
  it("blocks the whole batch before the first send when any amount fails the grammar", async () => {
    const send = vi.fn(async (_b: string, _s?: AbortSignal) => ({}));
    const r = await runMatches([pair(1, "1"), pair(2, ""), pair(3, "1e2"), pair(4, "0"), pair(5, "-5"), pair(6, "0.12345"), pair(7, ".5")], send);
    expect(r).toEqual({ kind: "blocked", invalid: [1, 2, 3, 4, 5, 6] });
    expect(send).not.toHaveBeenCalled();
    expect(invalidPairs([pair(1, "1")])).toEqual([]);
  });
  it("a non-ApiError failure stops the run and says the request may have been delivered", async () => {
    const send = vi.fn().mockRejectedValueOnce(new TypeError("network")).mockResolvedValue({});
    const r = await runMatches([pair(1, "1"), pair(2, "2")], send);
    expect(r).toMatchObject({ kind: "stopped", failedIndex: 0, refusal: null, transportError: true });
    expect(send).toHaveBeenCalledTimes(1);
  });
  it("an aborted signal stops before the next send", async () => {
    const ac = new AbortController();
    const send = vi.fn(async (_b: string, _s?: AbortSignal) => { ac.abort(); return {}; });
    const r = await runMatches([pair(1, "1"), pair(2, "2")], send, ac.signal);
    expect(r).toMatchObject({ kind: "stopped", posted: [0], failedIndex: 1, transportError: true });
    expect(send).toHaveBeenCalledTimes(1);
  });
  it("an empty batch is done with nothing posted", async () => {
    expect(await runMatches([], vi.fn())).toMatchObject({ kind: "done", posted: [], remaining: [] });
  });
  it("a malformed id is reported as blocked (no throw), before any send", async () => {
    const send = vi.fn(async (_b: string, _s?: AbortSignal) => ({}));
    await expect(runMatches([{ ...pair(1, "1"), statementLineId: "x" }], send)).resolves.toEqual({ kind: "blocked", invalid: [0] });
    expect(send).not.toHaveBeenCalled();
  });
});

describe("mapMatchRefusal (section 12.5, every row)", () => {
  const p = (status: number, code: string, fields?: { field: string; code: string }[]) => mapMatchRefusal(new ApiError(status, code, fields ? { fields } : {})).placement;
  it("400 match_invalid and 400 invalid_request on the amount field go to the amount field", () => {
    expect(p(400, "match_invalid")).toBe("amount_field");
    expect(p(400, "invalid_request", [{ field: "amount", code: "invalid" }])).toBe("amount_field");
    expect(mapMatchRefusal(new ApiError(400, "invalid_request", { fields: [{ field: "amount", code: "x" }] })).messageKey).toBe("error.match_invalid");
    expect(p(400, "invalid_request", [{ field: "statementLineId", code: "x" }])).toBe("other");
    expect(p(400, "invalid_request")).toBe("other");
  });
  it("409 over-match goes to the amount field", () => { for (const c of ["statement_line_over_matched", "ledger_line_over_matched"]) expect(p(409, c)).toBe("amount_field"); });
  it("409 direction and currency refusals stay on the staging row", () => { for (const c of ["direction_mismatch", "currency_mismatch", "statement_currency_mismatch"]) expect(p(409, c)).toBe("staging_row"); });
  it("409 changed-lines refusals offer Reload", () => {
    for (const c of ["statement_line_not_of_account", "ledger_line_not_found", "ledger_line_not_posted", "ledger_line_not_on_bank_account", "not_a_bank_account", "statement_line_duplicate", "statement_line_in_review"]) expect(p(409, c), c).toBe("staging_row_reload");
  });
  it("409 session state refusals make the screen read-only", () => { for (const c of ["session_closed", "session_reviewed", "session_not_open", "session_already_reviewed"]) expect(p(409, c)).toBe("read_only"); });
  it("404, 403, 501, 401 and the rest", () => {
    expect(p(404, "session_not_found")).toBe("not_found");
    expect(p(404, "bank_account_not_found")).toBe("other");
    expect(p(403, "forbidden")).toBe("disable_match");
    expect(p(501, "reconciliation_not_enabled")).toBe("gated");
    expect(p(501, "something_else")).toBe("other");
    expect(p(401, "unauthorized")).toBe("session");
    expect(p(409, "unheard_of")).toBe("other");
    expect(p(500, "boom")).toBe("other");
  });
  it("keeps the code and uses the shipped error.<code> key", () => {
    expect(mapMatchRefusal(new ApiError(409, "direction_mismatch"))).toEqual({ status: 409, code: "direction_mismatch", placement: "staging_row", messageKey: "error.direction_mismatch" });
  });
});

describe("runMatches: a malformed id blocks instead of throwing (review L2)", () => {
  it("returns blocked with the pair index and sends nothing, for either id", async () => {
    const send = vi.fn(async () => undefined);
    const ok = { statementLineId: g(1), journalLineId: g(2), amountText: "5", statementText: "5", ledgerText: "5" } as unknown as StagedPair;
    for (const bad of [{ statementLineId: "not-a-guid" }, { journalLineId: "../x" }, { statementLineId: "" }, { journalLineId: `${g(2)}"` }]) {
      const r = await runMatches([ok, { ...ok, ...bad } as StagedPair], send);
      expect(r).toEqual({ kind: "blocked", invalid: [1] });
    }
    expect(send).not.toHaveBeenCalled();
  });
});

/// <reference types="node" />
import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { ApiError } from "../../index";
import { CHEQUE_GATE_CODES, CHEQUE_WRITE_REFUSAL_CODES, TRANSITION_TARGETS, createChequeWriteAdapter, isChequeGated, type RegisterChequeInput } from "./chequeWrite";
import { ID, fakeTransport } from "./fakeTransport.testutil";
import { OpsBuildError } from "./transport";

const good: RegisterChequeInput = { direction: "incoming", branchId: ID, bankName: "Bank X", chequeNumber: "0042", currencyCode: "USD", amount: "123456789012345678.123456", issueDate: "2026-12-01", dueDate: "2026-12-31", idempotencyKey: "key-12345678" };
const kind = async (p: Promise<unknown>): Promise<string> => { try { await p; return "resolved"; } catch (e) { return e instanceof OpsBuildError ? `build ${e.reason} ${e.field}` : e instanceof ApiError ? `${e.status} ${e.code}` : "other"; } };

describe("cheque write adapter (C5 WP-C5-1)", () => {
  it("register: POST to the cheques route, exact body in contract order, amount string unchanged, no If-Match", async () => {
    const t = fakeTransport({ id: ID });
    await createChequeWriteAdapter(t).register({ ...good, partyId: ID });
    expect(t.calls).toHaveLength(1);
    const c = t.calls[0]!;
    expect([c.method, c.path, c.ifMatch]).toEqual(["POST", "/api/v1/company/cheques", undefined]);
    expect(JSON.stringify(c.body)).toBe(`{"direction":"incoming","branchId":"${ID}","bankName":"Bank X","chequeNumber":"0042","partyId":"${ID}","currencyCode":"USD","amount":"123456789012345678.123456","issueDate":"2026-12-01","dueDate":"2026-12-31","idempotencyKey":"key-12345678"}`);
  });
  it("register omits an absent party and trims bank and number", async () => {
    const t = fakeTransport({});
    await createChequeWriteAdapter(t).register({ ...good, bankName: "  Bank X  ", chequeNumber: " 7 " });
    const b = t.calls[0]!.body as Record<string, string>;
    expect("partyId" in b).toBe(false);
    expect([b.bankName, b.chequeNumber]).toEqual(["Bank X", "7"]);
  });
  it("transition: POST to the id route with If-Match = revision, body toState/note/key", async () => {
    const t = fakeTransport({ replayed: false });
    await createChequeWriteAdapter(t).transition(ID, 3, { toState: "deposited", note: " ok ", idempotencyKey: "key-12345678" });
    const c = t.calls[0]!;
    expect([c.method, c.path, c.ifMatch]).toEqual(["POST", `/api/v1/company/cheques/${ID}/transitions`, 3]);
    expect(JSON.stringify(c.body)).toBe('{"toState":"deposited","note":"ok","idempotencyKey":"key-12345678"}');
    await createChequeWriteAdapter(t).transition(ID, 0, { toState: "cancelled", idempotencyKey: "key-12345678" });
    expect(JSON.stringify(t.calls[1]!.body)).toBe('{"toState":"cancelled","idempotencyKey":"key-12345678"}');
    expect(t.calls[1]!.ifMatch).toBe(0);
  });
  it("L-11: endorsed and every unknown state are refused before the transport; the six targets pass", async () => {
    const t = fakeTransport();
    const a = createChequeWriteAdapter(t);
    for (const s of ["endorsed", "", "Deposited", "stopped", "re_presented"]) expect(await kind(a.transition(ID, 1, { toState: s as never, idempotencyKey: "key-12345678" })), s).toBe("build invalid_field toState");
    expect(t.calls).toHaveLength(0);
    for (const s of TRANSITION_TARGETS) await a.transition(ID, 1, { toState: s, idempotencyKey: "key-12345678" });
    expect(t.calls).toHaveLength(6);
  });
  it("C5-G6: a line break or any control character in the note is refused before the transport; 500 passes, 501 refused", async () => {
    const t = fakeTransport();
    const a = createChequeWriteAdapter(t);
    for (const n of ["a\nb", "a\r\nb", "a\tb", "a\u0085b", "a\u0000b", "a\u007fb"]) expect(await kind(a.transition(ID, 1, { toState: "deposited", note: n, idempotencyKey: "key-12345678" })), JSON.stringify(n)).toBe("build invalid_field note");
    expect(await kind(a.transition(ID, 1, { toState: "deposited", note: "x".repeat(501), idempotencyKey: "key-12345678" }))).toBe("build invalid_field note");
    expect(t.calls).toHaveLength(0);
    expect(await kind(a.transition(ID, 1, { toState: "deposited", note: "x".repeat(500), idempotencyKey: "key-12345678" }))).toBe("resolved");
  });
  it("register guards: GUIDs, direction, amount, currency, dates, key, text lengths and controls", async () => {
    const t = fakeTransport();
    const a = createChequeWriteAdapter(t);
    const k = (o: Partial<RegisterChequeInput>) => kind(a.register({ ...good, ...o }));
    expect(await k({ branchId: "x" })).toBe("build invalid_guid branchId");
    expect(await k({ partyId: "x" })).toBe("build invalid_guid partyId");
    expect(await k({ direction: "both" as never })).toBe("build invalid_field direction");
    for (const amt of ["", "0", "0.0", "-1", "1e3", "1,5", "1.", ".5", "1.1234567", "1".repeat(19), " 1", "١٢", "9".repeat(41)]) expect(await k({ amount: amt }), amt).toBe("build invalid_field amount");
    expect(await k({ currencyCode: "US" })).toBe("build invalid_field currencyCode");
    expect(await k({ issueDate: "2026-02-30" })).toBe("build invalid_field issueDate");
    expect(await k({ dueDate: "31/12/2026" })).toBe("build invalid_field dueDate");
    expect(await k({ dueDate: "2026-11-30" })).toBe("build invalid_field dueDate");
    for (const key of ["short", "has space1", "a".repeat(65), ""]) expect(await k({ idempotencyKey: key }), key).toBe("build invalid_field idempotencyKey");
    expect(await k({ bankName: "  " })).toBe("build invalid_field bankName");
    expect(await k({ bankName: "a\nb" })).toBe("build invalid_field bankName");
    expect(await k({ bankName: "a".repeat(201) })).toBe("build invalid_field bankName");
    expect(await k({ chequeNumber: "n".repeat(65) })).toBe("build invalid_field chequeNumber");
    expect(t.calls).toHaveLength(0);
    expect(await k({ amount: "0.000001", bankName: "a".repeat(200), chequeNumber: "n".repeat(64) })).toBe("resolved");
  });
  it("transition guards: bad id, bad revision, bad key", async () => {
    const t = fakeTransport();
    const a = createChequeWriteAdapter(t);
    const inp = { toState: "deposited", idempotencyKey: "key-12345678" } as const;
    expect(await kind(a.transition("x", 1, inp))).toBe("build invalid_guid id");
    for (const r of [-1, 1.5, NaN, undefined as never]) expect(await kind(a.transition(ID, r, inp))).toBe("build invalid_revision If-Match");
    expect(await kind(a.transition(ID, 1, { ...inp, idempotencyKey: "bad" }))).toBe("build invalid_field idempotencyKey");
    expect(t.calls).toHaveLength(0);
  });
  it("server refusals pass through unchanged and the gate is recognised by code", async () => {
    for (const [s, c] of [[501, "cheque_writes_not_enabled"], [403, "forbidden"], [412, "revision_conflict"], [409, "illegal_transition"], [409, "idempotency_key_reused"], [428, "precondition_required"]] as const) {
      expect(await kind(createChequeWriteAdapter(fakeTransport(new ApiError(s, c))).transition(ID, 1, { toState: "deposited", idempotencyKey: "key-12345678" }))).toBe(`${s} ${c}`);
    }
    expect(isChequeGated(new ApiError(501, "cheque_writes_not_enabled"))).toBe(true);
    expect(isChequeGated(new ApiError(501, "other"))).toBe(false);
    expect(isChequeGated(new ApiError(403, "cheque_writes_not_enabled"))).toBe(false);
    expect(CHEQUE_GATE_CODES).toEqual(["cheque_writes_not_enabled"]);
    expect(CHEQUE_WRITE_REFUSAL_CODES).toHaveLength(18);
  });
  it("an aborted signal sends nothing", async () => {
    const t = fakeTransport(); const ac = new AbortController(); ac.abort();
    await expect(createChequeWriteAdapter(t).register(good, { signal: ac.signal })).rejects.toBeDefined();
    expect(t.calls).toHaveLength(0);
  });
  it("source hygiene: only the two routes, POST only, no per-direction transition table, no Number conversion, no network call", () => {
    const raw = readFileSync(new URL("./chequeWrite.ts", import.meta.url), "utf8");
    const src = raw.split("\n").filter((l) => !/^\s*(\*|\/\*|\/\/)/.test(l)).join("\n");
    expect([...src.matchAll(/method: "(\w+)"/g)].map((m) => m[1])).toEqual(["POST", "POST"]);
    expect([...src.matchAll(/`\$\{CHEQUE_BASE\}[^`]*`/g)].map((m) => m[0])).toEqual(["`${CHEQUE_BASE}/${guid(id, \"id\")}/transitions`"]);
    expect(src).not.toMatch(/\b(Number|parseFloat|parseInt)\s*\(/);
    expect(src).not.toMatch(/\bfetch\s*\(|XMLHttpRequest|Authorization|X-Hasm-Request/);
    expect(src).not.toMatch(/incoming\s*[:=]\s*\[|outgoing\s*[:=]\s*\[|allowedTransitions|TRANSITIONS\s*[:=]\s*\{/i);
  });
});

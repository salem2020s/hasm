import { describe, expect, it } from "vitest";
import { buildRegisterPayload, buildTransitionPayload, checkAmount, isIsoDate, validateRegister, validateTransition, type RegisterRaw } from "./chequeInput";
import { afterKeyReused, afterReload, afterSuccess, afterTransient, fingerprintOf, initialKeyState, isValidIdempotencyKey, keyFor, needsUnknownOutcomeWarning } from "./idempotency";
import { CHEQUE_WRITE_CODES, mapChequeRefusal } from "./refusal";
import { availableTargets } from "./targets";
import { canShowChangeStatus, canShowRegister } from "./visibility";
import { chqwAr, chqwEn } from "../../../messages.lwb1.chequewrite";
import { baseAr, baseEn } from "../../../messages.base";
import { chequesReceivablesAr, chequesReceivablesEn } from "../../../messages.chequesreceivables";
import { lwb1Ar, lwb1En } from "../../Lw16/kit/catalog";

const B = "11111111-1111-4111-8111-111111111111";
const good: RegisterRaw = { direction: "incoming", branchId: B, bankName: " Bank X ", chequeNumber: " 0042 ", currencyCode: "usd", amount: "١٢٣٫٤٥", issueDate: "2026-12-01", dueDate: "2026-12-31" };

describe("chequeInput (register)", () => {
  it("accepts a good form: trims, upper-cases currency, normalises digits, omits an empty party, sends the amount text unchanged", () => {
    const r = validateRegister(good);
    expect(r.ok).toBe(true);
    if (!r.ok) return;
    expect(r.values).toEqual({ direction: "incoming", branchId: B, bankName: "Bank X", chequeNumber: "0042", currencyCode: "USD", amount: "123.45", issueDate: "2026-12-01", dueDate: "2026-12-31" });
    expect(JSON.stringify(buildRegisterPayload(r.values, "key-12345678"))).toBe(`{"direction":"incoming","branchId":"${B}","bankName":"Bank X","chequeNumber":"0042","currencyCode":"USD","amount":"123.45","issueDate":"2026-12-01","dueDate":"2026-12-31","idempotencyKey":"key-12345678"}`);
  });
  it("keeps a valid party GUID and refuses a typed non-GUID", () => {
    const p = "22222222-2222-4222-8222-222222222222";
    const r = validateRegister({ ...good, partyId: p });
    expect(r.ok && r.values.partyId).toBe(p);
    const bad = validateRegister({ ...good, partyId: "abc" });
    expect(!bad.ok && bad.errors.partyId).toBe("invalid");
  });
  it("amount rules: 18 integer digits, 6 decimals, > 0, 40 chars, no sign or exponent, never converted by Number", () => {
    const code = (s: string) => { const a = checkAmount(s); return a.ok ? "ok:" + a.text : a.code; };
    expect(code("")).toBe("required");
    expect(code("abc")).toBe("invalid");
    expect(code("-5")).toBe("invalid");
    expect(code("1e3")).toBe("invalid");
    expect(code("1,000")).toBe("invalid");
    expect(code("0")).toBe("out_of_range");
    expect(code("0.000000")).toBe("out_of_range");
    expect(code("1.1234567")).toBe("out_of_range");
    expect(code("1".repeat(19))).toBe("out_of_range");
    expect(code("1".repeat(18))).toBe("ok:" + "1".repeat(18));
    expect(code("0.000001")).toBe("ok:0.000001");
    expect(code("123456789012345678.123456")).toBe("ok:123456789012345678.123456");   // exact: Number would round
    expect(code("۱۲٫۵")).toBe("ok:12.5");
    expect(code("1.")).toBe("invalid");
  });
  it("text rules: required, control characters invalid, over-length too_long (never cut), 200/64 accepted", () => {
    const e = (o: Partial<RegisterRaw>) => { const r = validateRegister({ ...good, ...o }); return r.ok ? {} : r.errors; };
    expect(e({ bankName: "  " }).bankName).toBe("required");
    expect(e({ bankName: "a\nb" }).bankName).toBe("invalid");
    expect(e({ bankName: "a\u0085b" }).bankName).toBe("invalid");
    expect(e({ bankName: "a".repeat(201) }).bankName).toBe("too_long");
    expect(e({ bankName: "a".repeat(200) }).bankName).toBeUndefined();
    expect(e({ chequeNumber: "n".repeat(65) }).chequeNumber).toBe("too_long");
    expect(e({ chequeNumber: "n".repeat(64) }).chequeNumber).toBeUndefined();
    expect(e({ chequeNumber: "" }).chequeNumber).toBe("required");
  });
  it("direction, branch, currency and dates", () => {
    const e = (o: Partial<RegisterRaw>) => { const r = validateRegister({ ...good, ...o }); return r.ok ? {} : r.errors; };
    expect(e({ direction: "" }).direction).toBe("required");
    expect(e({ direction: "both" }).direction).toBe("required");
    expect(e({ branchId: "x" }).branchId).toBe("required");
    expect(e({ currencyCode: "" }).currencyCode).toBe("required");
    expect(e({ currencyCode: "US" }).currencyCode).toBe("invalid");
    expect(e({ currencyCode: "U1D" }).currencyCode).toBe("invalid");
    expect(e({ issueDate: "" }).issueDate).toBe("required");
    expect(e({ issueDate: "2026-02-30" }).issueDate).toBe("invalid");
    expect(e({ dueDate: "01/02/2027" }).dueDate).toBe("invalid");
    expect(e({ dueDate: "2026-11-30" }).dueDate).toBe("before_issue_date");
    expect(e({ dueDate: "2026-12-01" }).dueDate).toBeUndefined();
    expect(isIsoDate("2028-02-29")).toBe(true);
    expect(isIsoDate("2027-02-29")).toBe(false);
  });
});

describe("chequeInput (transition)", () => {
  const allowed = availableTargets(["deposited", "cancelled"]);
  it("requires a server-allowed target; note optional, single line, at most 500", () => {
    expect(validateTransition({ toState: "", allowedTargets: allowed })).toEqual({ ok: false, errors: { toState: "required" } });
    expect(validateTransition({ toState: "collected", allowedTargets: allowed })).toEqual({ ok: false, errors: { toState: "required" } });
    expect(validateTransition({ toState: "endorsed", allowedTargets: availableTargets(["endorsed"]) })).toEqual({ ok: false, errors: { toState: "required" } });
    expect(validateTransition({ toState: "deposited", note: "a\nb", allowedTargets: allowed })).toEqual({ ok: false, errors: { note: "invalid" } });
    expect(validateTransition({ toState: "deposited", note: "x".repeat(501), allowedTargets: allowed })).toEqual({ ok: false, errors: { note: "too_long" } });
    const ok = validateTransition({ toState: "deposited", note: "  ok  ", allowedTargets: allowed });
    expect(ok).toEqual({ ok: true, values: { toState: "deposited", note: "ok" } });
    expect(JSON.stringify(buildTransitionPayload((ok as { values: { toState: string; note: string } }).values, "key-12345678"))).toBe('{"toState":"deposited","note":"ok","idempotencyKey":"key-12345678"}');
    expect(JSON.stringify(buildTransitionPayload({ toState: "cancelled" }, "key-12345678"))).toBe('{"toState":"cancelled","idempotencyKey":"key-12345678"}');
  });
});

describe("targets and visibility fail closed", () => {
  it("availableTargets removes endorsed and duplicates, keeps server order, tolerates garbage", () => {
    expect(availableTargets(["returned", "endorsed", "collected", "returned", "", 3 as unknown as string])).toEqual(["returned", "collected"]);
    expect(availableTargets(null)).toEqual([]);
    expect(availableTargets(undefined)).toEqual([]);
    expect(availableTargets("deposited" as unknown as string[])).toEqual([]);
  });
  it("canShowRegister needs at least one selectable branch", () => {
    expect(canShowRegister({ registerBranchIds: [B] })).toBe(true);
    expect(canShowRegister({ registerBranchIds: [] })).toBe(false);
    expect(canShowRegister({ registerBranchIds: null })).toBe(false);
    expect(canShowRegister({ registerBranchIds: undefined })).toBe(false);
  });
  it("canShowChangeStatus needs the permission AND a non-empty filtered server list", () => {
    expect(canShowChangeStatus({ canTransition: true, serverAllowed: ["deposited"] })).toBe(true);
    expect(canShowChangeStatus({ canTransition: true, serverAllowed: ["endorsed"] })).toBe(false);
    expect(canShowChangeStatus({ canTransition: true, serverAllowed: [] })).toBe(false);
    expect(canShowChangeStatus({ canTransition: true, serverAllowed: null })).toBe(false);
    expect(canShowChangeStatus({ canTransition: false, serverAllowed: ["deposited"] })).toBe(false);
    expect(canShowChangeStatus({ canTransition: null, serverAllowed: ["deposited"] })).toBe(false);
  });
});

describe("idempotency lifecycle", () => {
  let n = 0;
  const make = () => `generated-key-${++n}`;
  const p1 = { a: "1", b: "2" };
  it("keeps one key while the payload is unchanged and renews it when any field changes", () => {
    const a = keyFor(initialKeyState, p1, make);
    const b = keyFor(a.state, { b: "2", a: "1" }, make);
    expect(b.key).toBe(a.key);
    const c = keyFor(b.state, { a: "1", b: "3" }, make);
    expect(c.key).not.toBe(a.key);
  });
  it("ignores the key field itself in the fingerprint and drops undefined", () => {
    expect(fingerprintOf({ a: "1", idempotencyKey: "zzzzzzzz" })).toBe(fingerprintOf({ a: "1", b: undefined }));
  });
  it("success, key reuse and reload all discard the key", () => {
    const a = keyFor(initialKeyState, p1, make);
    for (const f of [afterSuccess, afterKeyReused, afterReload]) expect(keyFor(f(), p1, make).key).not.toBe(a.key);
  });
  it("a transient failure keeps the key; changing the payload afterwards requires the unknown-outcome warning", () => {
    const a = keyFor(initialKeyState, p1, make);
    const t = afterTransient(a.state);
    expect(keyFor(t, p1, make).key).toBe(a.key);
    expect(needsUnknownOutcomeWarning(t, p1)).toBe(false);
    expect(needsUnknownOutcomeWarning(t, { ...p1, b: "9" })).toBe(true);
    expect(needsUnknownOutcomeWarning(a.state, { ...p1, b: "9" })).toBe(false);
  });
  it("refuses a generator that produces an invalid key and validates the pattern", () => {
    expect(() => keyFor(initialKeyState, p1, () => "short")).toThrow();
    expect(isValidIdempotencyKey("abcdefgh")).toBe(true);
    expect(isValidIdempotencyKey("abc defgh")).toBe(false);
    expect(isValidIdempotencyKey("a".repeat(65))).toBe(false);
  });
});

describe("refusal map (CLEARANCE-C5 4.5)", () => {
  it("501 gate is a neutral gated state with its own text and no code line", () => {
    expect(mapChequeRefusal(501, "cheque_writes_not_enabled")).toMatchObject({ kind: "gated", messageKey: "lwb1.chqw.error.cheque_writes_not_enabled", showCode: false });
  });
  it("403 denied, 401 and company_not_selected are session or denial only", () => {
    expect(mapChequeRefusal(403, "forbidden")).toMatchObject({ kind: "denied", messageKey: "error.forbidden" });
    expect(mapChequeRefusal(401, "")).toMatchObject({ kind: "session", messageKey: null });
    expect(mapChequeRefusal(409, "company_not_selected").kind).toBe("session");
  });
  it("validation_failed maps each field code, an unknown field code to the generic invalid text", () => {
    const r = mapChequeRefusal(400, "validation_failed", [{ field: "amount", code: "out_of_range" }, { field: "dueDate", code: "before_issue_date" }, { field: "bankName", code: "required" }, { field: "x", code: "weird" }]);
    expect(r.kind).toBe("field_errors");
    expect(r.fieldErrors.map((f) => f.messageKey)).toEqual(["lwb1.chqw.field.out_of_range", "lwb1.chqw.field.before_issue_date", "lwb1.field.required", "lwb1.field.invalid"]);
    expect(mapChequeRefusal(400, "validation_failed", []).kind).toBe("fallback");
    expect(mapChequeRefusal(400, "validation_failed").kind).toBe("fallback");
    expect(mapChequeRefusal(400, "validation_failed", [{ field: "idempotencyKey", code: "idempotency_key_invalid" }]).kind).toBe("fallback");
  });
  it("412 is stale and renews the key; 409 key reuse renews; concurrent_change retries with the same key", () => {
    expect(mapChequeRefusal(412, "revision_conflict")).toMatchObject({ kind: "stale", renewKey: true });
    expect(mapChequeRefusal(409, "idempotency_key_reused")).toMatchObject({ kind: "key_reused", renewKey: true });
    expect(mapChequeRefusal(409, "concurrent_change")).toMatchObject({ kind: "transient", retry: true, renewKey: false });
  });
  it("network failure and 5xx are transient with retry; 5xx shows the code", () => {
    expect(mapChequeRefusal(0, "")).toMatchObject({ kind: "transient", retry: true, showCode: false });
    expect(mapChequeRefusal(503, "x")).toMatchObject({ kind: "transient", retry: true, showCode: true });
  });
  it("every listed code is mapped to a catalogue key that exists in BOTH catalogues (no key invented)", () => {
    const statusOf: Record<string, number> = { forbidden: 403, branch_not_found: 404, party_not_found: 404, cheque_not_found: 404, cheque_writes_not_enabled: 501, validation_failed: 400, invalid_if_match: 400, precondition_required: 428, revision_conflict: 412 };
    for (const code of CHEQUE_WRITE_CODES) {
      const r = mapChequeRefusal(statusOf[code] ?? 409, code, code === "validation_failed" ? [{ field: "amount", code: "required" }] : undefined);
      expect(r.kind, code).not.toBe("fallback");
      const keys = r.kind === "field_errors" ? r.fieldErrors.map((f) => f.messageKey) : r.messageKey ? [r.messageKey] : [];
      for (const k of keys) {
        const inAr = k in chqwAr || k in baseAr || k in chequesReceivablesAr || k in lwb1Ar; const inEn = k in chqwEn || k in baseEn || k in chequesReceivablesEn || k in lwb1En;
        expect(inAr && inEn, `${code} -> ${k}`).toBe(true);
      }
    }
  });
  it("unknown codes and statuses fall back to the generic text with the code kept, never to success", () => {
    for (const [s, c] of [[418, "teapot"], [413, "request_too_large"], [400, "request_failed"], [409, "brand_new_code"], [404, "unknown"]] as const) {
      expect(mapChequeRefusal(s, c)).toMatchObject({ kind: "fallback", messageKey: "error.generic", showCode: true, retry: true });
    }
  });
  it("a code under the wrong status is not trusted (501 other code, 404 branch_inactive)", () => {
    expect(mapChequeRefusal(501, "other").kind).toBe("fallback");
    expect(mapChequeRefusal(404, "branch_inactive").kind).toBe("fallback");
  });
});

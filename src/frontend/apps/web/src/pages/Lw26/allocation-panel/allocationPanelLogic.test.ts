import { describe, expect, it } from "vitest";
import { ApiError } from "../../../../../../packages/api-client/src/index";
import { mapAllocationReadError } from "../../../../../../packages/api-client/src/lw/allocationRead";
import { PANEL_ACTIONS, canShowAllocationsTab, counterpartOf, displayDigits, failureKey, initialLoad, onActive, onDocumentChange, onRefresh, partialNoticeKey, viewOf } from "./allocationPanelLogic";
const LATIN = { numeralSystem: "latin" } as const;
const ARABIC = { numeralSystem: "arabic-indic" } as const;

const D = "11111111-1111-4111-8111-111111111111";
const T = "22222222-2222-4222-8222-222222222222";
const V = "33333333-3333-4333-8333-333333333333";
const S = "44444444-4444-4444-8444-444444444444";
const rec = (o: object) => ({ id: "x", kind: "approval", direction: "receivable", sourceKind: "document", voucherId: null, sourceDocumentId: null, targetDocumentId: T, partyId: D, currency: "USD", amount: "0.1", refId: null, allocationId: null, reason: null, actorId: null, createdAtUtc: "t", remaining: null, ...o });

describe("counterpartOf", () => {
  it("open document is the target: counterpart is the voucher, else the source document", () => {
    expect(counterpartOf({ voucherId: V, sourceDocumentId: null, targetDocumentId: D }, D)).toEqual({ kind: "voucher", id: V });
    expect(counterpartOf({ voucherId: null, sourceDocumentId: S, targetDocumentId: D }, D)).toEqual({ kind: "document", id: S });
    expect(counterpartOf({ voucherId: V, sourceDocumentId: S, targetDocumentId: D }, D)).toEqual({ kind: "voucher", id: V });
    expect(counterpartOf({ voucherId: null, sourceDocumentId: null, targetDocumentId: D }, D)).toEqual({ kind: "none" });
  });
  it("open document is the source: counterpart is the target document", () => {
    expect(counterpartOf({ voucherId: null, sourceDocumentId: D, targetDocumentId: T }, D)).toEqual({ kind: "document", id: T });
  });
  it("compares ids case-insensitively", () => {
    expect(counterpartOf({ voucherId: V, sourceDocumentId: null, targetDocumentId: D.toUpperCase() }, D)).toEqual({ kind: "voucher", id: V });
  });
});

describe("canShowAllocationsTab", () => {
  it("is true only when saved, allocatable AND viewable (all eight combinations)", () => {
    const vals = [true, false];
    for (const saved of vals) for (const allocatable of vals) for (const canView of vals) expect(canShowAllocationsTab({ saved, allocatable, canView })).toBe(saved && allocatable && canView);
  });
  it("unknown values hide the tab", () => {
    expect(canShowAllocationsTab({ saved: true, allocatable: undefined, canView: true })).toBe(false);
    expect(canShowAllocationsTab({ saved: true, allocatable: true, canView: null })).toBe(false);
    expect(canShowAllocationsTab({ saved: undefined, allocatable: true, canView: true })).toBe(false);
  });
});

describe("lazy loading (H1)", () => {
  it("no fetch before activation, exactly one at the first activation, none on later activations", () => {
    let s = initialLoad;
    expect(onActive(s, false)).toEqual({ state: s, fetch: false });
    const a = onActive(s, true);
    expect(a.fetch).toBe(true);
    const b = onActive(a.state, false);
    const c = onActive(b.state, true);
    expect(c.fetch).toBe(false);
  });
  it("refresh is explicit and only after activation; a document change starts over", () => {
    expect(onRefresh(initialLoad).fetch).toBe(false);
    const a = onActive(initialLoad, true).state;
    expect(onRefresh(a).fetch).toBe(true);
    expect(onDocumentChange()).toEqual(initialLoad);
    expect(onActive(onDocumentChange(), true).fetch).toBe(true);
  });
});

describe("views and notices (H5, H7)", () => {
  it("loading, empty, rows and failed", () => {
    expect(viewOf(null)).toEqual({ kind: "loading" });
    expect(viewOf({ partialScope: false, allocations: [] })).toEqual({ kind: "empty", partialScope: false });
    expect(viewOf({ partialScope: true, allocations: [rec({})] }).kind).toBe("rows");
    expect(viewOf({ kind: "denied" })).toEqual({ kind: "failed", state: { kind: "denied" } });
  });
  it("partialScope shows the one notice (no count), absent otherwise; failures have none", () => {
    expect(partialNoticeKey(viewOf({ partialScope: true, allocations: [] }))).toBe("lwb1.alloc.partial");
    expect(partialNoticeKey(viewOf({ partialScope: true, allocations: [rec({})] }))).toBe("lwb1.alloc.partial");
    expect(partialNoticeKey(viewOf({ partialScope: false, allocations: [rec({})] }))).toBeNull();
    expect(partialNoticeKey(viewOf({ kind: "denied" }))).toBeNull();
    expect(JSON.stringify(viewOf({ partialScope: true, allocations: [] }))).not.toMatch(/hidden|count/i);
  });
  it("each failure state has its own key and 401/403/404/409/400/501/5xx are distinct where the design says so", () => {
    const keys = [new ApiError(401, "u"), new ApiError(403, "forbidden"), new ApiError(404, "not_found"), new ApiError(409, "allocation_voucher_party_missing"), new ApiError(400, "validation_failed"), new ApiError(501, "g"), new ApiError(500, "e")].map((e) => failureKey(mapAllocationReadError(e)));
    expect(new Set(keys).size).toBe(7 - 0);
    expect(keys[1]).toBe("lwb1.alloc.error.forbidden");
    expect(keys[6]).toBe("error.generic");
  });
});

describe("amount display (H6)", () => {
  it("only digits are localised; the string is never parsed", () => {
    for (const a of ["0.1", "0.2", "0.123456", "123456789012345678.123456"]) {
      expect(displayDigits(a, LATIN)).toBe(a);
      const ar = displayDigits(a, ARABIC);
      expect(ar.replace(/[\u0660-\u0669]/g, (c) => String(c.charCodeAt(0) - 0x0660))).toBe(a);
      expect(ar).not.toMatch(/[0-9]/);
    }
    expect(displayDigits("0.30000000000000004", ARABIC)).toBe("٠." + "٣" + "٠".repeat(15) + "٤");
  });
});

describe("read-only (H8)", () => {
  it("offers only refresh, details and close", () => {
    expect([...PANEL_ACTIONS]).toEqual(["refresh", "details", "close"]);
    expect(PANEL_ACTIONS.join(" ")).not.toMatch(/allocate|approve|unallocate|apply|request|delete|save/);
  });
});

describe("displayDigits follows the company numeral system, not the UI language (Q-L36 review M1)", () => {
  it("keeps Latin digits under the default company format whatever the UI language", () => {
    expect(displayDigits("1250.75", LATIN)).toBe("1250.75");
  });
  it("uses Arabic-Indic digits only when the company format says so", () => {
    expect(displayDigits("1250.75", ARABIC)).toBe("١٢٥٠.٧٥");
  });
});

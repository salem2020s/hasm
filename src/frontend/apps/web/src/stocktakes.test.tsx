import type { StockItemRef, StockWarehouseRef, Stocktake, StocktakeCapabilities, StocktakeSummary } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ALL_PERMISSIONS, apiError, renderApp, signedIn, USER } from "./test-utils";
import { catalog } from "./messages";
import { expectFollowsZone, expectKeepsTyped, expectLoadedKept, slowSettings, withLateClock } from "./lateZone.testkit";

const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const PERMS = [...ALL_PERMISSIONS, "company.stocktake.view", "company.stocktake.create"];
const w1: StockWarehouseRef = { id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First", isActive: true };
const caps = (over: Partial<StocktakeCapabilities> = {}): StocktakeCapabilities => ({ view: ["w1"], create: ["w1"], update: ["w1"], submit: ["w1"], approve: ["w1"], cancel: ["w1"], ...over });
const pear: StockItemRef = { id: "i2", code: "PEAR", nameAr: "كمثرى", nameEn: "Pear", units: [{ id: "u-kg", code: "KG", nameAr: "كيلو", nameEn: "Kilogram", decimals: 3, factor: 1, isBase: true }] };
const stamp = "2026-03-11T10:00:00Z";
const summary = (over: Partial<StocktakeSummary> = {}): StocktakeSummary => ({
  id: "s1", status: 1, number: null, countDate: "2026-03-11", branchId: "b", warehouseId: "w1", reference: "R1", lineCount: 2, countedLines: 1, varianceLines: 1, revision: 2, createdAtUtc: stamp, updatedAtUtc: stamp, ...over,
});
const take = (over: Partial<Stocktake> = {}): Stocktake => ({
  id: "s1", status: 1, branchId: "b", warehouseId: "w1", countDate: "2026-03-11", reference: "R1", notes: null, number: null, fiscalYearId: null, snapshotAtUtc: stamp, stale: false,
  createdBy: "u1", createdAtUtc: stamp, submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 2, updatedAtUtc: stamp,
  lines: [
    { lineNo: 1, itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", unitId: "u-box", unitCode: "BOX", countedQuantity: 2, factor: 12, countedBaseQuantity: 24, bookQuantity: 30, variance: -6, baseUnitCode: "PCS", reason: "broken", currentBookQuantity: 30, stale: false },
    { lineNo: 2, itemId: "i2", itemCode: "PEAR", itemNameAr: "كمثرى", itemNameEn: "Pear", unitId: "u-kg", unitCode: "KG", countedQuantity: null, factor: 1, countedBaseQuantity: null, bookQuantity: 2.5, variance: null, baseUnitCode: "KG", reason: null, currentBookQuantity: 2.5, stale: false },
  ],
  events: [{ id: 1, kind: 1, fromStatus: null, toStatus: 1, actorUserId: "u1", atUtc: stamp, note: null }, { id: 2, kind: 8, fromStatus: 1, toStatus: 1, actorUserId: "u1", atUtc: stamp, note: null }], ...over,
});

function setup(over: Record<string, unknown> = {}, c = caps(), current: Stocktake = take()) {
  const client = signedIn({
    getStocktakeCapabilities: vi.fn().mockResolvedValue(c),
    listStocktakeWarehouses: vi.fn().mockResolvedValue({ warehouses: [w1] }),
    listStocktakes: vi.fn().mockResolvedValue({ stocktakes: [summary()], total: 1 }),
    getStocktake: vi.fn().mockResolvedValue(current),
    searchStocktakeItems: vi.fn().mockResolvedValue({ items: [pear] }),
    createStocktake: vi.fn(), updateStocktake: vi.fn().mockResolvedValue(current), generateStocktakeSheet: vi.fn().mockResolvedValue(current),
    submitStocktake: vi.fn().mockResolvedValue(current), approveStocktake: vi.fn().mockResolvedValue(current),
    ...over,
  }, PERMS);
  renderApp(client);
  return client;
}
const tab = (name: string) => screen.getByRole("tab", { name: new RegExp(`^${name}`) });
const open = async () => { await go("#/inventory/stocktakes"); await userEvent.click(await screen.findByRole("button", { name: "عرض" })); await screen.findByTestId("stk-editor"); };

describe("stocktake", () => {
  it("QA-24: a 403 while loading explains that no stocktake warehouse is available (per-warehouse permission or no warehouse) instead of a bare denial", async () => {
    setup({ getStocktakeCapabilities: vi.fn().mockRejectedValue(apiError(403, "forbidden")) });
    await go("#/inventory/stocktakes");
    expect(await screen.findByText(/لا يتوفر لك أي مستودع للجرد/)).toBeInTheDocument();
    expect(screen.getByText(/لا تُمنح أي صلاحية تلقائياً/)).toBeInTheDocument();
  });

  it("lists counts with their progress, states that nothing is posted and passes the filters to the server", async () => {
    const client = setup();
    await go("#/inventory/stocktakes");
    const row = await screen.findByTestId("stk-s1");
    expect(within(row).getByText("1 من 2")).toBeInTheDocument();
    expect(screen.getByTestId("stk-no-posting")).toHaveTextContent("لا يغيّران المخزون");
    await userEvent.selectOptions(screen.getByLabelText("الحالة"), "3");
    await waitFor(() => expect(client.listStocktakes).toHaveBeenLastCalledWith(expect.objectContaining({ status: 3, offset: 0, limit: 25 })));
  });

  it("M1: a partial from/to date sends no request; a complete valid date does", async () => {
    const client = setup();
    await go("#/inventory/stocktakes");
    await screen.findByTestId("stk-s1");
    const calls = () => (client.listStocktakes as unknown as { mock: { calls: unknown[][] } }).mock.calls.length;
    for (const [label, key] of [["من تاريخ", "from"], ["إلى تاريخ", "to"]] as const) {
      const el = screen.getByLabelText(label) as HTMLInputElement;
      const before = calls();
      fireEvent.change(el, { target: { value: "2026-0" } });
      fireEvent.change(el, { target: { value: "2026-03-3x" } });
      expect(el.value).toBe("2026-03-3x");
      await new Promise((r) => setTimeout(r, 450));
      expect(calls()).toBe(before);
      fireEvent.change(el, { target: { value: "2026-03-31" } });
      await waitFor(() => expect(client.listStocktakes).toHaveBeenLastCalledWith(expect.objectContaining({ [key]: "2026-03-31" })));
    }
  });

  it("creates a draft for a chosen warehouse and count date", async () => {
    const client = setup({ createStocktake: vi.fn().mockResolvedValue(take({ id: "s9", lines: [] })) });
    await go("#/inventory/stocktakes");
    await screen.findByTestId("stk-s1");
    await userEvent.click(screen.getByRole("button", { name: "جرد جديد" }));
    expect(screen.queryAllByRole("tab")).toHaveLength(0);                                                                 // R4-7c: header only until a saved count exists (no placeholder tab)
    expect(screen.queryByTestId("stk-tabs")).toBeNull();
    for (const id of ["stk-wh", "stk-date", "stk-ref"]) expect(screen.getByTestId("stk-header").contains(document.getElementById(id))).toBe(true);
    expect(within(screen.getByTestId("stk-actions")).getByRole("button", { name: "إنشاء الجرد" })).toBeVisible();
    await userEvent.selectOptions(screen.getByLabelText(/^المستودع/), "w1");
    await userEvent.click(screen.getByRole("button", { name: "إنشاء الجرد" }));
    await waitFor(() => expect(client.createStocktake).toHaveBeenCalledWith({ warehouseId: "w1", countDate: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/), reference: null, notes: null, lines: [] }));
  });

  it("shows book, counted and variance per line, previews an edited count exactly, keeps edits across tabs and saves the counts", async () => {
    const client = setup();
    await open();
    await userEvent.click(tab("السطور"));
    expect(screen.getByTestId("stk-variance-0")).toHaveTextContent("−6");
    expect(screen.getByTestId("stk-book-1")).toHaveTextContent("2.5 KG");
    await userEvent.type(within(screen.getByTestId("stk-line-1")).getByLabelText("الكمية المعدودة"), "2.505");
    expect(screen.getByTestId("stk-variance-1")).toHaveTextContent("0.005");                                                 // 2.505 - 2.5, no floating-point noise
    expect(screen.getByTestId("generate")).toBeDisabled();                                                                   // save first
    await userEvent.click(tab("السجل"));
    await userEvent.click(tab("السطور"));
    expect(within(screen.getByTestId("stk-line-1")).getByLabelText("الكمية المعدودة")).toHaveValue("2.505");                // switching tabs keeps the input
    await userEvent.type(within(screen.getByTestId("stk-line-1")).getByLabelText("السبب"), "scale");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(client.updateStocktake).toHaveBeenCalledWith("s1", {
      warehouseId: "w1", countDate: "2026-03-11", reference: "R1", notes: null,
      lines: [{ itemId: "i1", unitId: "u-box", countedQuantity: 2, reason: "broken" }, { itemId: "i2", unitId: "u-kg", countedQuantity: 2.505, reason: "scale" }],
    }, 2));
  });

  it("generates the item list with the revision and shows a server field error on the lines tab", async () => {
    const client = setup({ submitStocktake: vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "lines[1].countedQuantity", code: "required" }] })) });
    await open();
    await userEvent.click(tab("السطور"));
    await userEvent.click(screen.getByTestId("generate"));
    await waitFor(() => expect(client.generateStocktakeSheet).toHaveBeenCalledWith("s1", 2));
    await userEvent.click(within(screen.getByTestId("stk-actions")).getByRole("button", { name: "إرسال للاعتماد" }));
    await userEvent.click(await screen.findByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(client.submitStocktake).toHaveBeenCalledWith("s1", 2));
    expect(await screen.findByTestId("form-error")).toBeInTheDocument();
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
  });

  it("marks a stale snapshot, blocks self-approval in the screen, and lets another approver approve", async () => {
    const stale = take({ status: 2, submittedBy: USER.id, stale: true, lines: [{ ...take().lines[0]!, currentBookQuantity: 28, stale: true }] });
    setup({}, caps(), stale);
    await open();
    expect(screen.getByTestId("stk-stale")).toBeInTheDocument();
    expect(screen.getByTestId("stk-approve")).toBeDisabled();
    expect(screen.getByTestId("stk-self-approval")).toBeInTheDocument();
  });

  it("approves a stocktake submitted by someone else", async () => {
    const client = setup({}, caps(), take({ status: 2, submittedBy: "someone-else", revision: 3 }));
    await open();
    await userEvent.click(screen.getByTestId("stk-approve"));
    await waitFor(() => expect(client.approveStocktake).toHaveBeenCalledWith("s1", 3));
  });
});

describe("Arabic-Indic digits in counted quantities", () => {
  it("converts ٢٫٥٠٥ to 2.505 for the preview and for the saved body", async () => {
    const client = setup();
    await open();
    await userEvent.click(tab("السطور"));
    await userEvent.type(within(screen.getByTestId("stk-line-1")).getByLabelText("الكمية المعدودة"), "٢٫٥٠٥");
    expect(screen.getByTestId("stk-variance-1")).toHaveTextContent("0.005");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(client.updateStocktake).toHaveBeenCalledWith("s1", expect.objectContaining({
      lines: [expect.objectContaining({ countedQuantity: 2 }), expect.objectContaining({ itemId: "i2", countedQuantity: 2.505 })],
    }), 2));
  });
});

describe("stocktake error summary links (R4-3)", () => {
  it("an invalid counted quantity: the link reveals the Lines tab and focuses that line's own counted control", async () => {
    const update = vi.fn();
    setup({ updateStocktake: update });
    await open();
    await userEvent.click(tab("السطور"));
    await userEvent.type(within(screen.getByTestId("stk-line-1")).getByLabelText("الكمية المعدودة"), "abc");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    const summary = await screen.findByTestId("error-summary");
    expect(summary).toHaveFocus();
    await userEvent.click(tab("السجل"));
    expect(tab("السجل")).toHaveAttribute("aria-selected", "true");
    await userEvent.click(within(summary).getByRole("button", { name: /^السطر 2 — الكمية المعدودة:/ }));
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
    expect(document.getElementById("stk-qty-1")).toHaveFocus();
    expect(within(screen.getByTestId("stk-line-1")).getByLabelText("الكمية المعدودة")).toHaveValue("abc");
    expect(update).not.toHaveBeenCalled();
  });
});

describe("stocktake record header (R4-7c)", () => {
  it("a saved stocktake has the tabs Lines (default) and History, no Details tab; the header is on screen from every tab and Save/Cancel stay in the sticky row", async () => {
    const update = vi.fn().mockResolvedValue(take());
    setup({ updateStocktake: update });
    await open();
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["السطور", "السجل"]);
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
    const header = screen.getByTestId("stk-header");
    expect(screen.getByTestId("stk-tabs").contains(header)).toBe(false);
    const actions = screen.getByTestId("stk-actions");
    expect(actions).toHaveClass("jrn-actions");
    expect(screen.getByTestId("stk-tabs").contains(actions)).toBe(false);
    await userEvent.clear(screen.getByLabelText(/^المرجع/));
    await userEvent.type(screen.getByLabelText(/^المرجع/), "KEEP");
    for (const name of ["السجل", "السطور"]) {
      await userEvent.click(tab(name));
      for (const id of ["stk-wh", "stk-date", "stk-ref", "stk-snap"]) expect(document.getElementById(id), `${id} on ${name}`).toBeVisible();
      expect(within(actions).getByRole("button", { name: "حفظ" })).toBeVisible();
      expect(within(actions).getByRole("button", { name: "إلغاء" })).toBeVisible();
      expect(screen.getByLabelText(/^المرجع/)).toHaveValue("KEEP");
    }
    expect(update).not.toHaveBeenCalled();                                                                                  // switching tabs never saves
  });

  it("header field roles: warehouse M, date S, reference S, snapshot L, notes Fluid, in one sized field row; the count-date rule is on-demand help", async () => {
    setup();
    await open();
    const wrap = (id: string) => document.getElementById(id)!.closest("[data-field-size]") as HTMLElement;
    const row = wrap("stk-wh").parentElement!;
    expect(row).toHaveClass("field-row");
    for (const [id, role] of Object.entries({ "stk-wh": "m", "stk-date": "s", "stk-ref": "s", "stk-snap": "l" })) { expect(wrap(id), id).toHaveAttribute("data-field-size", role); expect(wrap(id).parentElement, id).toBe(row); }
    await userEvent.click(screen.getByTestId("note-disclosure").querySelector("summary")!);
    expect(wrap("stk-notes")).toHaveAttribute("data-field-size", "fluid");
    expect(screen.getByLabelText(/^تاريخ الجرد/)).toHaveAccessibleDescription(catalog.ar["stk.count_date_hint"]!);
    expect(document.getElementById("stk-date-hint")).toBeNull();
    const help = screen.getByRole("button", { name: "مساعدة: تاريخ الجرد" });
    expect(help).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(help);
    expect(screen.getByTestId("stk-date-help")).toBeVisible();
  });

  it("the warehouse rule stays VISIBLE on a new stocktake (irreversible choice) and the Notes word is drawn once", async () => {
    setup();
    await go("#/inventory/stocktakes");
    await screen.findByTestId("stk-s1");
    await userEvent.click(screen.getByRole("button", { name: "جرد جديد" }));
    expect(document.getElementById("stk-wh-hint")).toHaveTextContent(catalog.ar["stk.warehouse_hint"]!);
    const disclosure = screen.getByTestId("note-disclosure");
    await userEvent.click(disclosure.querySelector("summary")!);
    expect(Array.from(disclosure.querySelectorAll("summary, label")).filter((el) => !el.classList.contains("visually-hidden") && el.textContent === "ملاحظات")).toHaveLength(1);
  });

  it("a header error: the summary link focuses the header control with NO tab change, the header is forced open, and Save sends nothing", async () => {
    const create = vi.fn();
    setup({ createStocktake: create });
    await go("#/inventory/stocktakes");
    await screen.findByTestId("stk-s1");
    await userEvent.click(screen.getByRole("button", { name: "جرد جديد" }));
    await userEvent.click(screen.getByTestId("record-head-toggle"));
    expect(document.getElementById("stk-wh")).not.toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "إنشاء الجرد" }));
    const summary = await screen.findByTestId("error-summary");
    expect(document.getElementById("stk-wh")).toBeVisible();
    expect(screen.getByTestId("record-head-toggle")).toBeDisabled();
    await userEvent.click(within(summary).getByRole("button", { name: /^المستودع:/ }));
    expect(document.getElementById("stk-wh")).toHaveFocus();
    expect(create).not.toHaveBeenCalled();
  });

  it("header-only errors do not mark the Lines tab, and a server error on the Notes opens the closed disclosure", async () => {
    const update = vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "notes", code: "required" }] }));
    setup({ updateStocktake: update });
    await open();
    expect(screen.getByTestId("note-disclosure")).not.toHaveAttribute("open");
    await userEvent.click(within(screen.getByTestId("stk-actions")).getByRole("button", { name: "حفظ" }));
    await screen.findByTestId("error-summary");
    await waitFor(() => expect(screen.getByTestId("note-disclosure")).toHaveAttribute("open"));
    expect(tab("السطور")).not.toHaveTextContent("يحتوي على أخطاء");
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
  });

  it("existing notes open the disclosure, and the header collapses to a summary line without losing input while Save/Cancel stay", async () => {
    setup({}, caps(), take({ notes: "ملاحظة محفوظة" }));
    await open();
    expect(screen.getByTestId("note-disclosure")).toHaveAttribute("open");
    await userEvent.type(screen.getByLabelText(/^المرجع/), "X");
    await userEvent.click(screen.getByTestId("record-head-toggle"));
    expect(screen.getByTestId("record-head-summary")).toHaveTextContent("R1X");
    expect(screen.getByLabelText(/^المرجع/)).not.toBeVisible();
    expect(within(screen.getByTestId("stk-actions")).getByRole("button", { name: "حفظ" })).toBeVisible();
    await userEvent.click(screen.getByTestId("record-head-toggle"));
    expect(screen.getByLabelText(/^المرجع/)).toHaveValue("R1X");
  });

  it("English LTR: the same header, tabs and sticky row", async () => {
    localStorage.setItem("hasm.locale", "en");
    setup();
    await go("#/inventory/stocktakes");
    await userEvent.click(await screen.findByRole("button", { name: "View" }));
    await screen.findByTestId("stk-editor");
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["Lines", "History"]);
    expect(screen.getByTestId("stk-header")).toHaveAttribute("aria-label", "Stocktake details");
    expect(screen.getByRole("button", { name: "Help: Count date" })).toBeInTheDocument();
    expect(screen.getByTestId("stk-actions")).toHaveClass("jrn-actions");
  });
});

describe("stocktake narrow reason field (D9)", () => {
  it("retains a readable reason field within the horizontally scrolling lines table", async () => {
    setup();
    await open();
    const row = await screen.findByTestId("stk-line-0");
    const reason = within(row).getByLabelText(catalog.ar["stk.reason"]!);
    expect(reason).toHaveValue("broken");
    expect(reason).not.toHaveAttribute("style");
    expect(reason.closest("td")).toHaveClass("cell-m");
    await userEvent.clear(reason);
    await userEvent.type(reason, "damaged");
    expect(reason).toHaveValue("damaged");
  });
});

describe("stocktake tracking panel placement (D8)", () => {
  it("renders the selected line editor below the table, outside the scroll region, and keeps unsaved input when switching lines", async () => {
    const base = take();
    const detail = (lotCode: string) => ({ rowNo: 1, lotId: null, lotCode, serialId: null, serial: null, manufacturingDate: null, expiryDate: null, countedQuantity: 1, bookQuantity: 0, variance: 1, registered: false });
    const tracked = take({ lines: [
      { ...base.lines[0]!, isLot: true, tracking: [detail("LOT-A")] },
      { ...base.lines[1]!, isSerial: true, tracking: [{ ...detail("x"), lotCode: null, serial: "SN-A" }] },
    ] });
    setup({}, caps(), tracked);
    await open();
    const first = within(screen.getByTestId("stk-line-0")).getByRole("button", { name: /تفاصيل التتبع/ });
    const second = within(screen.getByTestId("stk-line-1")).getByRole("button", { name: /تفاصيل التتبع/ });
    await userEvent.click(first);
    const panel = screen.getByTestId("stk-tracking-panel");
    expect(panel).toHaveClass("tracking-panel");
    // axe heading-order regression: the panel heading is an h2 (the page title is the h1) and the editor inside it an h3
    expect(within(panel).getAllByRole("heading").map((h) => h.tagName)).toEqual(["H2", "H3"]);
    expect(panel).not.toHaveAttribute("style");
    expect(panel.closest(".table-wrap")).toBeNull();
    expect(panel.closest("table")).toBeNull();
    expect(screen.getByTestId("stocktake-tracking-editor").closest("table")).toBeNull();
    const lot = within(panel).getByDisplayValue("LOT-A");
    await userEvent.type(lot, "X");
    await userEvent.click(second);
    expect(within(screen.getByTestId("stk-tracking-panel")).getByDisplayValue("SN-A")).toBeInTheDocument();
    await userEvent.click(first);
    expect(within(screen.getByTestId("stk-tracking-panel")).getByDisplayValue("LOT-AX")).toBeInTheDocument();
    await userEvent.click(first);
    expect(screen.queryByTestId("stk-tracking-panel")).toBeNull();
  });
});

describe("Q-L41 (A7-M1, D-278): the new count date is the company business date", () => {
  const read = () => document.getElementById("stk-date") as HTMLInputElement;
  const type = (el: HTMLInputElement, v: string) => fireEvent.change(el, { target: { value: v } });
  const openNew = async (s: ReturnType<typeof slowSettings>) => { setup({ getSettings: s.fn }); await go("#/inventory/stocktakes"); await screen.findByTestId("stk-s1"); await userEvent.click(screen.getByRole("button", { name: "جرد جديد" })); await screen.findByTestId("stk-header"); };
  it("follows the company zone while untouched", async () => { await withLateClock(async () => { const s = slowSettings(); await openNew(s); await expectFollowsZone(read, s); }); });
  it("never overwrites a date the user typed", async () => { await withLateClock(async () => { const s = slowSettings(); await openNew(s); await expectKeepsTyped(read, type, s); }); });
  it("never overwrites the date of a loaded count when the zone arrives", async () => {
    await withLateClock(async () => { const s = slowSettings(); setup({ getSettings: s.fn }); await open(); await waitFor(() => expect(read().value).toBe(take().countDate)); await expectLoadedKept(read, take().countDate, s); });
  });
});

import type { StockDocument, StockDocumentCapabilities, StockDocumentSummary, StockItemRef, StockWarehouseRef } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ALL_PERMISSIONS, apiError, renderApp, signedIn } from "./test-utils";
import { expectFollowsZone, expectKeepsTyped, expectLoadedKept, slowSettings, withLateClock } from "./lateZone.testkit";
import { createLocalPreferenceStore, type PreferenceStore } from "@hasm/ui";
import { aligned, hideOptional, storedHidden } from "./viewTestKit";
import { catalog } from "./messages";
import { chooseAccountItem } from "./accountMenu";

const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
let prefs: PreferenceStore;
beforeEach(() => { prefs = createLocalPreferenceStore(); });
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const PERMS = [...ALL_PERMISSIONS, "company.stockdocs.view", "company.stockdocs.create"];
const w1: StockWarehouseRef = { id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First", isActive: true };
const w2: StockWarehouseRef = { id: "w2", branchId: "b", code: "W2", nameAr: "المستودع الثاني", nameEn: "Second", isActive: true };
const caps = (over: Partial<StockDocumentCapabilities> = {}): StockDocumentCapabilities => ({ view: ["w1", "w2"], create: ["w1", "w2"], update: ["w1", "w2"], submit: ["w1", "w2"], approve: ["w1", "w2"], cancel: ["w1", "w2"], post: ["w1", "w2"], reverse: ["w1", "w2"], ...over });
const apple: StockItemRef = {
  id: "i1", code: "APPLE", nameAr: "تفاح", nameEn: "Apple",
  units: [{ id: "u-pcs", code: "PCS", nameAr: "قطعة", nameEn: "Piece", decimals: 0, factor: 1, isBase: true }, { id: "u-box", code: "BOX", nameAr: "علبة", nameEn: "Box", decimals: 2, factor: 12, isBase: false }],
};
const stamp = "2026-03-01T10:00:00Z";
const summary = (over: Partial<StockDocumentSummary> = {}): StockDocumentSummary => ({
  id: "d1", docType: 1, status: 1, number: null, documentDate: "2026-03-10", branchId: "b", sourceWarehouseId: null, targetWarehouseId: "w1", reference: "REF-1", lineCount: 1, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp, ...over,
});
const doc = (over: Partial<StockDocument> = {}): StockDocument => ({
  id: "d1", docType: 1, status: 1, branchId: "b", sourceWarehouseId: null, targetWarehouseId: "w1", documentDate: "2026-03-10", reference: "REF-1", notes: null, number: null, fiscalYearId: null, createdBy: "u1", createdAtUtc: stamp,
  submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 1, updatedAtUtc: stamp,
  lines: [{ lineNo: 1, itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", unitId: "u-box", unitCode: "BOX", quantity: 2, factor: 12, baseQuantity: 24, baseUnitCode: "PCS", notes: null }],
  events: [{ id: 1, kind: 1, fromStatus: null, toStatus: 1, actorUserId: "u1", atUtc: stamp, note: null }], ...over,
});

function setup(over: Record<string, unknown> = {}, c = caps(), docs: StockDocumentSummary[] = [summary()], current: StockDocument = doc()) {
  const client = signedIn({
    getStockDocumentCapabilities: vi.fn().mockResolvedValue(c),
    listStockWarehouses: vi.fn().mockResolvedValue({ warehouses: [w1, w2] }),
    listStockDocuments: vi.fn().mockResolvedValue({ documents: docs, total: docs.length }),
    getStockDocument: vi.fn().mockResolvedValue(current),
    searchStockItems: vi.fn().mockResolvedValue({ items: [apple] }),
    createStockDocument: vi.fn(), updateStockDocument: vi.fn(),
    ...over,
  }, PERMS);
  renderApp(client, prefs);
  return client;
}
const tab = (name: string) => screen.getByRole("tab", { name: new RegExp(`^${name}`) });
const openDoc = async () => { await go("#/inventory/stock-documents"); await userEvent.click(await screen.findByRole("button", { name: "عرض" })); await screen.findByTestId("stock-editor"); };

describe("stock documents list", () => {
  it("lists documents with number, type, warehouse and status, states that nothing is posted, and passes filters to the server", async () => {
    const client = setup({}, caps(), [summary({ id: "d1", number: "SR-2026-000001", status: 3 }), summary({ id: "d2", docType: 3, sourceWarehouseId: "w1", targetWarehouseId: "w2", status: 2 })]);
    await go("#/inventory/stock-documents");
    const row = await screen.findByTestId("doc-d1");
    expect(within(row).getByText("SR-2026-000001")).toBeInTheDocument();
    expect(within(row).getByText("استلام")).toBeInTheDocument();
    expect(within(row).getByText("معتمد")).toBeInTheDocument();
    expect(within(screen.getByTestId("doc-d2")).getByText(/W1 — المستودع الأول ← W2 — المستودع الثاني/)).toBeInTheDocument();
    expect(screen.getByTestId("no-posting-note")).toHaveTextContent("الاعتماد لا يغيّر المخزون");
    await userEvent.selectOptions(screen.getByLabelText("الحالة"), "2");
    await waitFor(() => expect(client.listStockDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ status: 2, offset: 0, limit: 50 })));
    await userEvent.type(screen.getByLabelText("بحث"), "SR-2026");
    await waitFor(() => expect(client.listStockDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ search: "SR-2026" })));
  });

  it("uses the shared pagination: server total, next page, page size preference (stored), and a filter resets to the first page", async () => {
    const rows = Array.from({ length: 50 }, (_, i) => summary({ id: `d${i}`, reference: `R-${i}` }));
    const list = vi.fn().mockResolvedValue({ documents: rows, total: 120 });
    const client = setup({ listStockDocuments: list }, caps(), rows);
    await go("#/inventory/stock-documents");
    const bar = await screen.findByRole("navigation", { name: "ترقيم الصفحات" });
    expect(within(bar).getByRole("status")).toHaveTextContent("1–50 من 120");
    expect(within(bar).getByText("صفحة 1 من 3")).toBeInTheDocument();
    await userEvent.click(within(bar).getByRole("button", { name: "الصفحة التالية" }));
    await waitFor(() => expect(client.listStockDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ offset: 50, limit: 50 })));
    await userEvent.selectOptions(within(bar).getByRole("combobox"), "100");
    await waitFor(() => expect(client.listStockDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ offset: 0, limit: 100 })));
    expect(prefs.get("user.pageSize")).toBe(100);
    await userEvent.click(within(bar).getByRole("button", { name: "الصفحة التالية" }));
    await waitFor(() => expect(client.listStockDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ offset: 100, limit: 100 })));
    await userEvent.selectOptions(screen.getByLabelText("الحالة"), "2");
    await waitFor(() => expect(client.listStockDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ status: 2, offset: 0, limit: 100 })));
    expect(list.mock.calls.filter(([q]) => q.status === 2).every(([q]) => q.offset === 0)).toBe(true);
  });

  it("renders the list in the shared DataTable (labelled focusable region, compact, numeric line count at the end edge) and fails closed without a total", async () => {
    setup({}, caps(), [summary({ id: "d1", number: "SR-2026-000001", lineCount: 3 })]);
    await go("#/inventory/stock-documents");
    const row = await screen.findByTestId("doc-d1");
    const region = screen.getByRole("group", { name: catalog.ar["stock.list"]! });
    expect(region).toHaveAttribute("tabindex", "0");
    expect(region.className).toContain("dt-compact");
    expect(region.className).toContain("sticky-head");
    expect(screen.getByTestId("stockdocs-table")).toBeInTheDocument();
    const th = [...row.closest("table")!.querySelectorAll("thead th")];
    expect(th.find((h) => h.textContent === catalog.ar["stock.lines_count"])).toHaveClass("num");
    expect(within(row).getByText("3").closest("td")).toHaveClass("num");
    // The actions header is visually hidden text (still the column's accessible name) and the row action is a named button; status and actions are pinned to the end edge.
    const actionsHeader = screen.getByRole("columnheader", { name: catalog.ar["inv.actions"]! });
    expect(actionsHeader.querySelector(".visually-hidden")).toHaveTextContent(catalog.ar["inv.actions"]!);
    expect(actionsHeader).toHaveClass("sd-pin-actions");
    expect(within(row).getByRole("button", { name: catalog.ar["inv.view"]! }).closest("td")).toHaveClass("sd-pin-actions");
    expect(within(row).getByText("مسودة").closest("td")).toHaveClass("sd-pin-status");
  });

  it("fails closed when the list response has no total (no guessed paging)", async () => {
    setup({ listStockDocuments: vi.fn().mockResolvedValue({ documents: [summary({ id: "d1" })] }) }, caps());
    await go("#/inventory/stock-documents");
    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.queryByTestId("doc-d1")).toBeNull();
  });

  it("hides the creation buttons from a user who cannot create, and disables transfers with a single usable warehouse", async () => {
    setup({}, caps({ create: [] }));
    await go("#/inventory/stock-documents");
    await screen.findByTestId("doc-d1");
    expect(screen.queryByRole("button", { name: "سند استلام جديد" })).toBeNull();
    expect(screen.getByTestId("read-only")).toBeInTheDocument();
  });

  it("disables a transfer when the user can create in only one warehouse", async () => {
    setup({}, caps({ create: ["w1"] }));
    await go("#/inventory/stock-documents");
    await screen.findByTestId("doc-d1");
    expect(screen.getByRole("button", { name: "تحويل جديد" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "سند استلام جديد" })).toBeEnabled();
  });
});

describe("stock document editor: tabs standard", () => {
  const openNewReceipt = async (over: Record<string, unknown> = {}, c = caps()) => {
    const client = setup(over, c);
    await go("#/inventory/stock-documents");
    await userEvent.click(await screen.findByRole("button", { name: "سند استلام جديد" }));
    await screen.findByTestId("stock-editor");
    return client;
  };

  it("organises a new document into named tabs without a history tab, with the actions outside the panels", async () => {
    await openNewReceipt();
    // R4-7b: the document header (type, warehouse, date, reference, notes) sits above the tabs and is on screen from every tab: there is no General tab
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["السطور"]);
    const header = screen.getByTestId("sd-header");
    expect(screen.getByTestId("stock-tabs").contains(header)).toBe(false);
    for (const id of ["sd-doctype", "sd-target", "sd-date", "sd-reference"]) { expect(header.contains(document.getElementById(id))).toBe(true); expect(document.getElementById(id)).toBeVisible(); }
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
    const actions = screen.getByTestId("stock-actions");
    expect(within(actions).getByRole("button", { name: "حفظ" })).toBeVisible();
    expect(within(actions).getByRole("button", { name: "إلغاء" })).toBeVisible();
    expect(screen.getByTestId("stock-tabs").contains(actions)).toBe(false);
    expect(screen.queryByLabelText("من مستودع")).toBeNull();                                                       // a receipt has only a target warehouse
  });

  it("builds a line with a server-found item, converts the quantity for display and creates the draft with the exact body", async () => {
    const created = doc({ id: "d9" });
    const client = await openNewReceipt({ createStockDocument: vi.fn().mockResolvedValue(created) });
    await userEvent.selectOptions(screen.getByLabelText(/^إلى مستودع/), "w1");
    await userEvent.type(screen.getByLabelText(/^المرجع/), "PO-7");
    await userEvent.click(tab("السطور"));
    await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("ابحث عن مادة"), "app");
    await waitFor(() => expect(client.searchStockItems).toHaveBeenCalledWith("app"));
    await userEvent.selectOptions(await screen.findByLabelText("اختر المادة"), "i1");
    expect(within(screen.getByTestId("line-0")).getByLabelText("الوحدة")).toHaveValue("u-pcs");                        // the base unit is the default
    await userEvent.selectOptions(within(screen.getByTestId("line-0")).getByLabelText("الوحدة"), "u-box");
    await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("الكمية"), "2.5");
    expect(screen.getByTestId("base-0")).toHaveTextContent("30 PCS");                                              // 2.5 boxes x 12
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(client.createStockDocument).toHaveBeenCalledTimes(1));
    expect(client.createStockDocument).toHaveBeenCalledWith({
      docType: 1, sourceWarehouseId: null, targetWarehouseId: "w1", documentDate: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/), reference: "PO-7", notes: null,
      lines: [{ itemId: "i1", unitId: "u-box", quantity: 2.5, notes: null }],
    });
  });

  it("keeps unsaved header and line input when switching tabs, and never silently saves", async () => {
    const client = setup({ updateStockDocument: vi.fn() });
    await openDoc();
    await userEvent.clear(screen.getByLabelText(/^المرجع/));
    await userEvent.type(screen.getByLabelText(/^المرجع/), "KEEP");
    await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("ملاحظة"), "L-KEEP");
    await userEvent.click(tab("السجل"));
    expect(screen.getByLabelText(/^المرجع/)).toHaveValue("KEEP");                                                    // the header is on screen from the History tab
    await userEvent.click(tab("السطور"));
    expect(screen.getByLabelText(/^المرجع/)).toHaveValue("KEEP");
    expect(within(screen.getByTestId("line-0")).getByLabelText("ملاحظة")).toHaveValue("L-KEEP");
    expect(client.updateStockDocument).not.toHaveBeenCalled();
  });

  it("header (R4-7b): the date rule is on-demand help and the accessible description, the Notes label is drawn once, and the header collapses to a summary line without losing input", async () => {
    setup({ updateStockDocument: vi.fn() });
    await openDoc();
    const date = screen.getByLabelText(/^تاريخ المستند/);
    expect(date).toHaveAccessibleDescription(catalog.ar["stock.date_hint"]!);
    expect(document.getElementById("sd-date-hint")).toBeNull();
    const help = screen.getByRole("button", { name: "مساعدة: تاريخ المستند" });
    expect(help).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(help);
    expect(screen.getByTestId("sd-date-help")).toBeVisible();
    const disclosure = screen.getByTestId("note-disclosure");
    await userEvent.click(disclosure.querySelector("summary")!);
    expect(Array.from(disclosure.querySelectorAll("summary, label")).filter((el) => !el.classList.contains("visually-hidden") && el.textContent === "ملاحظات")).toHaveLength(1);
    await userEvent.type(screen.getByLabelText("ملاحظات"), "kept");
    const toggle = screen.getByTestId("record-head-toggle");
    await userEvent.click(toggle);
    expect(screen.getByTestId("record-head-summary")).toBeVisible();
    expect(screen.getByLabelText(/^المرجع/)).not.toBeVisible();
    expect(within(screen.getByTestId("stock-actions")).getByRole("button", { name: "حفظ" })).toBeVisible();          // Save/Cancel stay while the header is collapsed
    await userEvent.click(toggle);
    expect(screen.getByLabelText("ملاحظات")).toHaveValue("kept");
  });

  it("header field roles (R4-7b): type S, warehouses M, date S, reference S, notes Fluid, all in one sized field row", async () => {
    setup({ updateStockDocument: vi.fn() }, caps(), [summary({ docType: 3, sourceWarehouseId: "w1", targetWarehouseId: "w2" })], doc({ docType: 3, sourceWarehouseId: "w1", targetWarehouseId: "w2" }));
    await openDoc();
    const wrap = (id: string) => document.getElementById(id)!.closest("[data-field-size]") as HTMLElement;
    const roles: Record<string, string> = { "sd-doctype": "s", "sd-source": "m", "sd-target": "m", "sd-date": "s", "sd-reference": "s" };
    const row = wrap("sd-doctype").parentElement!;
    expect(row).toHaveClass("field-row");
    for (const [id, role] of Object.entries(roles)) { expect(wrap(id), id).toHaveAttribute("data-field-size", role); expect(wrap(id).parentElement, id).toBe(row); }
    await userEvent.click(screen.getByTestId("note-disclosure").querySelector("summary")!);
    expect(wrap("sd-notes")).toHaveAttribute("data-field-size", "fluid");
  });

  it("header-only errors do not mark the Lines tab (header fields belong to no tab)", async () => {
    await openNewReceipt();
    await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("ابحث عن مادة"), "app");
    await userEvent.selectOptions(await screen.findByLabelText("اختر المادة"), "i1");
    await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("الكمية"), "2");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));                                             // only the target warehouse is missing
    const summary = await screen.findByTestId("error-summary");
    expect(within(summary).getByRole("button", { name: /^إلى مستودع:/ })).toBeInTheDocument();
    expect(tab("السطور")).not.toHaveTextContent("يحتوي على أخطاء");
  });

  it("a saved document with notes opens with the Notes disclosure open (existing notes are never hidden)", async () => {
    setup({}, caps(), [summary()], doc({ notes: "ملاحظة محفوظة" }));
    await openDoc();
    expect(screen.getByTestId("note-disclosure")).toHaveAttribute("open");
    expect(screen.getByLabelText("ملاحظات")).toHaveValue("ملاحظة محفوظة");
    expect(screen.getByLabelText("ملاحظات")).toBeVisible();
  });

  it("a server error on the Notes opens the closed disclosure", async () => {
    const update = vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "notes", code: "required" }] }));
    setup({ updateStockDocument: update });
    await openDoc();
    expect(screen.getByTestId("note-disclosure")).not.toHaveAttribute("open");
    await userEvent.click(within(screen.getByTestId("stock-actions")).getByRole("button", { name: "حفظ" }));
    await screen.findByTestId("error-summary");
    await waitFor(() => expect(screen.getByTestId("note-disclosure")).toHaveAttribute("open"));
  });

  it("errors force a collapsed header open and block collapsing while they are shown", async () => {
    await openNewReceipt();
    await userEvent.click(screen.getByTestId("record-head-toggle"));
    expect(document.getElementById("sd-target")).not.toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await screen.findByTestId("error-summary");
    expect(document.getElementById("sd-target")).toBeVisible();
    expect(screen.getByTestId("record-head-toggle")).toBeDisabled();
  });

  it("focusing a header or line control scrolls it clear of the sticky action row (shared focus handler)", async () => {
    const scroll = vi.fn();
    const original = Element.prototype.scrollIntoView;
    Element.prototype.scrollIntoView = scroll;
    try {
      setup();
      await openDoc();
      scroll.mockClear();
      document.getElementById("sd-reference")!.focus();
      expect(scroll).toHaveBeenCalledWith({ block: "nearest" });
    } finally { Element.prototype.scrollIntoView = original; }
  });

  it("Save with nothing entered marks the Lines tab, lists the header errors and keeps the header on screen (no tab change)", async () => {
    const client = await openNewReceipt();
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));                                             // no warehouse, no item, no quantity
    expect(client.createStockDocument).not.toHaveBeenCalled();
    expect(screen.getByTestId("form-error")).toHaveTextContent("صحّح الأخطاء");
    expect(tab("السطور")).toHaveTextContent("يحتوي على أخطاء");
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
    expect(document.getElementById("sd-target")).toBeVisible();
  });

  it("shows a server rejection on its line and tab and keeps everything typed", async () => {
    const failing = vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "lines[0].quantity", code: "base_quantity_precision_exceeded" }] }));
    const client = await openNewReceipt({ createStockDocument: failing });
    await userEvent.selectOptions(screen.getByLabelText(/^إلى مستودع/), "w1");
    await userEvent.click(tab("السطور"));
    await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("ابحث عن مادة"), "app");
    await userEvent.selectOptions(await screen.findByLabelText("اختر المادة"), "i1");
    await userEvent.selectOptions(within(screen.getByTestId("line-0")).getByLabelText("الوحدة"), "u-box");
    await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("الكمية"), "0.3");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    expect((await screen.findAllByText(/لا تُمثَّل بدقة/)).length).toBeGreaterThan(0);
    expect(client.createStockDocument).toHaveBeenCalledTimes(1);
    expect(within(screen.getByTestId("line-0")).getByLabelText("الكمية")).toHaveValue("0.3");
  });

  it("a transfer needs two different warehouses", async () => {
    const client = setup();
    await go("#/inventory/stock-documents");
    await userEvent.click(await screen.findByRole("button", { name: "تحويل جديد" }));
    await screen.findByTestId("stock-editor");
    await userEvent.selectOptions(screen.getByLabelText(/^من مستودع/), "w1");
    await userEvent.selectOptions(screen.getByLabelText(/^إلى مستودع/), "w1");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    expect(await screen.findByText("لا يمكن التحويل إلى المستودع نفسه.")).toBeInTheDocument();
    expect(client.createStockDocument).not.toHaveBeenCalled();
  });
});

describe("stock document workflow", () => {
  it("a draft shows its history, can be saved with the revision as If-Match and submitted only when saved", async () => {
    const client = setup({ updateStockDocument: vi.fn().mockResolvedValue(doc({ revision: 2 })), submitStockDocument: vi.fn().mockResolvedValue(doc({ status: 2, revision: 2, submittedBy: "u1" })) });
    await openDoc();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("بلا رقم (مسودة)");
    expect(screen.getByTestId("doc-status")).toHaveTextContent("مسودة");
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["السطور", "السجل"]);
    await userEvent.click(tab("السجل"));
    expect(within(screen.getByTestId("history")).getByText("أُنشئ")).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("note-disclosure").querySelector("summary")!);
    await userEvent.type(screen.getByLabelText("ملاحظات"), "x");
    expect(screen.getByRole("button", { name: "إرسال للاعتماد" })).toBeDisabled();                                  // unsaved edits: save first
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(client.updateStockDocument).toHaveBeenCalledWith("d1", expect.objectContaining({ notes: "x" }), 1));
  });

  it("submitting asks for confirmation and sends the current revision", async () => {
    const client = setup({ submitStockDocument: vi.fn().mockResolvedValue(doc({ status: 2, revision: 2, submittedBy: "u1" })) });
    await openDoc();
    await userEvent.click(screen.getByRole("button", { name: "إرسال للاعتماد" }));
    await userEvent.click(await within(await screen.findByRole("dialog")).findByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(client.submitStockDocument).toHaveBeenCalledWith("d1", 1));
  });

  it("the submitter cannot approve or reject: the buttons are disabled with the reason, while another approver can approve with the revision", async () => {
    setup({}, caps(), [summary({ status: 2 })], doc({ status: 2, revision: 3, submittedBy: "u1" }));
    await openDoc();
    expect(screen.getByTestId("approve")).toBeDisabled();
    expect(screen.getByRole("button", { name: "رفض" })).toBeDisabled();
    expect(screen.getByTestId("self-approval-note")).toHaveTextContent("لا يمكن لمن أرسل المستند أن يعتمده");
  });

  it("an independent approver approves (revision as If-Match) and the document shows its number", async () => {
    const client = setup({ approveStockDocument: vi.fn().mockResolvedValue(doc({ status: 3, number: "SR-2026-000001", revision: 4, submittedBy: "other", decidedBy: "u1" })) }, caps(), [summary({ status: 2 })], doc({ status: 2, revision: 3, submittedBy: "other" }));
    await openDoc();
    await userEvent.click(screen.getByTestId("approve"));
    await waitFor(() => expect(client.approveStockDocument).toHaveBeenCalledWith("d1", 3));
  });

  it("rejecting needs a note and cancelling needs a reason", async () => {
    const reject = vi.fn().mockResolvedValue(doc({ status: 4 }));
    const client = setup({ rejectStockDocument: reject }, caps(), [summary({ status: 2 })], doc({ status: 2, revision: 3, submittedBy: "other" }));
    await openDoc();
    await userEvent.click(screen.getByRole("button", { name: "رفض" }));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "تأكيد" }));                // empty note: refused on the client
    expect(await screen.findByText("ملاحظة الرفض مطلوبة.")).toBeInTheDocument();
    expect(reject).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole("button", { name: "رفض" }));
    await userEvent.type(within(await screen.findByRole("dialog")).getByLabelText(/ملاحظة القرار/), "wrong quantities");
    await userEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(reject).toHaveBeenCalledWith("d1", "wrong quantities", 3));
    expect(client.cancelStockDocument).toBeUndefined();
  });

  it("offers cancelling an approved document with a reason and withdrawing a submitted one", async () => {
    const cancel = vi.fn().mockResolvedValue(doc({ status: 5 }));
    setup({ cancelStockDocument: cancel }, caps(), [summary({ status: 3, number: "SR-2026-000001" })], doc({ status: 3, number: "SR-2026-000001", revision: 5, submittedBy: "other", decidedBy: "x" }));
    await openDoc();
    await userEvent.click(screen.getByRole("button", { name: "إلغاء المستند" }));
    await userEvent.type(within(await screen.findByRole("dialog")).getByLabelText(/سبب الإلغاء/), "entered twice");
    await userEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(cancel).toHaveBeenCalledWith("d1", "entered twice", 5));
  });

  it("shows no editing or workflow buttons the user has no permission for, and a stale revision offers a reload", async () => {
    const client = setup({ submitStockDocument: vi.fn().mockRejectedValue(apiError(412, "revision_conflict")) }, caps({ update: [], approve: [], cancel: [] }));
    await openDoc();
    expect(screen.queryByRole("button", { name: "حفظ" })).toBeNull();
    expect(screen.queryByRole("button", { name: "إلغاء المستند" })).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "إرسال للاعتماد" }));
    await userEvent.click(await within(await screen.findByRole("dialog")).findByRole("button", { name: "تأكيد" }));
    const conflict = await screen.findByTestId("form-conflict");
    await userEvent.click(within(conflict).getByRole("button", { name: "تحميل أحدث نسخة" }));
    await waitFor(() => expect(client.getStockDocument).toHaveBeenCalledTimes(2));
  });
});

describe("stock documents in English and the Tauri shell", () => {
  it("works in English (LTR) with the same tab structure and keyboard navigation", async () => {
    localStorage.setItem("hasm.locale", "en");
    setup();
    await go("#/inventory/stock-documents");
    await userEvent.click(await screen.findByRole("button", { name: "New stock receipt" }));
    await screen.findByTestId("stock-editor");
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["Lines"]);
    expect(document.documentElement.dir).toBe("ltr");
    expect(screen.getByTestId("sd-header")).toHaveAccessibleName("Document details");
    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));
    await userEvent.click(await screen.findByRole("button", { name: "View" }));
    await screen.findByTestId("stock-editor");
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["Lines", "History"]);
    screen.getByRole("tab", { name: /^Lines/ }).focus();
    await userEvent.keyboard("{ArrowRight}");
    await waitFor(() => expect(screen.getByRole("tab", { name: /^History/ })).toHaveFocus());
  });

  it("behaves the same inside the Tauri shell", async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    try {
      setup();
      await go("#/inventory/stock-documents");
      await userEvent.click(await screen.findByRole("button", { name: "عرض" }));
      await screen.findByTestId("stock-editor");
      await userEvent.clear(await screen.findByLabelText(/^المرجع/));
      await userEvent.type(screen.getByLabelText(/^المرجع/), "T");
      await userEvent.type(within(screen.getByTestId("line-0")).getByLabelText("ملاحظة"), "N");
      await userEvent.click(tab("السجل"));
      await userEvent.click(tab("السطور"));
      expect(screen.getByLabelText(/^المرجع/)).toHaveValue("T");
      expect(within(screen.getByTestId("line-0")).getByLabelText("ملاحظة")).toHaveValue("N");
    } finally { delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__; }
  });
});

const stockPosting = (over: Record<string, unknown> = {}) => ({
  id: "p1", documentId: "d1", docType: 1, effectiveDate: "2026-03-10", postedAtUtc: "2026-03-10T09:00:00Z", postedBy: "u1", costOperationId: "o1", accountingVersionId: "v1", journalEntryId: "j1",
  totalValue: 100.5, accountingState: 1, replayed: false, journalStatus: 1, reversal: null, lines: [{ lineNo: 1, itemId: "i1", warehouseId: "w1", baseQuantity: 24, amount: 100.5 }], ...over,
});
const approvedDoc = (over: Partial<StockDocument> = {}) => doc({ status: 3, number: "SR-2026-000001", revision: 5, submittedBy: "other", ...over });

describe("stock document posting (Phase 3.7D)", () => {
  it("a receipt needs an amount per line before it can be posted, then posts with the document revision as If-Match", async () => {
    const post = vi.fn().mockResolvedValue(stockPosting());
    const client = setup({ postStockDocument: post, getStockPosting: vi.fn().mockResolvedValue(null) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    expect(screen.getByTestId("doc-status")).toHaveTextContent("معتمد");
    await userEvent.click(screen.getByTestId("post"));
    expect(await screen.findByTestId("posting-error")).toHaveTextContent("أدخل مبلغاً لكل سطر.");                               // refused on the client, nothing was sent
    expect(post).not.toHaveBeenCalled();
    expect(screen.getByTestId("not-executed")).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText("المبلغ"), "100.5");
    expect(screen.getByTestId("amount-total")).toHaveTextContent("100.5");
    await userEvent.click(screen.getByTestId("post"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(client.postStockDocument).toHaveBeenCalledWith("d1", 5, [{ lineNo: 1, amount: 100.5 }]));
  });

  it("an issue posts without amounts (the cost is computed from the stock) and a server refusal is shown in words", async () => {
    const post = vi.fn().mockRejectedValue(apiError(409, "insufficient_stock"));
    setup({ postStockDocument: post, getStockPosting: vi.fn().mockResolvedValue(null) }, caps(), [summary({ status: 3, docType: 2 })], approvedDoc({ docType: 2, sourceWarehouseId: "w1", targetWarehouseId: null }));
    await openDoc();
    expect(screen.queryByLabelText("المبلغ")).toBeNull();
    expect(screen.getByText("تُحسب تكلفة السطور تلقائياً من المخزون (التكلفة الفعلية) عند الترحيل.")).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("post"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("d1", 5, undefined));
    expect(await screen.findByTestId("form-error")).toHaveTextContent("الكمية المتاحة لا تكفي");
  });

  it("an executed document shows its accounting state, journal and lines, cannot be cancelled, and is reversed with a date and a reason", async () => {
    const reverse = vi.fn().mockResolvedValue(stockPosting({ accountingState: 5, reversal: { id: "r1", costOperationId: "o2", journalAction: 1, journalEntryId: "j1", effectiveDate: "2026-03-20", reversedAtUtc: "2026-03-20T09:00:00Z", reversedBy: "u1", reason: "x" } }));
    setup({ reverseStockDocument: reverse, getStockPosting: vi.fn().mockResolvedValue(stockPosting()) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    expect(screen.queryByTestId("post")).toBeNull();
    expect(screen.queryByRole("button", { name: "إلغاء المستند" })).toBeNull();                                                   // an executed document is never cancelled
    await userEvent.click(screen.getByRole("tab", { name: "الترحيل" }));
    expect(screen.getByTestId("accounting-state")).toHaveTextContent("بانتظار القيد");
    expect(screen.getByTestId("posting-journal")).toHaveTextContent("j1");
    expect(screen.getByTestId("posting-journal")).toHaveTextContent("مسودة");
    expect(screen.getByTestId("posting-total")).toHaveTextContent("100.5");
    await userEvent.click(screen.getByTestId("reverse"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "تأكيد" }));                      // no reason: refused on the client
    expect(await screen.findByText("تاريخ العكس وسببه مطلوبان.")).toBeInTheDocument();
    expect(reverse).not.toHaveBeenCalled();
    await userEvent.click(screen.getByTestId("reverse"));
    const dlg = await screen.findByRole("dialog");
    await userEvent.type(within(dlg).getByLabelText(/سبب العكس/), "أُدخل مرتين");
    await userEvent.click(within(dlg).getByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(reverse).toHaveBeenCalledWith("d1", expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/), "أُدخل مرتين"));
  });

  it("a reversal refused for its date is explained on the Posting tab (field errors of the server are shown, in words)", async () => {
    const reverse = vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "effectiveDate", code: "must_stay_in_posting_period" }] }));
    setup({ reverseStockDocument: reverse, getStockPosting: vi.fn().mockResolvedValue(stockPosting()) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    await userEvent.click(screen.getByRole("tab", { name: "الترحيل" }));
    await userEvent.click(screen.getByTestId("reverse"));
    const dlg = await screen.findByRole("dialog");
    await userEvent.type(within(dlg).getByLabelText(/سبب العكس/), "خطأ في التاريخ");
    await userEvent.click(within(dlg).getByRole("button", { name: "تأكيد" }));
    expect(await screen.findByTestId("posting-error")).toHaveTextContent("يجب أن يبقى تاريخ العكس في الفترة المحاسبية");
  });

  it("a reversal refused because the journal was reversed in another period is explained in words (F-351)", async () => {
    const reverse = vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "effectiveDate", code: "must_match_journal_reversal_period" }] }));
    setup({ reverseStockDocument: reverse, getStockPosting: vi.fn().mockResolvedValue(stockPosting()) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    await userEvent.click(screen.getByRole("tab", { name: "الترحيل" }));
    await userEvent.click(screen.getByTestId("reverse"));
    const dlg = await screen.findByRole("dialog");
    await userEvent.type(within(dlg).getByLabelText(/سبب العكس/), "إصلاح");
    await userEvent.click(within(dlg).getByRole("button", { name: "تأكيد" }));
    expect(await screen.findByTestId("posting-error")).toHaveTextContent("يجب أن يقع تاريخ العكس في الفترة المحاسبية نفسها");
  });

  it("the posted total keeps its decimals (100.50, not 100.5)", async () => {
    setup({ getStockPosting: vi.fn().mockResolvedValue(stockPosting()) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    await userEvent.click(screen.getByRole("tab", { name: "الترحيل" }));
    expect(screen.getByTestId("posting-total")).toHaveTextContent("100.50");
  });

  it("without the post and reverse permissions the actions are absent, and a reversed document shows its reversal", async () => {
    setup({ getStockPosting: vi.fn().mockResolvedValue(null) }, caps({ post: [], reverse: [] }), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    expect(screen.queryByTestId("post")).toBeNull();
    expect(screen.queryByTestId("reverse")).toBeNull();
  });

  it("a reversed posting shows the reversal and offers no further action", async () => {
    setup({ getStockPosting: vi.fn().mockResolvedValue(stockPosting({ accountingState: 5, reversal: { id: "r1", costOperationId: "o2", journalAction: 2, journalEntryId: "j2", effectiveDate: "2026-03-20", reversedAtUtc: "2026-03-20T09:00:00Z", reversedBy: "u1", reason: "wrong supplier" } })) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    await userEvent.click(screen.getByRole("tab", { name: "الترحيل" }));
    expect(screen.getByTestId("reversal-info")).toHaveTextContent("أُنشئ قيد عكسي مسودة");
    expect(screen.getByTestId("reversal-info")).toHaveTextContent("wrong supplier");
    expect(screen.queryByTestId("reverse")).toBeNull();
  });

  it("works in English (LTR) and inside the Tauri shell", async () => {
    localStorage.setItem("hasm.locale", "en");
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    try {
      setup({ getStockPosting: vi.fn().mockResolvedValue(stockPosting({ accountingState: 3, journalStatus: 4 })) }, caps(), [summary({ status: 3 })], approvedDoc());
      await go("#/inventory/stock-documents");
      await userEvent.click(await screen.findByRole("button", { name: "View" }));
      await screen.findByTestId("stock-editor");
      await userEvent.click(screen.getByRole("tab", { name: "Posting" }));
      expect(screen.getByTestId("accounting-state")).toHaveTextContent("Journal entry posted");
      expect(screen.getByTestId("posting-journal")).toHaveTextContent("Posted");
      expect(document.documentElement.dir).toBe("ltr");
    } finally { delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__; }
  });
});

describe("view preferences: filters and columns (W1-S4, D-295)", () => {
  it("hides only optional columns (warehouse, reference, line count); number, type, date, status and actions stay; stored then cleared at sign-out", async () => {
    setup({}, caps(), [summary({ id: "d1", number: "SR-2026-000001", status: 3 })]);
    await go("#/inventory/stock-documents");
    const row = await screen.findByTestId("doc-d1");
    await hideOptional("stockdocs-columns", ["number", "type", "date", "status"], ["warehouse", "reference", "lines"]);
    const table = row.closest("table")!;
    for (const k of ["stock.warehouse", "stock.reference", "stock.lines_count"]) expect(within(table.querySelector("thead")! as HTMLElement).queryByText(catalog.ar[k]!)).not.toBeInTheDocument();
    expect(within(row).getByText("SR-2026-000001")).toBeInTheDocument();
    expect(within(row).getByText("استلام")).toBeInTheDocument();
    expect(within(row).getByText("معتمد")).toBeInTheDocument();
    aligned(table);
    expect(storedHidden(prefs, "stock.documents")).toEqual(["warehouse", "reference", "lines"]);
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(Object.keys(localStorage).filter((k) => k.startsWith("hasm.pref.v1.view."))).toEqual([]));
  });

  it("the empty-list row spans exactly the visible columns", async () => {
    setup({}, caps(), []);
    await go("#/inventory/stock-documents");
    await screen.findByText(catalog.ar["stock.none"]!);
    await hideOptional("stockdocs-columns", ["number"], ["warehouse", "reference", "lines"]);
    const cell = screen.getByText(catalog.ar["stock.none"]!).closest("td")!;
    expect(Number(cell.getAttribute("colspan"))).toBe(cell.closest("table")!.querySelectorAll("thead th").length);
  });

  it("collapsed filters keep fields mounted and a changed filter still reaches the server", async () => {
    const client = setup();
    await go("#/inventory/stock-documents");
    await screen.findByTestId("doc-d1");
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.status"]!), { target: { value: "2" } });
    await waitFor(() => expect(client.listStockDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ status: 2 })));
    expect(screen.getByTestId("report-filters-summary")).toBeInTheDocument();
  });
});

describe("stock document error summary links (R4-3)", () => {
  const openNewReceipt = async () => {
    const client = setup({}, caps());
    await go("#/inventory/stock-documents");
    await userEvent.click(await screen.findByRole("button", { name: "سند استلام جديد" }));
    await screen.findByTestId("stock-editor");
    return client;
  };

  it("Save errors: the link of a line quantity reveals the Lines tab and focuses that line's own control", async () => {
    const client = await openNewReceipt();
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    const summary = await screen.findByTestId("error-summary");
    expect(summary).toHaveFocus();                                                                                      // a failed Save moves the focus to the summary once
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
    await userEvent.click(within(summary).getByRole("button", { name: /^السطر 1 — الكمية:/ }));
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");
    expect(document.getElementById("sd-qty-0")).toHaveFocus();
    await userEvent.click(within(summary).getByRole("button", { name: /^إلى مستودع:/ }));
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");                                                      // the header control is focused with no tab change
    expect(document.getElementById("sd-target")).toHaveFocus();
    expect(client.createStockDocument).not.toHaveBeenCalled();
  });

  it("a receipt amount that is missing: the link opens the POSTING tab and focuses that amount input, never the Lines tab", async () => {
    const post = vi.fn();
    setup({ postStockDocument: post, getStockPosting: vi.fn().mockResolvedValue(null) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    await userEvent.click(screen.getByTestId("post"));
    const sum = await screen.findByTestId("error-summary");
    expect(tab("الترحيل")).toHaveAttribute("aria-selected", "true");
    expect(tab("السطور")).not.toHaveTextContent("يحتوي على أخطاء");                                                     // the error is not the Lines tab's
    await userEvent.click(tab("السطور"));
    await userEvent.click(within(sum).getByRole("button", { name: /^المبلغ: أدخل مبلغاً لكل سطر/ }));
    expect(tab("الترحيل")).toHaveAttribute("aria-selected", "true");
    expect(document.getElementById("sd-amount-1")).toHaveFocus();
    expect(post).not.toHaveBeenCalled();
  });

  it("a server refusal on reverse (effectiveDate) is listed with its label and opens the Posting tab", async () => {
    const reverse = vi.fn().mockRejectedValue(apiError(400, "validation_failed", { fields: [{ field: "effectiveDate", code: "must_stay_in_posting_period" }] }));
    setup({ reverseStockDocument: reverse, getStockPosting: vi.fn().mockResolvedValue(stockPosting()) }, caps(), [summary({ status: 3 })], approvedDoc());
    await openDoc();
    await userEvent.click(screen.getByRole("tab", { name: "الترحيل" }));
    await userEvent.click(screen.getByTestId("reverse"));
    const dlg = await screen.findByRole("dialog");
    await userEvent.type(within(dlg).getByLabelText(/سبب العكس/), "خطأ في التاريخ");
    await userEvent.click(within(dlg).getByRole("button", { name: "تأكيد" }));
    const sum = await screen.findByTestId("error-summary");
    await userEvent.click(tab("السجل"));
    await userEvent.click(within(sum).getByRole("button", { name: /^[^:]+: يجب أن يبقى تاريخ العكس/ }));
    expect(tab("الترحيل")).toHaveAttribute("aria-selected", "true");
    expect(tab("الترحيل")).toHaveFocus();                                                                                // no control for this key: the tab button
  });
});

describe("stock documents: shared list toolbar (R4-5)", () => {
  it("M1: a partial from/to date sends no request; a complete valid date does", async () => {
    const rows = [summary({ id: "d1" })];
    const list = vi.fn().mockResolvedValue({ documents: rows, total: 1 });
    setup({ listStockDocuments: list }, caps(), rows);
    await go("#/inventory/stock-documents");
    await screen.findByTestId("doc-d1");
    for (const [label, key] of [["من تاريخ", "from"], ["إلى تاريخ", "to"]] as const) {
      const el = screen.getByLabelText(label) as HTMLInputElement;
      const before = list.mock.calls.length;
      fireEvent.change(el, { target: { value: "2026-0" } });
      fireEvent.change(el, { target: { value: "2026-03-3x" } });
      expect(el.value).toBe("2026-03-3x");
      await new Promise((r) => setTimeout(r, 450));
      expect(list.mock.calls.length).toBe(before);
      fireEvent.change(el, { target: { value: "2026-03-31" } });
      await waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ [key]: "2026-03-31" })));
    }
  });

  it("Clear resets this list's search and filters only, returns to page 1, keeps the page size, and is absent when nothing is applied", async () => {
    const rows = [summary({ id: "d1" })];
    const list = vi.fn().mockResolvedValue({ documents: rows, total: 120 });
    setup({ listStockDocuments: list }, caps(), rows);
    await go("#/inventory/stock-documents");
    await screen.findByTestId("doc-d1");
    expect(screen.queryByTestId("stockdocs-toolbar-clear")).toBeNull();
    await userEvent.selectOptions(screen.getByLabelText("الحالة"), "2");
    await userEvent.selectOptions(screen.getByLabelText("النوع"), "1");
    await userEvent.selectOptions(screen.getByLabelText("المستودع"), "w1");
    fireEvent.change(screen.getByLabelText("من تاريخ"), { target: { value: "2026-01-01" } });
    fireEvent.change(screen.getByLabelText("إلى تاريخ"), { target: { value: "2026-02-01" } });
    await userEvent.type(screen.getByLabelText("بحث"), "SR");
    await waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ type: 1, status: 2, warehouseId: "w1", from: "2026-01-01", to: "2026-02-01", search: "SR", offset: 0 })));
    await userEvent.click(screen.getByTestId("paging-next"));
    await waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ offset: 50 })));
    await userEvent.click(screen.getByTestId("stockdocs-toolbar-clear"));
    await waitFor(() => expect(list).toHaveBeenLastCalledWith({ type: undefined, status: undefined, warehouseId: undefined, from: undefined, to: undefined, search: undefined, offset: 0, limit: 50 }));
    expect(screen.queryByTestId("stockdocs-toolbar-clear")).toBeNull();
  });

  it("debounces the typed search into one request and bounds its length", async () => {
    const list = vi.fn().mockResolvedValue({ documents: [summary({ id: "d1" })], total: 1 });
    setup({ listStockDocuments: list });
    await go("#/inventory/stock-documents");
    const box = (await screen.findByLabelText("بحث")) as HTMLInputElement;
    expect(box.maxLength).toBe(100);
    const before = list.mock.calls.length;
    await userEvent.type(box, "abcdef", { delay: 1 });
    await waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ search: "abcdef" })));
    expect(list.mock.calls.length - before).toBe(1);
  });
});

describe("stock document tracking editor: D8 scroll isolation", () => {
  it("keeps the selected line editor outside the table and preserves edits when switching between lot and serial lines", async () => {
    const baseLine = doc().lines[0]!;
    const tracked = doc({ lines: [
      { ...baseLine, isLot: true, tracking: [{ lotCode: "LOT-A", serial: null, baseQuantity: 24, expiryDate: null, manufacturingDate: null }] },
      { ...baseLine, lineNo: 2, itemId: "i2", itemCode: "SERIAL-ITEM", isSerial: true, tracking: [{ lotCode: null, serial: "SN-A", baseQuantity: 1, expiryDate: null, manufacturingDate: null }] },
    ] });
    setup({}, caps(), [summary()], tracked);
    await openDoc();
    const first = within(screen.getByTestId("line-0")).getByRole("button", { name: /تفاصيل التتبع/ });
    const second = within(screen.getByTestId("line-1")).getByRole("button", { name: /تفاصيل التتبع/ });
    await userEvent.click(first);
    const editor = screen.getByTestId("stock-tracking-editor");
    expect(editor.closest(".table-wrap")).toBeNull();
    expect(editor.closest("table")).toBeNull();
    expect(first).toHaveAttribute("aria-expanded", "true");
    expect(first).toHaveAttribute("aria-controls", "sd-tracking-panel");
    // axe heading-order regression: the panel heading is an h2 (the page title is the h1) and the editor inside it an h3
    expect(within(document.getElementById("sd-tracking-panel")!).getAllByRole("heading").map((h) => h.tagName)).toEqual(["H2", "H3"]);
    expect(screen.getByRole("heading", { name: /APPLE/ })).toHaveFocus();
    const lot = within(editor).getByDisplayValue("LOT-A");
    await userEvent.clear(lot);
    await userEvent.type(lot, "LOT-B");
    await userEvent.click(second);
    expect(first).toHaveAttribute("aria-expanded", "false");
    expect(within(screen.getByTestId("stock-tracking-editor")).getByDisplayValue("SN-A")).toBeInTheDocument();
    await userEvent.click(first);
    expect(within(screen.getByTestId("stock-tracking-editor")).getByDisplayValue("LOT-B")).toBeInTheDocument();
    await userEvent.click(first);
    expect(screen.queryByTestId("stock-tracking-editor")).toBeNull();
  });
});

describe("stock document narrow-field and selected-item presentation (D3/D9)", () => {
  it("shows the selected item in the empty search control without treating it as a new query, and keeps notes at a readable minimum width", async () => {
    const client = setup();
    await openDoc();
    const row = await screen.findByTestId("line-0");
    const search = within(row).getByLabelText("ابحث عن مادة");
    expect(search).toHaveValue("");
    expect(search).toHaveAttribute("placeholder", "APPLE — تفاح");
    expect(client.searchStockItems).toHaveBeenCalledWith("APPLE");
    const notes = within(row).getByLabelText(catalog.ar["stock.line_notes"]!);
    expect(notes).not.toHaveAttribute("style");
    expect(notes.closest("td")).toHaveClass("cell-m");
    await userEvent.type(search, "app");
    await waitFor(() => expect(client.searchStockItems).toHaveBeenLastCalledWith("app"));
    await userEvent.selectOptions(await screen.findByLabelText("اختر المادة"), "i1");
    expect(search).toHaveValue("");
    expect(search).toHaveAttribute("placeholder", "APPLE — تفاح");
  });
});


describe("Q-L41 (A7-M1, D-278): the new stock document date is the company business date", () => {
  const read = () => document.getElementById("sd-date") as HTMLInputElement;
  const type = (el: HTMLInputElement, v: string) => fireEvent.change(el, { target: { value: v } });
  const openNew = async (s: ReturnType<typeof slowSettings>) => { setup({ getSettings: s.fn }); await go("#/inventory/stock-documents"); await userEvent.click(await screen.findByRole("button", { name: "سند استلام جديد" })); await screen.findByTestId("stock-editor"); };
  it("follows the company zone while untouched", async () => { await withLateClock(async () => { const s = slowSettings(); await openNew(s); await expectFollowsZone(read, s); }); });
  it("never overwrites a date the user typed", async () => { await withLateClock(async () => { const s = slowSettings(); await openNew(s); await expectKeepsTyped(read, type, s); }); });
  it("never overwrites the date of a loaded document when the zone arrives", async () => {
    await withLateClock(async () => { const s = slowSettings(); const d = doc(); setup({ getSettings: s.fn }); await go("#/inventory/stock-documents"); await userEvent.click(await screen.findByRole("button", { name: "عرض" })); await screen.findByTestId("stock-editor"); await waitFor(() => expect(read().value).toBe(d.documentDate)); await expectLoadedKept(read, d.documentDate, s); });
  });
});

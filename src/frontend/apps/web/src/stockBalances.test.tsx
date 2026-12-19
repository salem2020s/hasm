import type { StockBalancePage, StockBalanceRow, StockLedgerPage, StockMovementPage, StockReconciliation, StockWarehouseRef } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { expectFollowsZone, expectKeepsTyped, slowSettings, withLateClock } from "./lateZone.testkit";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";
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

const PERMS = [...ALL_PERMISSIONS, "company.stockbalance.view"];
const w1: StockWarehouseRef = { id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First", isActive: true };
const row: StockBalanceRow = { itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", groupId: "g", warehouseId: "w1", warehouseCode: "W1", warehouseNameAr: "المستودع الأول", warehouseNameEn: "First", baseUnitCode: "PCS", method: 2, quantity: 8, value: 120, averageUnitCost: 15 };
const page = (over: Partial<StockBalancePage> = {}): StockBalancePage => ({ balances: [row], total: 1, totalValue: 120, asOf: null, ...over });
const ledger: StockLedgerPage = {
  itemId: "i1", warehouseId: "w1", openingQuantity: 0, openingValue: 0, closingQuantity: 8, closingValue: 120, total: 1,
  rows: [{ seq: 1, effectiveDate: "2026-03-10", kind: 1, direction: 1, quantity: 8, amount: 120, quantityAfter: 8, valueAfter: 120, sourceType: "stock_document", sourceId: "d1", sourceNumber: "SR-1" }],
};
const rec = (difference: number): StockReconciliation => ({ asOf: "2026-03-31", costingValue: 120, ledgerValue: 120 - difference, difference, accounts: [{ accountId: "a1", code: "1301", nameAr: "المخزون", nameEn: "Inventory", ledgerBalance: 120 - difference }] });

const amounts = { openingQuantity: 10, openingValue: 100, inQuantity: 10, inValue: 150, outQuantity: 12, outValue: 130, closingQuantity: 8, closingValue: 120 };
const movement: StockMovementPage = {
  from: "2026-03-01", to: "2026-03-31", total: 1, totals: amounts, totalsUnitCode: "PCS",
  rows: [{ itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", groupId: "g1", groupCode: "FRUIT", warehouseId: "w1", warehouseCode: "W1", warehouseNameAr: "المستودع الأول", warehouseNameEn: "First", baseUnitCode: "PCS", amounts }],
  groups: [{ groupId: "g1", code: "FRUIT", nameAr: "فواكه", nameEn: "Fruit", totals: amounts, unitCode: "PCS" }],
};

function setup(over: Record<string, unknown> = {}, permissions = PERMS) {
  const client = signedIn({
    listStockBalanceWarehouses: vi.fn().mockResolvedValue({ warehouses: [w1] }),
    listStockBalances: vi.fn().mockResolvedValue(page()),
    searchStockBalanceItems: vi.fn().mockResolvedValue({ items: [] }),
    getStockLedger: vi.fn().mockResolvedValue(ledger),
    getStockMovement: vi.fn().mockResolvedValue(movement),
    getStockReconciliation: vi.fn().mockResolvedValue(rec(0)),
    getStockTrackingSettings: vi.fn().mockResolvedValue({ expiringSoonDays: 30, revision: 1, isDefault: true }),
    ...over,
  }, permissions);
  renderApp(client, prefs);
  return client;
}

describe("stock balances", () => {
  it("lists balances with quantity, value and total, and passes the filters to the server", async () => {
    const client = setup();
    await go("#/inventory/stock-balances");
    const r = await screen.findByTestId("bal-APPLE-W1");
    expect(within(r).getByText(/8 PCS/)).toBeInTheDocument();
    expect(screen.getByTestId("total-value")).toHaveTextContent("120");
    await userEvent.click(screen.getByLabelText("إظهار الأرصدة الصفرية"));
    await waitFor(() => expect(client.listStockBalances).toHaveBeenLastCalledWith(expect.objectContaining({ includeZero: true, offset: 0, limit: 25 })));
  });

  it("opens the item ledger from a balance row with opening, movements and closing", async () => {
    const client = setup();
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("button", { name: "بطاقة المادة" }));
    await waitFor(() => expect(client.getStockLedger).toHaveBeenCalledWith(expect.objectContaining({ itemId: "i1", warehouseId: "w1" })));
    expect(await screen.findByTestId("ledger-row-1")).toHaveTextContent("SR-1");
    expect(screen.getByTestId("ledger-opening")).toBeInTheDocument();
    expect(screen.getByTestId("ledger-closing")).toHaveTextContent("120");
  });

  it("states agreement with the General Ledger, and shows a difference as an error", async () => {
    const client = setup();
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: /المطابقة/ }));
    await userEvent.click(screen.getByRole("button", { name: "تنفيذ المطابقة" }));
    expect(await screen.findByTestId("rec-verdict")).toHaveTextContent("لا فرق");
    client.getStockReconciliation = vi.fn().mockResolvedValue(rec(5));
    await userEvent.click(screen.getByRole("button", { name: "تنفيذ المطابقة" }));
    await waitFor(() => expect(screen.getByTestId("rec-verdict")).toHaveTextContent("يوجد فرق"));
    expect(screen.getByTestId("rec-difference")).toHaveTextContent("5");
  });
});

describe("inventory movement report (Phase 3.8E slice 1)", () => {
  it("runs the report for an inclusive range, shows opening, incoming, outgoing and closing with the grand total and group subtotals, and drills down to the item ledger of the same range", async () => {
    const client = setup();
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: catalog.ar["stockbal.tab.movement"]! }));
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.from"]!, { selector: "#mv-from" }), { target: { value: "2026-03-01" } });
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.to"]!, { selector: "#mv-to" }), { target: { value: "2026-03-31" } });
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));
    await waitFor(() => expect(client.getStockMovement).toHaveBeenCalledWith(expect.objectContaining({ from: "2026-03-01", to: "2026-03-31", includeZero: false, offset: 0, limit: 25 })));
    const r = await screen.findByTestId("mv-APPLE-W1");
    expect(r).toHaveTextContent("10 PCS"); expect(r).toHaveTextContent("150"); expect(r).toHaveTextContent("12 PCS"); expect(r).toHaveTextContent("8 PCS"); expect(r).toHaveTextContent("120");
    expect(screen.getByTestId("mv-total")).toHaveTextContent("120");
    await userEvent.click(screen.getByRole("tab", { name: catalog.ar["stockbal.mv.scope.groups"]! }));
    const group = within(screen.getByTestId("mv-group-FRUIT")).getAllByRole("cell");
    expect(group[6]).toHaveTextContent("8 PCS");
    expect(group[7]).toHaveTextContent("120");
    await userEvent.click(screen.getByRole("tab", { name: catalog.ar["stockbal.mv.scope.detail"]! }));
    await userEvent.click(within(screen.getByTestId("mv-APPLE-W1")).getByRole("button", { name: catalog.ar["stockbal.open_ledger"]! }));
    await waitFor(() => expect(client.getStockLedger).toHaveBeenCalledWith(expect.objectContaining({ itemId: "i1", warehouseId: "w1", from: "2026-03-01", to: "2026-03-31" })));
    expect(await screen.findByTestId("ledger-row-1")).toBeInTheDocument();
  });

  it.each([[null, "mv-mixed-hint"], [undefined, "mv-unit-unavailable"]] as const)("shows values and omits subtotal quantities when the server unit is %s", async (unit, hint) => {
    // The undefined response deliberately exercises compatibility with an older server.
    const mixed = { ...movement, totalsUnitCode: unit, groups: [{ ...movement.groups[0]!, unitCode: unit }] };
    setup({ getStockMovement: vi.fn().mockResolvedValue(mixed) });
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: catalog.ar["stockbal.tab.movement"]! }));
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.from"]!, { selector: "#mv-from" }), { target: { value: "2026-03-01" } });
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.to"]!, { selector: "#mv-to" }), { target: { value: "2026-03-31" } });
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));
    await screen.findByTestId("mv-APPLE-W1");
    expect(screen.getByTestId("mv-total")).toHaveTextContent("—"); expect(screen.getByTestId("mv-total")).toHaveTextContent("120");
    expect(screen.getByTestId("mv-APPLE-W1")).toHaveTextContent("8 PCS");                                  // a single row keeps its own unit
    const key = unit === null ? "stockbal.mv.mixed_hint" : "stockbal.mv.unit_unavailable";
    expect(screen.getByTestId(hint)).toBeVisible();
    expect(screen.getByTestId(hint)).toHaveTextContent(catalog.ar[key]!);
    expect(catalog.en[key]).toBeTruthy();
    await userEvent.click(screen.getByRole("tab", { name: catalog.ar["stockbal.mv.scope.groups"]! }));
    const group = screen.getByTestId("mv-group-FRUIT");
    const cells = within(group).getAllByRole("cell");
    expect(cells[6]).toHaveTextContent("—");
    expect(cells[7]).toHaveTextContent("120");
    expect(group).not.toHaveTextContent("PCS");
    expect(group).not.toHaveTextContent("undefined");
    expect(screen.getByTestId(hint)).toHaveTextContent(catalog.ar[key]!);
  });

  it("keeps report-wide warehouse subtotals while item membership follows the shared detail page", async () => {
    const warehouses = [{ warehouseId: "w1", code: "W1", nameAr: "المستودع الأول", nameEn: "First", totals: { ...amounts, closingValue: 420 }, unitCode: null }];
    const item = (code: string) => ({ itemId: code, code, nameAr: null, nameEn: null, totals: { ...amounts, closingValue: 240 }, unitCode: "PCS" });
    const getStockMovement = vi.fn().mockResolvedValueOnce({ ...movement, total: 26, warehouses, items: [item("APPLE")] })
      .mockResolvedValueOnce({ ...movement, total: 26, warehouses, items: [item("PEAR")] });
    setup({ getStockMovement });
    await go("#/inventory/stock-balances");
    const select = (name: string) => userEvent.click(screen.getByRole("tab", { name: catalog.ar[name]! }));
    await userEvent.click(await screen.findByRole("tab", { name: catalog.ar["stockbal.tab.movement"]! }));
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));
    await screen.findByTestId("movement-table");
    await select("stockbal.mv.scope.warehouses");
    expect(screen.getByTestId("mv-warehouse-W1")).toHaveTextContent("420");
    expect(screen.getByTestId("mv-warehouse-W1")).not.toHaveTextContent("PCS");
    await select("stockbal.mv.scope.items");
    expect(screen.getByTestId("mv-item-APPLE")).toHaveTextContent("240");
    await userEvent.click(within(screen.getByTestId("mv-paging")).getByRole("button", { name: catalog.ar["inv.items.next"]! }));
    expect(await screen.findByTestId("mv-item-PEAR")).toHaveTextContent("240");
    expect(screen.queryByTestId("mv-item-APPLE")).toBeNull();
    expect(getStockMovement.mock.calls[1]?.[0]).toMatchObject({ offset: 25 });
    await select("stockbal.mv.scope.warehouses");
    expect(screen.getByTestId("mv-warehouse-W1")).toHaveTextContent("420");
    expect(screen.queryByTestId("mv-paging")).toBeNull();
    expect(getStockMovement).toHaveBeenCalledTimes(2);
  });

  it("pages with the filters of the report on screen, not with filters edited afterwards, and drops a slower older response", async () => {
    let releaseOld: (p: StockMovementPage) => void = () => {};
    const big: StockMovementPage = { ...movement, total: 60 };
    const getStockMovement = vi.fn()
      .mockResolvedValueOnce(big)                                                                       // run 1
      .mockImplementationOnce(() => new Promise<StockMovementPage>((res) => { releaseOld = res; }))     // Next (slow)
      .mockResolvedValue({ ...big, rows: [] });                                                          // anything later
    setup({ getStockMovement });
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: catalog.ar["stockbal.tab.movement"]! }));
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.from"]!, { selector: "#mv-from" }), { target: { value: "2026-03-01" } });
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.to"]!, { selector: "#mv-to" }), { target: { value: "2026-03-31" } });
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));
    await screen.findByTestId("mv-APPLE-W1");
    fireEvent.change(screen.getByLabelText(catalog.ar["stockbal.search"]!, { selector: "#mv-search" }), { target: { value: "edited" } });   // edited, NOT applied
    await userEvent.click(within(screen.getByTestId("mv-paging")).getByRole("button", { name: catalog.ar["inv.items.next"]! }));
    await waitFor(() => expect(getStockMovement).toHaveBeenCalledTimes(2));
    expect(getStockMovement.mock.calls[1]![0]).toEqual(expect.objectContaining({ from: "2026-03-01", to: "2026-03-31", offset: 25, search: undefined }));
    // a newer run starts before the slow page answers; the slow answer must not replace it
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));
    await waitFor(() => expect(getStockMovement).toHaveBeenCalledTimes(3));
    await waitFor(() => expect(screen.getByTestId("movement-table")).toHaveTextContent(catalog.ar["stockbal.mv.none"]!));
    releaseOld({ ...big, from: "stale" });
    await new Promise((r) => setTimeout(r, 20));
    expect(screen.getByTestId("movement-table")).toHaveTextContent(catalog.ar["stockbal.mv.none"]!);
    expect(getStockMovement.mock.calls[2]![0]).toEqual(expect.objectContaining({ search: "edited", offset: 0 }));
  });

  it("never queries the server for an inverted range and says why; a server refusal is shown, not hidden", async () => {
    const client = setup();
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: catalog.ar["stockbal.tab.movement"]! }));
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.from"]!, { selector: "#mv-from" }), { target: { value: "2026-03-31" } });
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.to"]!, { selector: "#mv-to" }), { target: { value: "2026-03-01" } });
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));
    expect(await screen.findByTestId("mv-error")).toHaveTextContent(catalog.ar["stockbal.mv.range_invalid"]!);
    expect(client.getStockMovement).not.toHaveBeenCalled();
  });
});

describe("inventory movement export (Phase 3.8E, separate export permission, D-339)", () => {
  const runReport = async (client: ReturnType<typeof setup>) => {
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: catalog.ar["stockbal.tab.movement"]! }));
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.from"]!, { selector: "#mv-from" }), { target: { value: "2026-03-01" } });
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.to"]!, { selector: "#mv-to" }), { target: { value: "2026-03-31" } });
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));
    await screen.findByTestId("mv-APPLE-W1");
    return client;
  };

  it("shows no export button without the separate export permission, even with the view permission", async () => {
    await runReport(setup());
    expect(screen.queryByTestId("mv-export")).not.toBeInTheDocument();
  });

  it("with the export permission offers csv, xlsx and pdf of the APPLIED filters in the page language and saves the file", async () => {
    const created = vi.fn().mockReturnValue("blob:x");
    Object.assign(URL, { createObjectURL: created, revokeObjectURL: vi.fn() });
    const exportStockMovement = vi.fn().mockResolvedValue(new Blob(["x"]));
    const client = signedIn({
      listStockBalanceWarehouses: vi.fn().mockResolvedValue({ warehouses: [w1] }), listStockBalances: vi.fn().mockResolvedValue(page()), searchStockBalanceItems: vi.fn().mockResolvedValue({ items: [] }),
      getStockLedger: vi.fn().mockResolvedValue(ledger), getStockMovement: vi.fn().mockResolvedValue(movement), getStockReconciliation: vi.fn().mockResolvedValue(rec(0)), exportStockMovement,
    }, [...PERMS, "company.stockbalance.export"]);
    renderApp(client, prefs);
    await runReport(client as never);
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.to"]!, { selector: "#mv-to" }), { target: { value: "2026-03-15" } });      // a half-typed change is NOT exported
    for (const ext of ["csv", "xlsx", "pdf"]) expect(screen.getByTestId(`mv-export-${ext}`)).toHaveTextContent(catalog.ar[`stockbal.mv.export_${ext}`]!);
    await userEvent.click(screen.getByTestId("mv-export-xlsx"));
    await waitFor(() => expect(exportStockMovement).toHaveBeenCalledWith(expect.objectContaining({ from: "2026-03-01", to: "2026-03-31", lang: "ar" }), "xlsx"));
    await waitFor(() => expect(created).toHaveBeenCalled());
  });

  it("disables export while a new run is loading and never exports filters that are not on screen yet", async () => {
    Object.assign(URL, { createObjectURL: vi.fn().mockReturnValue("blob:x"), revokeObjectURL: vi.fn() });
    let release: (p: StockMovementPage) => void = () => {};
    const getStockMovement = vi.fn().mockResolvedValueOnce(movement).mockImplementationOnce(() => new Promise<StockMovementPage>((r) => { release = r; }));
    const exportStockMovement = vi.fn().mockResolvedValue(new Blob(["x"]));
    const client = signedIn({
      listStockBalanceWarehouses: vi.fn().mockResolvedValue({ warehouses: [w1] }), listStockBalances: vi.fn().mockResolvedValue(page()), searchStockBalanceItems: vi.fn().mockResolvedValue({ items: [] }),
      getStockLedger: vi.fn().mockResolvedValue(ledger), getStockMovement, getStockReconciliation: vi.fn().mockResolvedValue(rec(0)), exportStockMovement,
    }, [...PERMS, "company.stockbalance.export"]);
    renderApp(client, prefs);
    await runReport(client as never);
    fireEvent.change(screen.getByLabelText(catalog.ar["stock.to"]!, { selector: "#mv-to" }), { target: { value: "2026-03-20" } });
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["stockbal.mv.run"]! }));        // a second run, still loading
    await waitFor(() => expect(screen.getByTestId("mv-export-csv")).toBeDisabled());
    await userEvent.click(screen.getByTestId("mv-export-csv"));
    expect(exportStockMovement).not.toHaveBeenCalled();
    release({ ...movement, to: "2026-03-20" });
    await waitFor(() => expect(screen.getByTestId("mv-export-csv")).toBeEnabled());
    await userEvent.click(screen.getByTestId("mv-export-csv"));
    await waitFor(() => expect(exportStockMovement).toHaveBeenCalledWith(expect.objectContaining({ to: "2026-03-20" }), "csv"));
  });

  it("has Arabic and English texts for every export label and refusal", () => {
    for (const k of ["stockbal.mv.export_csv", "stockbal.mv.export_xlsx", "stockbal.mv.export_pdf", "stockbal.error.export_too_large", "stockbal.error.export_unavailable"]) {
      expect(catalog.ar[k], k).toBeTruthy(); expect(catalog.en[k], k).toBeTruthy();
    }
  });
});

describe("view preferences: filters and columns (W1-S4, D-295)", () => {
  it("hides only optional columns (average cost, method); item, warehouse, quantity, value and the ledger action stay; the total row stays aligned; stored then cleared at sign-out", async () => {
    setup();
    await go("#/inventory/stock-balances");
    const r = await screen.findByTestId("bal-APPLE-W1");
    await hideOptional("balances-columns", ["item", "warehouse", "quantity", "value"], ["avg_cost", "method"]);
    const table = r.closest("table")!;
    expect(within(table.querySelector("thead")! as HTMLElement).queryByText(catalog.ar["stockbal.avg_cost"]!)).not.toBeInTheDocument();
    expect(within(table.querySelector("thead")! as HTMLElement).queryByText(catalog.ar["stockbal.method"]!)).not.toBeInTheDocument();
    expect(screen.getByTestId("total-value")).toHaveTextContent("120");
    const total = table.querySelector("tfoot tr")!;
    const span = Array.from(total.children).reduce((n, c) => n + Number(c.getAttribute("colspan") ?? 1), 0);
    expect(span).toBe(table.querySelectorAll("thead th").length);   // the total row spans exactly the visible columns
    expect(within(r).getByRole("button", { name: catalog.ar["stockbal.open_ledger"]! })).toBeInTheDocument();
    aligned(table);
    expect(storedHidden(prefs, "stock.balances")).toEqual(["avg_cost", "method"]);
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(Object.keys(localStorage).filter((k) => k.startsWith("hasm.pref.v1.view."))).toEqual([]));
  });

  it("collapsed filters keep the as-of date mounted and still reach the server; the summary shows the as-of date", async () => {
    const client = setup();
    await go("#/inventory/stock-balances");
    await screen.findByTestId("bal-APPLE-W1");
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    fireEvent.change(screen.getAllByLabelText(catalog.ar["stockbal.as_of"]!)[0]!, { target: { value: "2026-03-31" } });
    await waitFor(() => expect(client.listStockBalances).toHaveBeenLastCalledWith(expect.objectContaining({ asOf: "2026-03-31" })));
    expect(screen.getByTestId("report-filters-summary")).toHaveTextContent("2026-03-31");
  });

  it("M1: a partial as-of date sends no request; a complete valid date does; clearing it returns to no as-of", async () => {
    const client = setup();
    await go("#/inventory/stock-balances");
    await screen.findByTestId("bal-APPLE-W1");
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    const el = screen.getAllByLabelText(catalog.ar["stockbal.as_of"]!)[0]! as HTMLInputElement;
    const calls = () => (client.listStockBalances as unknown as { mock: { calls: unknown[][] } }).mock.calls.length;
    const before = calls();
    fireEvent.change(el, { target: { value: "2026-0" } });
    fireEvent.change(el, { target: { value: "2026-03-3x" } });
    expect(el.value).toBe("2026-03-3x");
    await new Promise((r) => setTimeout(r, 450));   // longer than the screen's 250 ms debounce, so a request caused by a partial date would already have been sent
    expect(calls()).toBe(before);
    fireEvent.change(el, { target: { value: "2026-03-31" } });
    await waitFor(() => expect(client.listStockBalances).toHaveBeenLastCalledWith(expect.objectContaining({ asOf: "2026-03-31" })));
    fireEvent.change(el, { target: { value: "" } });
    await waitFor(() => expect(client.listStockBalances).toHaveBeenLastCalledWith(expect.not.objectContaining({ asOf: "2026-03-31" })));
  });
});


describe("stock tracking balances tab (S5)", () => {
  const view = "company.stocktracking.view";
  const trackingPage = {
    total: 1, expiringSoonDays: 30, operativeDate: "2026-12-08",
    items: [{ kind: "lot", itemId: "i1", itemCode: "APPLE", warehouseId: "w1", warehouseCode: "W1",
      lotCode: "LOT-0001", quantity: 8, expiresOn: "2026-12-20", registeredExpiresOn: "2026-12-19",
      expiryCorrected: true, state: "expiring_soon" }],
  };

  it("does not expose the tab or make tracking requests without company-wide view permission", async () => {
    const list = vi.fn().mockResolvedValue(trackingPage);
    setup({ listStockTrackingBalances: list }, PERMS.filter((p) => p !== view));
    await go("#/inventory/stock-balances");
    await screen.findByTestId("stock-balances");
    expect(screen.queryByRole("tab", { name: "أرصدة التتبع" })).not.toBeInTheDocument();
    expect(list).not.toHaveBeenCalled();
  });

  it("loads tracking only on opening the tab and uses the server's expiry state", async () => {
    const list = vi.fn().mockResolvedValue(trackingPage);
    setup({ listStockTrackingBalances: list }, [...PERMS, view]);
    await go("#/inventory/stock-balances");
    const tab = await screen.findByRole("tab", { name: "أرصدة التتبع" });
    expect(list).not.toHaveBeenCalled();
    await userEvent.click(tab);
    expect(await screen.findByText("LOT-0001")).toBeInTheDocument();
    const row = screen.getByText("LOT-0001").closest("tr")!;
    expect(within(row).getByText("قريبة الانتهاء")).toBeInTheDocument();
    expect(within(row).getByText("2026-12-19")).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText("حالة الصلاحية"), "expired");
    await waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ state: "expired", skip: 0 })));
  });

  it("M1: a partial tracking date sends no request; a complete valid date does", async () => {
    const list = vi.fn().mockResolvedValue(trackingPage);
    setup({ listStockTrackingBalances: list }, [...PERMS, view]);
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: "أرصدة التتبع" }));
    await screen.findByText("LOT-0001");
    const el = screen.getByLabelText("تاريخ احتساب الحالة") as HTMLInputElement;
    const before = list.mock.calls.length;
    fireEvent.change(el, { target: { value: "2026-1" } });
    fireEvent.change(el, { target: { value: "2026-12-3x" } });
    expect(el.value).toBe("2026-12-3x");
    await new Promise((r) => setTimeout(r, 450));
    expect(list.mock.calls.length).toBe(before);
    fireEvent.change(el, { target: { value: "2026-12-31" } });
    await waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ asOf: "2026-12-31" })));
  });

  it("opens a lot trace with its exact identifier and preserves the server's movement direction", async () => {
    const trace = vi.fn().mockResolvedValue({
      total: 1, subject: { kind: "lot", id: "lot1", itemId: "i1", itemCode: "APPLE", lotCode: "LOT-0001", expiryCorrected: false },
      items: [{ entryId: "entry1", sourceKind: "stock_document", sourceId: "doc1", sourceNumber: "SR-1",
        warehouseId: "w1", warehouseCode: "W1", direction: "in", quantity: 8, effectiveDate: "2026-12-08",
        recordedAtUtc: "2026-12-08T10:00:00Z", isReversal: false, sourceReversed: false }],
    });
    setup({ listStockTrackingBalances: vi.fn().mockResolvedValue(trackingPage), getStockTrackingLotTrace: trace }, [...PERMS, view]);
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: "أرصدة التتبع" }));
    await userEvent.click(await screen.findByRole("button", { name: "تتبع الحركات" }));
    await waitFor(() => expect(trace).toHaveBeenCalledWith(expect.objectContaining({ itemId: "i1", lotCode: "LOT-0001", skip: 0 })));
    expect(await screen.findByText("SR-1")).toBeInTheDocument();
    expect(screen.getByText("وارد")).toBeInTheDocument();
  });
});

describe("tracking identifiers (D5)", () => {
  it("keeps item, warehouse and tracking identifiers unbroken in their table cells", async () => {
    setup({ listStockTrackingBalances: vi.fn().mockResolvedValue({
      total: 1, expiringSoonDays: 30, operativeDate: "2026-12-08",
      items: [{ kind: "serial", itemId: "i1", itemCode: "PHONE-X", warehouseId: "w1", warehouseCode: "WH-01",
        serial: "SN-2026-0001", quantity: 1, expiryCorrected: false, state: "valid" }],
    }) }, [...PERMS, "company.stocktracking.view"]);
    await go("#/inventory/stock-balances");
    await userEvent.click(await screen.findByRole("tab", { name: "أرصدة التتبع" }));
    const tracking = await screen.findByTestId("stock-tracking-balances");
    for (const code of ["PHONE-X", "WH-01", "SN-2026-0001"]) {
      const identifier = await within(tracking).findByText(code);
      expect(identifier).toHaveAttribute("dir", "auto");
      expect(identifier.closest("td")).toHaveClass("nowrap");
    }
  });
});

describe("Q-L41 (A7-M1, D-278): the movement range and the reconciliation date default to the company business date", () => {
  const type = (el: HTMLInputElement, v: string) => fireEvent.change(el, { target: { value: v } });
  const mvTo = () => document.getElementById("mv-to") as HTMLInputElement;
  const mvFrom = () => document.getElementById("mv-from") as HTMLInputElement;
  const recDate = () => document.getElementById("sr-date") as HTMLInputElement;
  const openTab = async (s: ReturnType<typeof slowSettings>, key: string) => { setup({ getSettings: s.fn }); await go("#/inventory/stock-balances"); await userEvent.click(await screen.findByRole("tab", { name: catalog.ar[key]! })); };
  it("movement range: 'to' follows the zone while untouched and the month start follows with it", async () => {
    await withLateClock(async () => { const s = slowSettings(); await openTab(s, "stockbal.tab.movement"); expect(mvTo().value).toBe("2026-11-30"); expect(mvFrom().value).toBe("2026-11-01"); s.arrive(); await waitFor(() => expect(mvTo().value).toBe("2026-12-01")); expect(mvFrom().value).toBe("2026-12-01"); }, "2026-11-30T22:30:00Z");
  });
  it("movement range: a typed 'to' and a typed 'from' are never overwritten", async () => {
    await withLateClock(async () => { const s = slowSettings(); await openTab(s, "stockbal.tab.movement"); type(mvFrom(), "2026-01-05"); await expectKeepsTyped(mvTo, type, s); expect(mvFrom().value).toBe("2026-01-05"); });
  });
  it("reconciliation date: follows the zone while untouched", async () => {
    await withLateClock(async () => { const s = slowSettings(); await openTab(s, "stockbal.tab.reconciliation"); await expectFollowsZone(recDate, s); });
  });
  it("reconciliation date: keeps a typed date", async () => {
    await withLateClock(async () => { const s = slowSettings(); await openTab(s, "stockbal.tab.reconciliation"); await expectKeepsTyped(recDate, type, s); });
  });
});

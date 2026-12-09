import { WorkspaceLayoutProvider, I18nProvider, PreferenceStoreProvider, PREFERENCE_KEYS, createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

const row = { itemId: "i1", itemCode: "A-1", itemNameAr: "قلم", itemNameEn: "Pen", warehouseId: "w1", warehouseCode: "W1", warehouseNameAr: "الرئيسي", warehouseNameEn: "Main", baseUnitCode: "PCS", minQuantity: 10, onHandQuantity: 4, availableQuantity: null, availableQuantityReason: "reservations_not_implemented", shortfall: 6, thresholdRevision: 1 };
let prefs = createMemoryPreferenceStore();
const STOCK = [...ALL_PERMISSIONS, "company.stockbalance.view"];
async function enter(locale: "en" | "ar" = "en", perms = STOCK) {
  const listLowStock = vi.fn().mockResolvedValue({ total: 1, items: [row] });
  const c = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), listLowStock }, perms);
  localStorage.setItem("hasm.locale", locale);
  render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
  return listLowStock;
}
const choose = async (id: string) => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId(`view-menu-${id}`)); };

const realMatchMedia = window.matchMedia;
afterEach(() => { window.matchMedia = realMatchMedia; });
beforeEach(() => { prefs = createMemoryPreferenceStore(); localStorage.clear(); window.location.hash = ""; });

describe("bottom panel with widgets (W2-S6)", () => {
  it("offers the Widgets entry only to a user who may use at least one widget, and calls nothing while it is off", async () => {
    const c = await enter("en", ALL_PERMISSIONS);
    await userEvent.click(screen.getByTestId("view-menu-button"));
    expect(screen.getByTestId("view-menu-calculator")).toBeInTheDocument();
    expect(screen.queryByTestId("view-menu-widgets")).toBeNull();
    expect(c).not.toHaveBeenCalled();
  });

  it("is off by default; choosing Widgets opens the bottom region with the low-stock widget (no tabs for a single panel) and reads the list once", async () => {
    const c = await enter();
    expect(screen.queryByTestId("widgets-panel")).toBeNull();
    expect(c).not.toHaveBeenCalled();
    await choose("widgets");
    expect(await screen.findByTestId("lowstock-A-1-W1")).toBeInTheDocument();
    expect(screen.queryByRole("tablist")).toBeNull();
    expect(screen.queryByTestId("calculator")).toBeNull();
    expect(screen.getByTestId("workspace-bottom")).toHaveAttribute("aria-label", "Widgets");
    expect(c).toHaveBeenCalledTimes(1);
    expect(prefs.get(PREFERENCE_KEYS.workspaceBottom)).toEqual({ calculator: false, widgets: true });
  });

  it("the available quantity reads 'not tracked (no reservations yet)' in English and Arabic", async () => {
    await enter("en");
    await choose("widgets");
    expect(await screen.findByTestId("lowstock-available-A-1-W1")).toHaveTextContent("Not tracked (no reservations yet)");
  });

  it("Arabic: right-to-left, Arabic labels and the Arabic 'not tracked' text", async () => {
    await enter("ar");
    expect(document.documentElement.dir).toBe("rtl");
    await choose("widgets");
    expect(await screen.findByTestId("lowstock-available-A-1-W1")).toHaveTextContent("غير متتبَّع (لا حجوزات بعد)");
    expect(screen.getByTestId("workspace-bottom")).toHaveAttribute("aria-label", "الودجات");
  });

  it("on a phone the calculator and Widgets share the bottom region through the shared Tabs without losing the calculator state (there is no desktop bottom dock)", async () => {
    window.matchMedia = ((q: string) => ({ matches: q.includes("48rem"), media: q, onchange: null, addEventListener() {}, removeEventListener() {}, addListener() {}, removeListener() {}, dispatchEvent: () => false })) as unknown as typeof window.matchMedia;
    await enter();
    await choose("calculator");
    expect(screen.getByTestId("calculator")).toBeInTheDocument();
    expect(screen.queryByRole("tablist")).toBeNull();
    await userEvent.click(screen.getByTestId("calc-key-digit-7"));
    await choose("widgets");
    const tabs = within(screen.getByTestId("bottom-tabs"));
    expect(tabs.getAllByRole("tab").map((x) => x.textContent)).toEqual(["Calculator", "Widgets"]);
    expect(screen.getByTestId("workspace-bottom")).toHaveAttribute("aria-label", "Bottom panel");
    await userEvent.click(tabs.getByRole("tab", { name: "Widgets" }));
    expect(await screen.findByTestId("lowstock-A-1-W1")).toBeVisible();
    await userEvent.click(tabs.getByRole("tab", { name: "Calculator" }));
    expect(screen.getByTestId("calc-display")).toHaveValue("7");   // switching tabs never resets input
    await choose("widgets");                                       // switch Widgets off: the calculator stays alone
    expect(screen.queryByRole("tablist")).toBeNull();
    expect(screen.getByTestId("calculator")).toBeInTheDocument();
    expect(prefs.get(PREFERENCE_KEYS.workspaceBottom)).toEqual({ calculator: true, widgets: false });
  });

  it("switching the last panel off hides the region", async () => {
    await enter();
    await choose("widgets");
    await screen.findByTestId("widgets-panel");
    await choose("widgets");
    expect(screen.queryByTestId("widgets-panel")).toBeNull();
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    expect(prefs.get(PREFERENCE_KEYS.workspaceBottom)).toBeUndefined();
  });

  it("a stored choice never grants a widget: without the permission nothing is rendered or requested", async () => {
    prefs.set(PREFERENCE_KEYS.workspaceBottom, { calculator: false, widgets: true });
    prefs.set(PREFERENCE_KEYS.workspaceWidgets, { ids: ["low-stock"] });
    const c = await enter("en", ALL_PERMISSIONS);
    await choose("calculator");
    expect(screen.queryByTestId("widgets-panel")).toBeNull();
    expect(screen.queryByTestId("widget-lowstock")).toBeNull();
    expect(c).not.toHaveBeenCalled();
  });
});

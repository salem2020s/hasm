import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { vi, beforeEach, describe, expect, it } from "vitest";
import { App } from "./App";
import { screenCapabilities } from "./commands";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-3b batch 4 (D-439): Chart of accounts, Cost centers and Inventory items register their own reload as "Refresh this list". Same rules as D-432/D-434/D-437. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const stamp = { createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z" };
const acc = { id: "a1", code: "1", nameAr: "الأصول", nameEn: "Assets", parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: true, isActive: true, postable: false, hasChildren: false, currencyPolicy: "base", currencyCode: null, template: null, revision: 1, ...stamp };
const center = { id: "c1", code: "OPS", nameAr: "التشغيل", nameEn: "Operations", parentId: null, branchId: null, isGroup: false, isActive: true, canReceiveAllocations: true, hasChildren: false, revision: 1, ...stamp };
const invCaps = { unitsView: true, unitsCreate: false, unitsUpdate: false, unitsActivate: false, groupsView: true, groupsCreate: false, groupsUpdate: false, groupsActivate: false, itemsView: true, itemsCreate: true, itemsUpdate: true, itemsActivate: true, barcodesCreate: true, barcodesActivate: true, settingsView: false, settingsConfigure: false };
const group = { id: "g-food", code: "FOOD", nameAr: "أغذية", nameEn: "Food", parentId: null, valuation: 1, effectiveValuation: 1, isActive: true, revision: 1, ...stamp };
const unit = { id: "u-pcs", code: "PCS", nameAr: "قطعة", nameEn: "Piece", decimals: 0, isActive: true, revision: 1, ...stamp };

const SCREENS = [
  { name: "chart of accounts", hash: "#/company/accounts", perms: ["company.accounts.view", "company.accounts.create"], button: "accounts.add_child", counter: "listAccounts",
    mocks: () => ({ getCurrencies: vi.fn().mockResolvedValue({ currencies: [], baseCurrency: "SAR", baseCurrencySelected: true }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: [acc], settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false }, templates: [], usageChecksImplemented: false, can: { create: true, update: true, activate: true, recode: true, restructure: true, configure: true } }) }) },
  { name: "cost centers", hash: "#/company/cost-centers", perms: ["company.costcenters.view", "company.costcenters.create"], button: "cc.new", counter: "listCostCenters",
    mocks: () => ({ listCostCenters: vi.fn().mockResolvedValue({ costCenters: [center], can: { create: true, update: true, activate: true, recode: true, restructure: true } }), listBranches: vi.fn().mockResolvedValue({ branches: [] }) }) },
  { name: "inventory items", hash: "#/inventory/items", perms: ["company.items.view", "company.items.create"], button: "inv.items.new", counter: "listInventoryItems",
    mocks: () => ({ getInventoryCapabilities: vi.fn().mockResolvedValue(invCaps), listInventoryGroups: vi.fn().mockResolvedValue({ groups: [group] }), listInventoryUnits: vi.fn().mockResolvedValue({ units: [unit] }),
      listInventoryItems: vi.fn().mockResolvedValue({ items: [], total: 0 }) }) },
] as const;

const go = (hash: string) => { window.location.hash = hash; window.dispatchEvent(new HashChangeEvent("hashchange")); };
const boot = async (perms: string[], loc: "ar" | "en", mocks: Record<string, unknown>) => {
  localStorage.setItem("hasm.locale", loc);
  const prefs = createMemoryPreferenceStore();
  render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={signedIn(mocks, perms)} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
};
const openPalette = async () => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId("view-menu-find-commands")); return screen.findByTestId("command-palette-input"); };

describe.each(SCREENS)("Refresh this list on $name", (s) => {
  it.each(["ar", "en"] as const)("is offered on the list and reloads it once more (%s)", async (loc) => {
    const mocks = s.mocks() as Record<string, ReturnType<typeof vi.fn>>;
    await boot([...s.perms], loc, mocks);
    go(s.hash);
    await waitFor(() => expect(mocks[s.counter]).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(screenCapabilities().sort()).toEqual(["view.create", "view.refresh"]));
    const input = await openPalette();
    await userEvent.type(input, catalog[loc]["cmd.view.refresh"]!);
    await userEvent.click(await screen.findByTestId("palette-view.refresh"));
    await waitFor(() => expect(mocks[s.counter]).toHaveBeenCalledTimes(2));
  });

  it("a user without the screen's permission gets no list, no capability and no command", async () => {
    const mocks = s.mocks() as Record<string, ReturnType<typeof vi.fn>>;
    await boot(["company.currencies.view"], "en", mocks);
    go(s.hash);
    await screen.findByTestId("forbidden");
    expect(screenCapabilities()).toEqual([]);
    const input = await openPalette();
    await userEvent.type(input, catalog.en["cmd.view.refresh"]!);
    expect(screen.queryByTestId("palette-view.refresh")).toBeNull();
    expect(mocks[s.counter]).not.toHaveBeenCalled();
  });

  it("is withdrawn while the editor is open", async () => {
    const mocks = s.mocks() as Record<string, ReturnType<typeof vi.fn>>;
    await boot([...s.perms], "en", mocks);
    go(s.hash);
    await waitFor(() => expect(screenCapabilities()).toEqual(["view.refresh"]));
    await userEvent.click(await screen.findByRole("button", { name: catalog.en[s.button]! }));
    await waitFor(() => expect(screenCapabilities()).toEqual([]));
    expect(screen.queryByTestId("not-found")).toBeNull();
    expect(screen.queryByTestId("forbidden")).toBeNull();
    expect(document.querySelector("main")?.textContent?.length).toBeGreaterThan(20);        // the page is still rendered (not a crash that unmounts everything)
  });
});

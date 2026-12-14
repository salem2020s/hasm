import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { vi, beforeEach, describe, expect, it } from "vitest";
import { App } from "./App";
import { screenCapabilities } from "./commands";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-3b batch 3 (D-437): Branches, Warehouses, Inventory groups and Inventory units register their own reload as "Refresh this list". Same rules as D-432/D-434. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const stamp = { createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z" };
const addr = { addressLine1: null, addressLine2: null, city: null, region: null, postalCode: null, phone: null, email: null, website: null };
const branch = { id: "b-main", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main Branch", isActive: true, isMain: true, activationEpoch: 1, seeded: true, ...addr, revision: 1, ...stamp };
const wh = { id: "w-1", branchId: "b-main", code: "WH1", nameAr: "المستودع الأول", nameEn: "First Warehouse", isActive: true, activationEpoch: 1, ...addr, revision: 1, ...stamp };
const invCaps = { unitsView: true, unitsCreate: true, unitsUpdate: true, unitsActivate: true, groupsView: true, groupsCreate: true, groupsUpdate: true, groupsActivate: true, itemsView: true, itemsCreate: false, itemsUpdate: false, itemsActivate: false, barcodesCreate: false, barcodesActivate: false, settingsView: false, settingsConfigure: false };
const group = { id: "g-food", code: "FOOD", nameAr: "أغذية", nameEn: "Food", parentId: null, valuation: 1, effectiveValuation: 1, isActive: true, revision: 1, ...stamp };
const unit = { id: "u-pcs", code: "PCS", nameAr: "قطعة", nameEn: "Piece", decimals: 0, isActive: true, revision: 1, ...stamp };

const SCREENS = [
  { name: "branches", hash: "#/company/branches", perms: ["company.branches.view", "company.branchstructure.create"], button: "branches.new", counter: "listBranches",
    mocks: () => ({ listBranches: vi.fn().mockResolvedValue({ branches: [branch], limit: 5, everCreated: 1, can: { create: true, activate: true, designate: true, update: ["b-main"] } }) }) },
  { name: "warehouses", hash: "#/company/warehouses", perms: ["company.warehouses.view", "company.warehousestructure.create"], button: "warehouses.new", counter: "listWarehouses",
    mocks: () => ({ listWarehouses: vi.fn().mockResolvedValue({ warehouses: [wh], branches: [{ id: "b-main", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main Branch", isActive: true }], limit: 5, everCreated: 1, can: { create: true, activate: true, update: ["w-1"] } }) }) },
  { name: "inventory groups", hash: "#/inventory/groups", perms: ["company.itemgroups.view", "company.itemgroups.create"], button: "inv.groups.new", counter: "listInventoryGroups",
    mocks: () => ({ getInventoryCapabilities: vi.fn().mockResolvedValue(invCaps), listInventoryGroups: vi.fn().mockResolvedValue({ groups: [group] }) }) },
  { name: "inventory units", hash: "#/inventory/units", perms: ["company.units.view", "company.units.create"], button: "inv.units.new", counter: "listInventoryUnits",
    mocks: () => ({ getInventoryCapabilities: vi.fn().mockResolvedValue(invCaps), listInventoryUnits: vi.fn().mockResolvedValue({ units: [unit] }) }) },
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
    await boot(["company.accounts.view"], "en", mocks);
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

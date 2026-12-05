import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { vi, beforeEach, describe, expect, it } from "vitest";
import { App } from "./App";
import { screenCapabilities } from "./commands";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-3b batch 2 (D-434): Journal, Stock documents, Commercial documents and Stocktakes lists register their own reload as "Refresh this list". Same rules as batch 1: offered only while the list is shown; no permission of its own. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const w = [{ id: "w1", code: "W1", nameAr: "مخزن", nameEn: "Store", isActive: true }];
const SCREENS = [
  { name: "journal", hash: "#/accounting/journal", perm: "company.journal.view", counter: "listJournal", mocks: () => ({ listJournal: vi.fn().mockResolvedValue({ entries: [], total: 0, can: { create: false, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } }) }) },
  { name: "stock documents", hash: "#/inventory/stock-documents", perm: "company.stockdocs.view", counter: "listStockDocuments", mocks: () => ({
    getStockDocumentCapabilities: vi.fn().mockResolvedValue({ view: ["w1"], create: [], update: [], submit: [], approve: [], cancel: [] }), listStockWarehouses: vi.fn().mockResolvedValue({ warehouses: w }),
    listStockDocuments: vi.fn().mockResolvedValue({ documents: [], total: 0 }) }) },
  { name: "commercial documents", hash: "#/commercial/documents", perm: "company.commercialdocs.view", counter: "listCommercialDocuments", mocks: () => ({
    listCommercialDocumentTypes: vi.fn().mockResolvedValue(["commercial_test"]), listCommercialDocuments: vi.fn().mockResolvedValue({ documents: [], total: 0 }) }) },
  { name: "stocktakes", hash: "#/inventory/stocktakes", perm: "company.stocktake.view", counter: "listStocktakes", mocks: () => ({
    getStocktakeCapabilities: vi.fn().mockResolvedValue({ view: ["w1"], create: [], update: [], submit: [], approve: [], cancel: [] }), listStocktakeWarehouses: vi.fn().mockResolvedValue({ warehouses: w }),
    listStocktakes: vi.fn().mockResolvedValue({ stocktakes: [], total: 0 }) }) },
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
    await boot([s.perm], loc, mocks);
    go(s.hash);
    await waitFor(() => expect(mocks[s.counter]).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(screenCapabilities()).toEqual(["view.refresh"]));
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
});

import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { vi, beforeEach, describe, expect, it } from "vitest";
import { App } from "./App";
import { screenCapabilities } from "./commands";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-3b (D-432, D-434; PR 517 F1, PR 518 F2): "Refresh this list" is NOT offered while an editor or entry is open, only while the list is shown. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const w = [{ id: "w1", code: "W1", nameAr: "مخزن", nameEn: "Store", isActive: true }];
const stockCaps = { view: ["w1"], create: ["w1"], update: ["w1"], submit: ["w1"], approve: ["w1"], cancel: ["w1"] };
const SCREENS = [
  { name: "journal", hash: "#/accounting/journal", perms: ["company.journal.view", "company.journal.create"], button: "jrn.new", mocks: () => ({ listJournal: vi.fn().mockResolvedValue({ entries: [], total: 0, can: { create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } }) }) },
  { name: "stock documents", hash: "#/inventory/stock-documents", perms: ["company.stockdocs.view"], button: "stock.new.1", mocks: () => ({
    getStockDocumentCapabilities: vi.fn().mockResolvedValue(stockCaps), listStockWarehouses: vi.fn().mockResolvedValue({ warehouses: w }), listStockDocuments: vi.fn().mockResolvedValue({ documents: [], total: 0 }) }) },
  { name: "commercial documents", hash: "#/commercial/documents", perms: ["company.commercialdocs.view", "company.commercialdocs.create"], button: "commdoc.new", mocks: () => ({
    listCommercialDocumentTypes: vi.fn().mockResolvedValue(["commercial_test"]), listCommercialDocuments: vi.fn().mockResolvedValue({ documents: [], total: 0 }) }) },
  { name: "stocktakes", hash: "#/inventory/stocktakes", perms: ["company.stocktake.view"], button: "stk.new", mocks: () => ({
    getStocktakeCapabilities: vi.fn().mockResolvedValue(stockCaps), listStocktakeWarehouses: vi.fn().mockResolvedValue({ warehouses: w }), listStocktakes: vi.fn().mockResolvedValue({ stocktakes: [], total: 0 }) }) },
  { name: "parties", hash: "#/company/parties", perms: ["company.parties.view", "company.parties.create"], button: "pty.new", mocks: () => ({
    getPartyCapabilities: vi.fn().mockResolvedValue({ view: true, create: true, update: false, submit: false, configure: false }), listParties: vi.fn().mockResolvedValue({ parties: [], total: 0 }) }) },
] as const;

const go = (hash: string) => { window.location.hash = hash; window.dispatchEvent(new HashChangeEvent("hashchange")); };

describe.each(SCREENS)("no Refresh while an editor is open: $name", (s) => {
  it("is advertised on the list and withdrawn once the editor or entry is open", async () => {
    localStorage.setItem("hasm.locale", "en");
    const prefs = createMemoryPreferenceStore();
    render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={signedIn(s.mocks(), [...s.perms])} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
    await screen.findByTestId("view-menu-button");
    go(s.hash);
    const open = await screen.findByRole("button", { name: catalog.en[s.button]! });
    await waitFor(() => expect(screenCapabilities().sort()).toEqual(["view.create", "view.refresh"]));
    await userEvent.click(open);
    await waitFor(() => expect(screen.queryByRole("button", { name: catalog.en[s.button]! })).toBeNull());   // the editor replaced the list
    expect(screen.queryByTestId("not-found")).toBeNull();
    expect(screen.queryByTestId("forbidden")).toBeNull();
    expect(screenCapabilities()).toEqual([]);
  });
});

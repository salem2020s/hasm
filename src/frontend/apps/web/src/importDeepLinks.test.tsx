import type { Account, AccountsResponse } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { importPath, IMPORT_ADAPTERS, requestedAdapter } from "./importLinks";
import { catalog } from "./messages";
import { routeSearch } from "./router";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** R5-B1: contextual import actions and safe adapter deep links on the ONE shared import screen (identical for Web and Tauri). */
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const IMPORTS = ["company.imports.view", "company.imports.upload"];
const adapterList = (usable: Record<string, boolean> = {}) => ({
  adapters: IMPORT_ADAPTERS.map((code) => ({ code, version: 1, nameAr: `ع-${code}`, nameEn: `E-${code}`, canUpload: usable[code] ?? true })),
  limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] },
});
const importApi = (usable: Record<string, boolean> = {}) => ({
  importAdapters: vi.fn().mockResolvedValue(adapterList(usable)),
  listImports: vi.fn().mockResolvedValue({ imports: [] }),
  uploadImport: vi.fn(),
  getImportSettings: vi.fn().mockResolvedValue({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: true } }),
});
const acc = (over: Partial<Account> = {}): Account => ({
  id: "a1", code: "1", nameAr: "الأصول", nameEn: "Assets", parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: true, isActive: true,
  postable: false, hasChildren: false, currencyPolicy: "base", currencyCode: null, template: null, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", ...over,
});
const accounts = (create: boolean): AccountsResponse => ({
  accounts: [acc()], settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false },
  templates: [{ key: "generic", nameAr: "دليل حسابات عام", nameEn: "Generic chart of accounts", accounts: 38 }], usageChecksImplemented: false,
  can: { create, update: create, activate: create, recode: create, restructure: create, configure: create },
});
const party = { id: "p1", code: "NR-1", displayName: "النور", isActive: true, linkState: 2, legalNameAr: "شركة النور", legalNameEn: null, hasOpenRequest: false, revision: 3, updatedAtUtc: "2026-11-17T10:00:00Z" };
const partyCaps = (create: boolean) => ({ view: true, create, update: create, submit: false, configure: false });
const selected = async () => (await screen.findByLabelText(new RegExp(catalog.ar["imp.adapter"]!))) as HTMLSelectElement;
const selectedEn = async () => (await screen.findByLabelText(new RegExp(catalog.en["imp.adapter"]!))) as HTMLSelectElement;
const newImport = async (locale: "ar" | "en" = "ar") => userEvent.click(await screen.findByRole("button", { name: catalog[locale]["imp.new_title"]! }));   // the upload stage lives in the New import wizard
const run = (over: Record<string, unknown>, perms: string[], locale?: "en") => {
  if (locale) localStorage.setItem("hasm.locale", locale);
  renderApp(signedIn({ ...importApi(), ...over }, [...ALL_PERMISSIONS, ...perms]));
};

describe("deep-link helpers", () => {
  it("builds a path carrying only a registered adapter code and accepts only registered codes", () => {
    expect(IMPORT_ADAPTERS).toHaveLength(5);
    for (const c of IMPORT_ADAPTERS) expect(requestedAdapter(new URLSearchParams(importPath(c).split("?")[1]))).toBe(c);
    for (const bad of ["", "journal-entries", "parties ", "PARTIES", "<script>", "parties&adapter=x", "../parties"]) expect(requestedAdapter(new URLSearchParams({ adapter: bad }))).toBeNull();
    expect(requestedAdapter(new URLSearchParams())).toBeNull();
  });
  it("routeSearch reads the query after the hash path and an empty set otherwise", () => {
    window.location.hash = "#/company/imports?adapter=parties&x=1";
    expect(routeSearch().get("adapter")).toBe("parties");
    window.location.hash = "#/company/imports";
    expect([...routeSearch().keys()]).toEqual([]);
  });
});

describe("R5-B1 import deep links and contextual actions", () => {
  it.each(IMPORT_ADAPTERS)("a deep link preselects %s on the import screen (Arabic, RTL)", async (code) => {
    run({}, IMPORTS);
    await go(`#/company/imports?adapter=${code}`);
    const select = await selected();
    expect(select.value).toBe(code);
    expect(within(select).getByRole("option", { selected: true })).toHaveTextContent(`ع-${code}`);
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.queryByTestId("imp-load-error")).toBeNull();
  });

  it("works in English (LTR) and still renders the page: the query is not part of the route", async () => {
    run({}, IMPORTS, "en");
    await go("#/company/imports?adapter=inventory-units");
    expect((await selectedEn()).value).toBe("inventory-units");
    expect(document.documentElement.dir).toBe("ltr");
    expect(screen.getByRole("heading", { level: 1, name: catalog.en["imp.title"]! })).toBeInTheDocument();
  });

  it("without a link, or with an unknown adapter, keeps the first usable adapter (no error, nothing reflected)", async () => {
    run({}, IMPORTS);
    await go("#/company/imports?adapter=general-ledger%3Cb%3E");
    await newImport();
    expect((await selected()).value).toBe("chart-of-accounts");
    expect(document.body.innerHTML).not.toContain("general-ledger");
  });

  it("ignores a link to an adapter the server does not allow this user to upload (permission is never granted by the link)", async () => {
    run(importApi({ parties: false }), IMPORTS);
    await go("#/company/imports?adapter=parties");
    const select = await selected();
    expect(select.value).toBe("chart-of-accounts");
    expect(within(select).queryByRole("option", { name: "ع-parties" })).toBeNull();
  });

  it("a deep link starts no upload and calls no mutating endpoint", async () => {
    const api = importApi();
    run(api, IMPORTS);
    await go("#/company/imports?adapter=parties");
    await selected();
    await userEvent.click(screen.getByRole("button", { name: catalog.ar["imp.stage.continue"]! }));   // the upload button belongs to the file stage
    expect(api.uploadImport).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: catalog.ar["imp.upload"]! })).toBeDisabled();
  });

  it("a deep link present on the very first load (reload or window start) opens the import screen with the adapter selected", async () => {
    window.location.hash = "#/company/imports?adapter=inventory-items";
    run({}, IMPORTS);
    expect((await selected()).value).toBe("inventory-items");
  });

  it("following a different link while the screen is open re-selects only a permitted adapter", async () => {
    run(importApi({ "inventory-groups": false }), IMPORTS);
    await go("#/company/imports?adapter=parties");
    expect((await selected()).value).toBe("parties");
    await go("#/company/imports?adapter=inventory-groups");
    await waitFor(() => expect(window.location.hash).toContain("inventory-groups"));
    expect((await selected()).value).toBe("parties");
    await go("#/company/imports?adapter=inventory-units");
    await waitFor(async () => expect((await selected()).value).toBe("inventory-units"));
  });

  it("Parties: the import action is shown with the import and party-create permissions and opens the import screen with Parties selected", async () => {
    run({ getPartyCapabilities: vi.fn().mockResolvedValue(partyCaps(true)), listParties: vi.fn().mockResolvedValue({ parties: [party], total: 1 }) }, [...IMPORTS, "company.parties.view", "company.parties.create"]);
    await go("#/company/parties");
    await userEvent.click(await screen.findByTestId("pty-import"));
    expect((await selected()).value).toBe("parties");
    expect(window.location.hash).toBe("#/company/imports?adapter=parties");
  });

  it.each([
    ["without the party-create permission", [...IMPORTS, "company.parties.view"]],
    ["without the import-upload permission", ["company.imports.view", "company.parties.view", "company.parties.create"]],
  ])("Parties: no import action %s", async (_n, perms) => {
    run({ getPartyCapabilities: vi.fn().mockResolvedValue(partyCaps(true)), listParties: vi.fn().mockResolvedValue({ parties: [party], total: 1 }) }, perms);
    await go("#/company/parties");
    await screen.findByTestId("pty-isolation");
    expect(screen.queryByTestId("pty-import")).toBeNull();
  });

  it("Chart of accounts: the action opens the import screen with the chart adapter selected; hidden without the create permission", async () => {
    run({ listAccounts: vi.fn().mockResolvedValue(accounts(true)), getCurrencies: vi.fn().mockResolvedValue({ currencies: [], baseCurrency: "SAR", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } }) }, [...IMPORTS, "company.accounts.view", "company.accounts.create"]);
    await go("#/company/accounts");
    await userEvent.click(await screen.findByTestId("accounts-import"));
    expect((await selected()).value).toBe("chart-of-accounts");
  });
  it("a typed deep link with unsaved edits asks first, restores the address, and after discard lands on the link with the adapter selected", async () => {
    run({ listAccounts: vi.fn().mockResolvedValue(accounts(true)), getCurrencies: vi.fn().mockResolvedValue({ currencies: [], baseCurrency: "SAR", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } }) }, [...IMPORTS, "company.accounts.view", "company.accounts.create"]);
    await go("#/company/accounts");
    await userEvent.click(await screen.findByRole("button", { name: "حساب جديد" }));
    await userEvent.type(screen.getByLabelText("الاسم بالعربية"), "مسودة");
    await go("#/company/imports?adapter=parties");
    const dialog = await screen.findByRole("dialog");
    expect(window.location.hash).toBe("#/company/accounts");
    expect(screen.getByLabelText("الاسم بالعربية")).toHaveValue("مسودة");
    await userEvent.click(within(dialog).getByRole("button", { name: catalog.ar["unsaved.discard"]! }));
    expect((await selected()).value).toBe("parties");
    expect(window.location.hash).toBe("#/company/imports?adapter=parties");
  });

  it("Chart of accounts: no import action without the account-create permission", async () => {
    run({ listAccounts: vi.fn().mockResolvedValue(accounts(false)), getCurrencies: vi.fn().mockResolvedValue({ currencies: [], baseCurrency: "SAR", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } }) }, [...IMPORTS, "company.accounts.view"]);
    await go("#/company/accounts");
    await screen.findByTestId("read-only");
    expect(screen.queryByTestId("accounts-import")).toBeNull();
  });

  it.each([
    ["#/inventory/units", "company.units.create", "inventory-units"],
    ["#/inventory/groups", "company.itemgroups.create", "inventory-groups"],
    ["#/inventory/items", "company.items.create", "inventory-items"],
  ])("Inventory %s: the action adopts the deep link (%s -> %s); hidden without the create permission", async (hash, perm, code) => {
    const caps = Object.fromEntries(["unitsView", "unitsCreate", "groupsView", "groupsCreate", "itemsView", "itemsCreate", "settingsView"].map((k) => [k, true]));
    const inv = {
      getInventoryCapabilities: vi.fn().mockResolvedValue(caps), listInventoryGroups: vi.fn().mockResolvedValue({ groups: [] }), listInventoryUnits: vi.fn().mockResolvedValue({ units: [] }),
      listInventoryItems: vi.fn().mockResolvedValue({ items: [], total: 0 }), getInventorySettings: vi.fn().mockResolvedValue({ defaultValuation: null, revision: 0 }),
    };
    const view = ["company.items.view", "company.itemgroups.view", "company.units.view"];
    run(inv, [...IMPORTS, ...view, perm]);
    await go(hash);
    await userEvent.click(await screen.findByRole("button", { name: catalog.ar["inv.import"]! }));
    expect((await selected()).value).toBe(code);
    expect(window.location.hash).toBe(`#/company/imports?adapter=${code}`);
  });

  it("Inventory items: no import action without the item-create permission", async () => {
    const caps = { itemsView: true, itemsCreate: true, groupsView: true, unitsView: true, settingsView: true };
    run({
      getInventoryCapabilities: vi.fn().mockResolvedValue(caps), listInventoryGroups: vi.fn().mockResolvedValue({ groups: [] }), listInventoryUnits: vi.fn().mockResolvedValue({ units: [] }),
      listInventoryItems: vi.fn().mockResolvedValue({ items: [], total: 0 }), getInventorySettings: vi.fn().mockResolvedValue({ defaultValuation: null, revision: 0 }),
    }, [...IMPORTS, "company.items.view"]);
    await go("#/inventory/items");
    await screen.findByRole("button", { name: catalog.ar["inv.items.new"]! });
    expect(screen.queryByRole("button", { name: catalog.ar["inv.import"]! })).toBeNull();
  });

  it("the contextual label exists in both locales", () => {
    expect(catalog.ar["imp.contextual"]).toBeTruthy();
    expect(catalog.en["imp.contextual"]).toBe("Import from a file");
  });
});

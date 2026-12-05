import type { Branch, CostCenter } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { listboxOptions, offeredOptions, pickOption } from "./comboTestKit";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** QA-08 conversion, second family: the branch and parent pickers of the cost centers editor and the branch picker of the cash accounts screen are the shared searchable Combobox. */
const A = (k: string) => catalog.ar[k]!;
const esc = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
const lbl = (k: string) => new RegExp(`^${esc(A(k))}\\s*\\*?$`);
const go = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; });

const branch = (id: string, code: string, nameAr: string, nameEn: string) => ({ id, code, nameAr, nameEn, isActive: true, isMain: false }) as unknown as Branch;
const BR = [branch("b1", "MAIN", "الفرع الرئيسي", "Main"), branch("b2", "NORTH", "فرع الشمال", "North")];
const cc = (over: Partial<CostCenter> = {}): CostCenter => ({ id: "c1", code: "OPS", nameAr: "التشغيل", nameEn: "Operations", parentId: null, branchId: null, isGroup: true, isActive: true, canReceiveAllocations: false, hasChildren: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", ...over });
const can = { create: true, update: true, activate: true, recode: true, restructure: true };

describe("cost centers editor: branch and parent are searchable comboboxes", () => {
  const open = () => {
    const client = signedIn({
      listCostCenters: vi.fn().mockResolvedValue({ costCenters: [cc(), cc({ id: "g2", code: "ADM", nameAr: "الإدارة", nameEn: "Admin" })], can }),
      listBranches: vi.fn().mockResolvedValue({ branches: BR, limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
      createCostCenter: vi.fn().mockResolvedValue(cc()),
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.costcenters.view", "company.branches.view"]);
    renderApp(client);
    return client;
  };

  it("a new cost center takes the branch and the parent chosen through the pickers, and 'none' stays null", async () => {
    const client = open();
    await go("#/company/cost-centers");
    await userEvent.click(await screen.findByRole("button", { name: A("cc.new") }));
    const branchField = await screen.findByLabelText(lbl("cc.branch"));
    const parentField = screen.getByLabelText(lbl("cc.parent"));
    expect(branchField).toHaveAttribute("role", "combobox");
    expect(parentField).toHaveAttribute("role", "combobox");
    await userEvent.type(screen.getByLabelText(lbl("cc.code")), "OPS-9");
    await userEvent.type(screen.getByLabelText(lbl("cc.name_en")), "Night shift");
    await userEvent.click(branchField);
    await userEvent.type(branchField, "NORTH");                                         // by code
    await waitFor(async () => expect(await listboxOptions()).toHaveLength(1));
    await userEvent.keyboard("{Enter}");
    await pickOption(parentField, /^ADM/);
    await userEvent.click(screen.getByRole("button", { name: A("common.save") }));
    await waitFor(() => expect(client.createCostCenter).toHaveBeenCalledWith({ code: "OPS-9", parentId: "g2", nameAr: null, nameEn: "Night shift", branchId: "b2", isGroup: false }));
  });

  it("without a choice the branch and the parent are null (the placeholder says so) and a chosen branch can be cleared", async () => {
    const client = open();
    await go("#/company/cost-centers");
    await userEvent.click(await screen.findByRole("button", { name: A("cc.new") }));
    const branchField = await screen.findByLabelText(lbl("cc.branch"));
    expect(branchField).toHaveAttribute("placeholder", A("cc.no_branch"));
    await pickOption(branchField, /^MAIN/);
    await userEvent.click(screen.getByRole("button", { name: A("combobox.clear") }));
    await userEvent.type(screen.getByLabelText(lbl("cc.code")), "OPS-8");
    await userEvent.type(screen.getByLabelText(lbl("cc.name_en")), "X");
    await userEvent.click(screen.getByRole("button", { name: A("common.save") }));
    await waitFor(() => expect(client.createCostCenter).toHaveBeenCalledWith(expect.objectContaining({ code: "OPS-8", parentId: null, branchId: null })));
  });
});

describe("QA-08 third family: exchange rates, rounding account, warehouses and branches pickers", () => {
  const overview = {
    direction: "base_per_foreign_unit", baseCurrency: "JOD", baseMinorUnits: 3, can: { create: true },
    currencies: [
      { currencyCode: "USD", nameEn: "US Dollar", minorUnits: 2, latestId: 7, latest: { id: 7, currencyCode: "USD", rate: "0.7100000000", validFrom: "2026-01-01", enteredAtUtc: "2026-01-01T08:00:00Z", enteredBy: "u", note: null } },
      { currencyCode: "EUR", nameEn: "Euro", minorUnits: 2, latestId: 0, latest: null },
    ],
  };
  const open = () => {
    const client = signedIn({
      getExchangeRates: vi.fn().mockResolvedValue(overview), getExchangeRateHistory: vi.fn().mockResolvedValue({ rates: [] }), enterExchangeRate: vi.fn().mockResolvedValue({ id: 8 }),
      getLedgerSettings: vi.fn().mockResolvedValue({ roundingAccountId: null, revision: 2, configured: true }), putLedgerSettings: vi.fn().mockResolvedValue({ roundingAccountId: "a2", revision: 3, configured: true }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: [{ id: "a1", code: "5101", nameAr: "فروقات", nameEn: "Differences", postable: true }, { id: "a2", code: "5102", nameAr: "تقريب", nameEn: "Rounding", postable: true }, { id: "g", code: "5", nameAr: "مجموعة", nameEn: "Group", postable: false }], settings: null, templates: [], usageChecksImplemented: false, can: {} }),
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.exchangerates.view", "company.exchangerates.create", "company.ledgersettings.view", "company.ledgersettings.configure"]);
    renderApp(client);
    return client;
  };

  it("the currency of a new rate and the history filter are comboboxes; choosing EUR sends EUR with the guard of that currency", async () => {
    const client = open();
    await go("#/company/exchange-rates");
    const field = await screen.findByLabelText(lbl("fx.currency"));
    expect(field).toHaveAttribute("role", "combobox");
    expect(field).toHaveAttribute("aria-required", "true");   // the required state stays exposed programmatically
    await pickOption(field, /^EUR/);
    await userEvent.type(screen.getByLabelText(lbl("fx.rate")), "0.8");
    await userEvent.click(screen.getByRole("button", { name: A("fx.save") }));
    await waitFor(() => expect(client.enterExchangeRate).toHaveBeenCalledWith(expect.objectContaining({ currencyCode: "EUR", rate: "0.8" }), 0));
    const filter = await screen.findByLabelText(A("fx.filter_currency"));
    expect(filter).toHaveAttribute("role", "combobox");
    await pickOption(filter, /^USD/);
    await waitFor(() => expect(client.getExchangeRateHistory).toHaveBeenLastCalledWith("USD"));
  });

  it("the rounding account is a clearable combobox that offers postable accounts only", async () => {
    const client = open();
    await go("#/company/exchange-rates");
    const field = await screen.findByRole("combobox", { name: A("lset.rounding_account") });
    expect(field).toHaveAttribute("role", "combobox");
    const offered = await offeredOptions(field);
    expect(offered.some((o) => /^5102/.test(o))).toBe(true);
    expect(offered.some((o) => /^5\s/.test(o) || /مجموعة/.test(o))).toBe(false);          // a group account is never offered
    await pickOption(field, /^5102/);
    await userEvent.click(within(screen.getByTestId("lset-form")).getByRole("button", { name: A("lset.save") }));
    await waitFor(() => expect(client.putLedgerSettings).toHaveBeenCalledWith("a2", 2));
  });
});

import type { CommercialDocument, InventoryItem, PartyRole } from "@hasm/api-client";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ALL_PERMISSIONS, apiError, renderApp, signedIn } from "./test-utils";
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

const STAMP = "2026-03-01T10:00:00Z";
const VIEW = "company.commercialdocs.view";
const ALL = [VIEW, "company.commercialdocs.create", "company.commercialdocs.update", "company.commercialdocs.submit", "company.commercialdocs.approve", "company.commercialdocs.cancel"];
const PERMS = [...ALL_PERMISSIONS, ...ALL, "company.partyroles.view", "company.items.view", "company.branches.view"];

const branch = { id: "b1", code: "BA", nameAr: "الفرع الأول", nameEn: "First branch", isActive: true, isMain: true, activationEpoch: 1, seeded: true };
const customer: PartyRole = { id: "r1", partyId: "p1", partyCode: "C1", partyName: "شركة الأمل", role: 1, isActive: true, paymentMode: 1, termDays: 0, creditLimit: null, controlAccountId: null, controlAccountCode: null, representativeId: null, revision: 1 };
const apple: InventoryItem = {
  id: "i1", code: "APPLE", nameAr: "تفاح", nameEn: "Apple", itemType: 1, groupId: "g", baseUnitId: "u-pcs", purchaseUnitId: null, salesUnitId: "u-box", isLot: false, isSerial: false, hasExpiry: false, notes: null, isActive: true, revision: 1,
  effectiveValuation: null, alternateUnits: [{ unitId: "u-box", unitCode: "BOX", factor: 12 }], createdAtUtc: STAMP, updatedAtUtc: STAMP,
};
const unitRows = [{ id: "u-pcs", code: "PCS" }, { id: "u-box", code: "BOX" }];
const doc = (over: Partial<CommercialDocument> = {}): CommercialDocument => ({
  id: "d1", docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "JOD", documentDate: "2026-03-10", mode: 1, status: 1, note: null, submittedBy: null, officialNumber: null, approvedBy: null,
  approvedAtUtc: null, sealedAtUtc: null, exchangeRate: null, totalNet: null, totalTax: null, totalGross: null, revision: 1, createdBy: "someone", lastEditedBy: "someone", createdAtUtc: STAMP, updatedAtUtc: STAMP, replayed: false,
  lines: [{ lineNo: 1, itemId: "i1", unitId: "u-box", quantity: 2, warehouseId: null, lineNet: null, pricingHash: null }],
  events: [{ kind: 1, fromStatus: null, toStatus: 1, revision: 1, actorUserId: "someone", reason: null, atUtc: STAMP }], ...over,
});
const approved = (over: Partial<CommercialDocument> = {}) => doc({
  status: 3, revision: 5, officialNumber: "2026-000001", submittedBy: "someone", approvedBy: "approver", approvedAtUtc: STAMP, sealedAtUtc: STAMP, exchangeRate: 1, totalNet: 20, totalTax: 3.2, totalGross: 23.2,
  lines: [{ lineNo: 1, itemId: "i1", unitId: "u-box", quantity: 2, warehouseId: null, lineNet: 20, pricingHash: "a".repeat(64) }], ...over,
});

function setup(over: Record<string, unknown> = {}, perms = PERMS, types = ["commercial_test"], docs: CommercialDocument[] = [doc()], current: CommercialDocument = doc()) {
  const client = signedIn({
    listCommercialDocumentTypes: vi.fn().mockResolvedValue(types),
    listCommercialDocuments: vi.fn().mockResolvedValue({ documents: docs, total: docs.length }),
    getCommercialDocument: vi.fn().mockResolvedValue(current),
    listBranches: vi.fn().mockResolvedValue({ branches: [branch], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    listPartyRoles: vi.fn().mockResolvedValue({ items: [customer], total: 1 }),
    listInventoryItems: vi.fn().mockResolvedValue({ items: [apple], total: 1 }),
    getInventoryItem: vi.fn().mockResolvedValue(apple),
    lookupInventoryUnits: vi.fn().mockResolvedValue(unitRows),
    getCommercialApprovals: vi.fn().mockResolvedValue({ plan: [], decisions: [] }),
    listDocumentLinks: vi.fn().mockResolvedValue([]), getLineQuantities: vi.fn().mockResolvedValue([]), createDocumentLink: vi.fn(),
    listCommercialLinkPairs: vi.fn().mockResolvedValue([1, 2, 3, 4].map((kind) => ({ source: "commercial_test", target: "commercial_test", kind }))),
    listShortCloses: vi.fn().mockResolvedValue([]), listShortCloseTypes: vi.fn().mockResolvedValue(["commercial_test"]), shortCloseDocument: vi.fn(),
    createCommercialDocument: vi.fn(), updateCommercialDocument: vi.fn(),
    ...over,
  }, perms);
  renderApp(client, prefs);
  return client;
}
const tab = (name: string) => screen.getByRole("tab", { name: new RegExp(`^${name}`) });
const openDoc = async () => { await go("#/commercial/documents"); await userEvent.click(await screen.findByRole("button", { name: "عرض" })); await screen.findByTestId("commercial-editor"); };

describe("commercial documents: types from the server registry and the list", () => {
  it("shows 'no document types activated' and offers no creation when the registry is empty (production), still listing what exists", async () => {
    const client = setup({}, PERMS, [], []);
    await go("#/commercial/documents");
    expect(await screen.findByTestId("no-types")).toHaveTextContent("لا توجد أنواع مستندات مفعّلة");
    expect(screen.queryByRole("button", { name: "مستند جديد" })).toBeNull();
    expect(screen.getByText("لا توجد مستندات بعد.")).toBeInTheDocument();
    expect(client.listCommercialDocumentTypes).toHaveBeenCalledTimes(1);
  });

  it("offers the purchase order (Phase 3.15 S2) only to a holder of the purchasing update permission, the server enforcing it on every call", async () => {
    const without = setup({}, PERMS.filter((p) => !p.startsWith("company.purchasing")), ["purchase_order"], []);
    await go("#/commercial/documents");
    expect(await screen.findByTestId("no-types")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "مستند جديد" })).toBeNull();
    expect(without.listCommercialDocumentTypes).toHaveBeenCalledTimes(1);
  });

  it("shows the creation button for the purchase order when the caller holds the purchasing update permission", async () => {
    setup({}, [...PERMS.filter((p) => !p.startsWith("company.purchasing")), "company.purchasing.view", "company.purchasing.update"], ["purchase_order"], []);
    await go("#/commercial/documents");
    expect(await screen.findByRole("button", { name: "مستند جديد" })).toBeInTheDocument();
    expect(screen.queryByTestId("no-types")).toBeNull();
  });

  it("lists number, type, party, branch and status and passes the filters to the server", async () => {
    const client = setup({}, PERMS, ["commercial_test"], [approved({ id: "d1" }), doc({ id: "d2", status: 2 })]);
    await go("#/commercial/documents");
    const row = await screen.findByTestId("doc-d1");
    expect(within(row).getByText("2026-000001")).toBeInTheDocument();
    expect(within(row).getByText("شركة الأمل")).toBeInTheDocument();
    expect(within(row).getByText(/BA — الفرع الأول/)).toBeInTheDocument();
    expect(within(row).getByText("معتمد")).toBeInTheDocument();
    expect(within(screen.getByTestId("doc-d2")).getByText("بانتظار الاعتماد")).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText("الحالة"), "2");
    await waitFor(() => expect(client.listCommercialDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ status: 2, offset: 0, limit: 50 })));
    await userEvent.selectOptions(screen.getByLabelText("الفرع"), "b1");
    await waitFor(() => expect(client.listCommercialDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ branchId: "b1" })));
  });

  it("pages the list with the shared Pagination and server total: next page, filter resets the offset, page size, DataTable region and sort-free headings", async () => {
    const client = setup({ listCommercialDocuments: vi.fn().mockResolvedValue({ documents: [approved({ id: "d1" })], total: 120 }) });
    await go("#/commercial/documents");
    await screen.findByTestId("doc-d1");
    expect(screen.getByRole("group", { name: "قائمة المستندات" })).toBeInTheDocument();
    expect(screen.getByTestId("paging")).toBeInTheDocument();
    expect(client.listCommercialDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ offset: 0, limit: 50 }));
    await userEvent.click(within(screen.getByTestId("paging")).getByRole("button", { name: /2/ }));
    await waitFor(() => expect(client.listCommercialDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ offset: 50, limit: 50 })));
    await userEvent.selectOptions(screen.getByLabelText("الحالة"), "2");
    await waitFor(() => expect(client.listCommercialDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ status: 2, offset: 0 })));
  });

  it("fails closed when the list response has no total (no guessed paging)", async () => {
    setup({ listCommercialDocuments: vi.fn().mockResolvedValue({ documents: [approved({ id: "d1" })] }) });
    await go("#/commercial/documents");
    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.queryByTestId("doc-d1")).toBeNull();
  });

  it("hides the creation button from a user without the create permission (the server still authorizes) and says it is read-only", async () => {
    setup({}, [...ALL_PERMISSIONS, VIEW]);
    await go("#/commercial/documents");
    await screen.findByTestId("doc-d1");
    expect(screen.queryByRole("button", { name: "مستند جديد" })).toBeNull();
    expect(screen.getByTestId("read-only")).toBeInTheDocument();
  });

  it("is absent from the menu and refused as a route for a user with no commercial document permission", async () => {
    setup({}, ALL_PERMISSIONS);
    await screen.findByTestId("company-name");
    expect(screen.queryByRole("button", { name: "المستندات التجارية" })).toBeNull();
    await go("#/commercial/documents");
    expect(await screen.findByTestId("forbidden")).toBeInTheDocument();
  });
});

describe("commercial document editor (drafts)", () => {
  it("creates a draft from the server's type, sends no price, tax or total, and carries one idempotency key", async () => {
    const created = doc({ id: "d9" });
    const create = vi.fn().mockResolvedValue(created);
    const client = setup({ createCommercialDocument: create, getCommercialDocument: vi.fn().mockResolvedValue(created) }, PERMS, ["commercial_test"], []);
    await go("#/commercial/documents");
    await userEvent.click(await screen.findByRole("button", { name: "مستند جديد" }));
    await screen.findByTestId("commercial-editor");
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["السطور"]);       // the header is not a tab (R4-7a); no Physical or Accounting tab and no placeholder
    await userEvent.selectOptions(screen.getByLabelText(/^الفرع/), "b1");
    await userEvent.type(screen.getByLabelText(/^ابحث عن عميل أو مورد/), "امل");
    await userEvent.selectOptions(await screen.findByLabelText("اختر الطرف"), "p1");
    expect(screen.getByTestId("party-change")).toHaveFocus();                                              // review F6: focus lands on the Change button, not on body
    await userEvent.type(screen.getByLabelText(/^العملة/), "jod");
    await userEvent.click(tab("السطور"));
    await userEvent.type(screen.getByLabelText("ابحث عن مادة"), "app");
    await userEvent.selectOptions(await screen.findByLabelText("اختر المادة"), "i1");
    await waitFor(() => expect(screen.getByLabelText("الوحدة")).toHaveValue("u-box"));                  // the sales unit is the default
    await userEvent.type(screen.getByLabelText("الكمية"), "2");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    const body = create.mock.calls[0]![0] as Record<string, unknown>;
    expect(body).toEqual({
      docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "JOD", documentDate: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/), mode: 1, note: null, idempotencyKey: expect.stringMatching(/.{8,}/),
      lines: [{ itemId: "i1", unitId: "u-box", quantity: 2 }],
    });
    expect(JSON.stringify(body)).not.toMatch(/price|tax|total|cost|discount|snapshot/i);
    expect(client.getCommercialDocument).toHaveBeenCalledWith("d9");                                      // the editor switched to the saved draft
  });

  it("validates before sending (party, currency, quantity) and moves to the tab with the first error", async () => {
    const create = vi.fn();
    setup({ createCommercialDocument: create }, PERMS, ["commercial_test"], []);
    await go("#/commercial/documents");
    await userEvent.click(await screen.findByRole("button", { name: "مستند جديد" }));
    await userEvent.click(await screen.findByRole("button", { name: "حفظ" }));
    expect(await screen.findByTestId("form-error")).toHaveTextContent("صحّح");
    expect(create).not.toHaveBeenCalled();
    expect(screen.getAllByText("هذا الحقل مطلوب.").length).toBeGreaterThan(0);
    expect(tab("السطور")).toHaveAttribute("aria-selected", "true");                                       // the header fields are on screen already: no tab change is needed to reach them
    expect(within(screen.getByTestId("error-summary")).getByRole("button", { name: /^الفرع/ })).toBeInTheDocument();
    expect(screen.getByLabelText(/^الفرع/)).toHaveAttribute("aria-invalid", "true");
  });

  it("switching tabs keeps the input and offers submit only after the draft is saved", async () => {
    setup();
    await openDoc();
    await userEvent.click(within(screen.getByTestId("note-disclosure")).getByText("ملاحظة", { selector: "summary" }));
    await userEvent.type(screen.getByLabelText("ملاحظة"), "ملاحظة تجريبية");
    await userEvent.clear(screen.getByLabelText("الكمية")); await userEvent.type(screen.getByLabelText("الكمية"), "7");
    await userEvent.click(tab("السجل"));
    expect(screen.getByLabelText("ملاحظة")).toBeVisible();                                                 // the header stays on screen from every tab
    await userEvent.click(tab("السطور"));
    expect(screen.getByLabelText("ملاحظة")).toHaveValue("ملاحظة تجريبية");
    expect(screen.getByLabelText("الكمية")).toHaveValue("7");                                              // a Lines-panel input survives the tab round trip (the panel stays mounted)
    expect(screen.getByRole("button", { name: "إرسال للاعتماد" })).toBeDisabled();
  });

  it("shows the server's validation refusal on the field and reloads the latest version after a revision conflict", async () => {
    const update = vi.fn().mockRejectedValueOnce(apiError(400, "invalid_request", { fields: [{ field: "partyId", code: "party_role_required" }] })).mockRejectedValueOnce(apiError(412, "revision_conflict"));
    const get = vi.fn().mockResolvedValue(doc());
    setup({ updateCommercialDocument: update, getCommercialDocument: get });
    await openDoc();
    await userEvent.type(screen.getByLabelText("ملاحظة"), "x");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    expect(await screen.findByText("الطرف ليس عميلاً أو مورداً فعّالاً.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    const banner = await screen.findByTestId("form-conflict");
    const calls = get.mock.calls.length;
    await userEvent.click(within(banner).getByRole("button", { name: "تحميل أحدث نسخة" }));
    await waitFor(() => expect(get.mock.calls.length).toBeGreaterThan(calls));
    expect(update).toHaveBeenCalledWith("d1", expect.anything(), 1);
  });
});

describe("commercial document life cycle", () => {
  it("shows the specific rounding_policy_mismatch text when a submit is refused on a line (F-310, D-457)", async () => {
    const submit = vi.fn().mockRejectedValue(apiError(400, "invalid_request", { fields: [{ field: "lines[0]", code: "rounding_policy_mismatch" }] }));
    setup({ submitCommercialDocument: submit });
    await openDoc();
    await userEvent.click(screen.getByRole("button", { name: "إرسال للاعتماد" }));
    await userEvent.click(await screen.findByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(submit).toHaveBeenCalled());
    expect((await screen.findAllByText(catalog.ar["field.rounding_policy_mismatch"]!)).length).toBeGreaterThan(0);
    expect(screen.queryByText(catalog.ar["field.invalid"]!)).toBeNull();
    expect(catalog.en["field.rounding_policy_mismatch"]).toMatch(/money decimals/);
    expect(catalog.ar["field.rounding_policy_mismatch"]).not.toBe(catalog.en["field.rounding_policy_mismatch"]);
  });

  it("submits after a confirmation with the revision as If-Match, and withdraws a submitted document", async () => {
    const submit = vi.fn().mockResolvedValue(doc({ status: 2, revision: 2, submittedBy: "u1" }));
    const client = setup({ submitCommercialDocument: submit, withdrawCommercialDocument: vi.fn().mockResolvedValue(doc()) });
    await openDoc();
    await userEvent.click(screen.getByRole("button", { name: "إرسال للاعتماد" }));
    expect(submit).not.toHaveBeenCalled();                                                                // a confirmation comes first
    await userEvent.click(await screen.findByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(submit).toHaveBeenCalledWith("d1", 1));
    expect(client.getCommercialDocument).toHaveBeenCalledTimes(2);                                        // reloaded after the action
  });

  it("approves a submitted document of someone else with the revision, and refuses the creator or submitter on the screen with the reason", async () => {
    const approve = vi.fn().mockResolvedValue(approved());
    setup({ approveCommercialDocument: approve }, PERMS, ["commercial_test"], [doc({ status: 2 })], doc({ status: 2, revision: 3, submittedBy: "other", createdBy: "someone" }));
    await openDoc();
    await userEvent.click(screen.getByTestId("approve"));
    await waitFor(() => expect(approve).toHaveBeenCalledWith("d1", 3));
  });

  it("disables approve and reject for the LAST EDITOR too (D-066: not the creator, the last editor or the submitter)", async () => {
    setup({}, PERMS, ["commercial_test"], [doc({ status: 2 })], doc({ status: 2, revision: 3, createdBy: "x", lastEditedBy: "u1", submittedBy: "x" }));
    await openDoc();
    expect(screen.getByTestId("approve")).toBeDisabled();
    expect(screen.getByTestId("reject")).toBeDisabled();
    expect(screen.getByTestId("self-approval-note")).toBeInTheDocument();
  });

  it("accepts Arabic-Indic digits in a quantity and refuses a grouping separator (the shared parser)", async () => {
    const update = vi.fn().mockResolvedValue(doc());
    setup({ updateCommercialDocument: update });
    await openDoc();
    await userEvent.click(tab("السطور"));
    await userEvent.clear(screen.getByLabelText("الكمية"));
    await userEvent.type(screen.getByLabelText("الكمية"), "1,500");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(screen.getByLabelText("الكمية")).toHaveAccessibleDescription(/كمية غير صالحة/));   // the message is also listed in the error summary (R4-3), so it is asserted on the field itself
    expect(update).not.toHaveBeenCalled();
    await userEvent.clear(screen.getByLabelText("الكمية"));
    await userEvent.type(screen.getByLabelText("الكمية"), "١٫٥");
    await userEvent.click(screen.getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(update).toHaveBeenCalledTimes(1));
    expect((update.mock.calls[0]![1] as { lines: { quantity: number }[] }).lines[0]!.quantity).toBe(1.5);
  });

  it("disables approve and reject for the user who submitted the document and says why", async () => {
    setup({}, PERMS, ["commercial_test"], [doc({ status: 2 })], doc({ status: 2, revision: 3, submittedBy: "u1" }));
    await openDoc();
    expect(screen.getByTestId("approve")).toBeDisabled();
    expect(screen.getByTestId("reject")).toBeDisabled();
    expect(screen.getByTestId("self-approval-note")).toHaveTextContent("لا يمكن لمن أنشأ المستند");
  });

  it("hides approve from a user without the approve permission (the server still authorizes)", async () => {
    setup({}, PERMS.filter((p) => p !== "company.commercialdocs.approve"), ["commercial_test"], [doc({ status: 2 })], doc({ status: 2, revision: 3, submittedBy: "other" }));
    await openDoc();
    expect(screen.queryByTestId("approve")).toBeNull();
    expect(screen.queryByTestId("reject")).toBeNull();
  });

  it("rejects with a mandatory reason and cancels with a mandatory reason", async () => {
    const reject = vi.fn().mockResolvedValue(doc({ status: 4 }));
    setup({ rejectCommercialDocument: reject }, PERMS, ["commercial_test"], [doc({ status: 2 })], doc({ status: 2, revision: 3, submittedBy: "other" }));
    await openDoc();
    await userEvent.click(screen.getByTestId("reject"));
    await userEvent.click(await screen.findByRole("button", { name: "تأكيد" }));                         // no reason: refused on the client, the dialog stays open with the error inside it
    expect(within(screen.getByRole("dialog")).getByText("السبب مطلوب.")).toBeInTheDocument();
    expect(reject).not.toHaveBeenCalled();
    await userEvent.type(screen.getByLabelText(/^السبب/), "   ");                                        // whitespace only is still no reason and what was typed is kept
    await userEvent.click(screen.getByRole("button", { name: "تأكيد" }));
    expect(screen.getByLabelText(/^السبب/)).toHaveValue("   ");
    expect(within(screen.getByRole("dialog")).getByText("السبب مطلوب.")).toBeInTheDocument();
    await userEvent.clear(screen.getByLabelText(/^السبب/));
    await userEvent.type(screen.getByLabelText(/^السبب/), "السعر غير مقبول");
    await userEvent.click(screen.getByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(reject).toHaveBeenCalledWith("d1", "السعر غير مقبول", 3));
  });

  it("cancels an approved document with a reason and shows the server's refusal when it has links", async () => {
    const cancel = vi.fn().mockRejectedValue(apiError(409, "document_has_links"));
    setup({ cancelCommercialDocument: cancel }, PERMS, ["commercial_test"], [approved()], approved());
    await openDoc();
    await userEvent.click(screen.getByTestId("cancel-document"));
    await userEvent.type(await screen.findByLabelText(/^السبب/), "ألغاه العميل");
    await userEvent.click(screen.getByRole("button", { name: "تأكيد" }));
    await waitFor(() => expect(cancel).toHaveBeenCalledWith("d1", "ألغاه العميل", 5));
    expect(await screen.findByTestId("form-error")).toHaveTextContent("للمستند روابط بمستندات أخرى");
  });

  it("totals and tax follow max(currency minor units, TAX policy scale) (the server rounds them in the tax engine), the line net the pricing policy scale; code is a separate isolate (Q-2a, D-352)", async () => {
    const usdDoc = approved({ currency: "USD", totalNet: 20.12345, totalTax: 3.2, totalGross: 23.2, lines: [{ lineNo: 1, itemId: "i1", unitId: "u-box", quantity: 2, warehouseId: null, lineNet: 20.5, pricingHash: "a".repeat(64) }] });
    const currencies = { currencies: [{ code: "USD", nameEn: "US dollar", minorUnits: 2, isBase: false, enabled: true, revision: 1 }, { code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } };
    setup({
      getCurrencies: vi.fn().mockResolvedValue(currencies),
      getPricingPolicy: vi.fn().mockResolvedValue({ policy: { version: 1, isDefault: false, priceDecimals: 4, moneyDecimals: 4, minMarginPercent: null, marginAction: 1, listPrecedence: 1, discountPrecedence: 1, createdAtUtc: null }, can: { configure: false } }),
      getTaxPolicy: vi.fn().mockResolvedValue({ policy: { configured: true, version: 1, moneyDecimals: 3, mode: 1, level: 1 }, can: { configure: false } }),
    }, PERMS, ["commercial_test"], [usdDoc], usdDoc);
    await go("#/commercial/documents");
    const row = await screen.findByTestId("doc-d1");
    expect(row.querySelector(".num")!.textContent).toBe("23.200 USD");   // list: USD 2 vs tax policy 3
    await userEvent.click(await screen.findByRole("button", { name: "عرض" }));
    await screen.findByTestId("commercial-editor");
    const totals = within(screen.getByTestId("totals"));
    expect(screen.getByTestId("total-gross").textContent).toBe("23.200");   // gross: tax policy 3 (pricing 4 does not govern totals)
    expect(totals.getByText("20.12345")).toBeInTheDocument();   // net: more digits than any precision, all kept
    expect(totals.getByText("3.200")).toBeInTheDocument();     // tax: USD 2 vs tax policy 3
    for (const code of totals.getAllByText("USD")) expect(code.closest("bdi")).toHaveAttribute("dir", "ltr");
    await userEvent.click(tab("السطور"));
    expect(screen.getByTestId("line-net-0").textContent).toBe("20.5000");   // line net: USD 2 vs pricing policy 4
  });

  it("a CONFIGURED currency minor-unit count wins over the ISO table (USD configured 3), with no policy readable", async () => {
    const usd = approved({ currency: "USD" });
    const currencies = { currencies: [{ code: "USD", nameEn: "US dollar", minorUnits: 3, isBase: false, enabled: true, revision: 1 }], baseCurrency: null, baseCurrencySelected: false, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } };
    setup({ getCurrencies: vi.fn().mockResolvedValue(currencies), getPricingPolicy: vi.fn().mockRejectedValue(apiError(403, "forbidden")), getTaxPolicy: vi.fn().mockRejectedValue(apiError(403, "forbidden")) }, PERMS, ["commercial_test"], [usd], usd);
    await openDoc();
    expect(screen.getByTestId("total-gross").textContent).toBe("23.200");   // the ISO table would give 23.20
  });

  it("a policy source failing with an error the central handler consumes (session locked) never leaves the list on Loading", async () => {
    setup({ getPricingPolicy: vi.fn().mockRejectedValue(apiError(423, "session_locked")), getTaxPolicy: vi.fn().mockRejectedValue(new Error("boom")) }, PERMS, ["commercial_test"], [approved()], approved());
    await go("#/commercial/documents");
    expect(await screen.findByTestId("doc-d1")).toBeInTheDocument();
  });

  it("a policy that cannot be read leaves the currency precision alone (no error, no blank screen)", async () => {
    setup({ getPricingPolicy: vi.fn().mockRejectedValue(apiError(403, "forbidden")), getTaxPolicy: vi.fn().mockRejectedValue(apiError(403, "forbidden")) }, PERMS, ["commercial_test"], [approved()], approved());
    await openDoc();
    expect(screen.getByTestId("total-gross").textContent).toBe("23.200");
  });

  it("shows the number, the server-sealed totals and the line net of an approved document, the re-approval note, the history, and no Physical or Accounting tab", async () => {
    setup({}, PERMS, ["commercial_test"], [approved()], approved({ events: [
      { kind: 1, fromStatus: null, toStatus: 1, revision: 1, actorUserId: "someone", reason: null, atUtc: STAMP },
      { kind: 6, fromStatus: 2, toStatus: 3, revision: 5, actorUserId: "approver", reason: null, atUtc: STAMP },
    ] }));
    await openDoc();
    expect(screen.getByTestId("doc-status")).toHaveTextContent("معتمد");
    expect(screen.getByLabelText("الرقم الرسمي")).toHaveValue("2026-000001");
    expect(screen.getByTestId("total-gross").textContent).toBe("23.200");   // JOD (ISO table, 3), policies unreadable: currency only
    expect(screen.getByTestId("reapproval-note")).toBeInTheDocument();
    await userEvent.click(tab("السطور"));
    expect(screen.getByTestId("line-net-0").textContent).toBe("20.000");
    await userEvent.click(tab("السجل"));
    const rows = within(screen.getByTestId("history")).getAllByRole("row");
    expect(rows).toHaveLength(3);
    expect(within(rows[2]!).getByText("اعتُمد")).toBeInTheDocument();
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["السطور", "الروابط", "السجل"]);
  });
});

describe("sealed summary visible from Lines (R4-2)", () => {
  const cur = (code: string, minorUnits: number) => ({ code, nameEn: code, minorUnits, isBase: false, enabled: true, revision: 1 });
  const currencies = { currencies: [cur("USD", 2), cur("JOD", 3), cur("JPY", 0)], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } };
  const policies = () => ({
    getCurrencies: vi.fn().mockResolvedValue(currencies),
    getPricingPolicy: vi.fn().mockResolvedValue({ policy: { version: 1, isDefault: false, priceDecimals: 4, moneyDecimals: 4, minMarginPercent: null, marginAction: 1, listPrecedence: 1, discountPrecedence: 1, createdAtUtc: null }, can: { configure: false } }),
    getTaxPolicy: vi.fn().mockResolvedValue({ policy: { configured: true, version: 1, moneyDecimals: 4, mode: 1, level: 1 }, can: { configure: false } }),
  });
  const line = (net: number) => [{ lineNo: 1, itemId: "i1", unitId: "u-box", quantity: 2, warehouseId: null, lineNet: net, pricingHash: "a".repeat(64) }];
  const negUsd = () => approved({ currency: "USD", totalNet: -1200, totalTax: -232.02, totalGross: -1432.02, lines: line(-1234567.123456) });
  const text = (id: string) => screen.getByTestId(id).textContent;

  for (const [loc, linesTab, histTab, view] of [["ar", "السطور", "السجل", "عرض"], ["en", "Lines", "History", "View"]] as const) {
    it(`shows the sealed net, tax and gross exactly as sealed from Lines, with no write on tab switches (${loc})`, async () => {
      localStorage.setItem("hasm.locale", loc);
      const update = vi.fn();
      const d = negUsd();
      const client = setup({ ...policies(), updateCommercialDocument: update }, PERMS, ["commercial_test"], [d], d);
      await go("#/commercial/documents");
      await userEvent.click(await screen.findByRole("button", { name: view }));
      await screen.findByTestId("commercial-editor");
      const grab = () => [text("total-net"), text("total-tax"), text("total-gross")];
      const before = grab();
      expect(before).toEqual(["−1,200.0000", "−232.0200", "−1,432.0200"]);
      expect(screen.getByTestId("totals")).toHaveTextContent("USD");
      await userEvent.click(tab(linesTab));
      expect(screen.getByRole("tab", { selected: true }).textContent).toMatch(new RegExp(`^${linesTab}`));
      expect(screen.getByTestId("totals")).toBeVisible();                         // summary on Lines: no return trip to the Document tab
      expect(grab()).toEqual(before);
      expect(text("line-net-0")).toBe("−1,234,567.123456");                         // all server digits kept
      for (const id of ["total-net", "total-tax", "total-gross", "line-net-0"]) expect(screen.getByTestId(id).closest("bdi")).toHaveAttribute("dir", "ltr");
      for (const id of ["total-net", "total-tax", "total-gross", "line-net-0"]) expect(screen.getByTestId(id)).toHaveClass("money");   // F3b: the shared no-wrap rule applies (showAmount)
      await userEvent.click(tab(histTab)); await userEvent.click(tab(linesTab)); await userEvent.click(tab(histTab));
      expect(grab()).toEqual(before);
      expect(screen.getByTestId("seal-meta")).toBeVisible();                       // the header (identity and seal metadata) stays on every tab
      expect(screen.getByTestId("seal-meta")).toHaveTextContent("2026-03-01 10:00:00");   // seal metadata lives in the header above the tabs
      expect(within(screen.getByTestId("seal-meta")).queryByTestId("total-gross")).toBeNull();
      expect(update).not.toHaveBeenCalled();
      expect(client.getCommercialDocument).toHaveBeenCalledTimes(1);
    });
  }

  it("applies the company tax scale 4 over each currency's units and keeps the server sign for JOD, USD and JPY, never mixing currencies", async () => {
    for (const [code, net, tax, gross, expected] of [
      ["JOD", 10.5, 1.575, 12.075, ["10.5000", "1.5750", "12.0750"]],
      ["USD", 100, 0.1, 100.1, ["100.0000", "0.1000", "100.1000"]],
      ["JPY", -5000, -500, -5500, ["−5,000.0000", "−500.0000", "−5,500.0000"]],
    ] as const) {
      const d = approved({ currency: code, totalNet: net, totalTax: tax, totalGross: gross });
      setup({ ...policies() }, PERMS, ["commercial_test"], [d], d);
      await openDoc();
      await userEvent.click(tab("السطور"));
      expect([text("total-net"), text("total-tax"), text("total-gross")]).toEqual(expected);
      expect(screen.getByTestId("totals")).toHaveTextContent(code);
      for (const other of ["JOD", "USD", "JPY"].filter((x) => x !== code)) expect(screen.getByTestId("totals")).not.toHaveTextContent(other);
      cleanup();
      window.location.hash = "";
    }
  });

  it("with no policy readable the currency's own minor units govern: JOD 3, USD 2, JPY 0; values and signs are the server's", async () => {
    const denied = () => ({ getCurrencies: vi.fn().mockResolvedValue(currencies), getPricingPolicy: vi.fn().mockRejectedValue(apiError(403, "forbidden")), getTaxPolicy: vi.fn().mockRejectedValue(apiError(403, "forbidden")) });
    for (const [code, net, tax, gross, expected] of [
      ["JOD", 10.5, 1.575, 12.075, ["10.500", "1.575", "12.075"]],
      ["USD", 100, 0.1, 100.1, ["100.00", "0.10", "100.10"]],
      ["JPY", -5000, -500, -5500, ["\u22125,000", "\u2212500", "\u22125,500"]],
    ] as const) {
      const d = approved({ currency: code, totalNet: net, totalTax: tax, totalGross: gross });
      setup(denied(), PERMS, ["commercial_test"], [d], d);
      await openDoc();
      await userEvent.click(tab("السطور"));
      expect([text("total-net"), text("total-tax"), text("total-gross")]).toEqual(expected);
      cleanup();
      window.location.hash = "";
    }
  });

  it("labels the bar as server-sealed totals and keeps the action row sticky and outside the tab panels, so Save is reachable from Lines", async () => {
    const d = negUsd();
    setup({ ...policies() }, PERMS, ["commercial_test"], [d], d);
    await openDoc();
    await userEvent.click(tab("السطور"));
    expect(screen.getByTestId("totals-caption")).toHaveTextContent("المجاميع (من المنظومة)");
    const actions = screen.getByTestId("commercial-actions");
    expect(actions).toHaveClass("jrn-actions");
    expect(screen.getByRole("tabpanel", { hidden: false }).contains(actions)).toBe(false);
    expect(within(actions).getByRole("button", { name: "حفظ" })).toBeInTheDocument();
  });

  it("shows no summary when the server has not sealed the document", async () => {
    setup({ ...policies() }, PERMS, ["commercial_test"], [doc()], doc());
    await openDoc();
    await userEvent.click(tab("السطور"));
    expect(screen.queryByTestId("totals")).toBeNull();
    expect(screen.queryByTestId("seal-meta")).toBeNull();
  });
});

describe("commercial documents in English and the Tauri shell", () => {
  it("works in English (LTR) with the same tabs and keyboard navigation", async () => {
    localStorage.setItem("hasm.locale", "en");
    setup();
    await go("#/commercial/documents");
    await userEvent.click(await screen.findByRole("button", { name: "View" }));
    await screen.findByTestId("commercial-editor");
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual(["Lines", "Links", "History"]);
    expect(document.documentElement.dir).toBe("ltr");
    screen.getByRole("tab", { name: /^Lines/ }).focus();
    await userEvent.keyboard("{ArrowRight}");
    await waitFor(() => expect(screen.getByRole("tab", { name: /^Links/ })).toHaveFocus());
  });

  it("shows the empty production state in English", async () => {
    localStorage.setItem("hasm.locale", "en");
    setup({}, PERMS, [], []);
    await go("#/commercial/documents");
    expect(await screen.findByTestId("no-types")).toHaveTextContent("No document types are activated");
  });

  it("behaves the same inside the Tauri shell", async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    try {
      setup();
      await openDoc();
      await userEvent.click(within(screen.getByTestId("note-disclosure")).getByText("ملاحظة", { selector: "summary" }));
      await userEvent.type(screen.getByLabelText("ملاحظة"), "T");
      await userEvent.clear(screen.getByLabelText("الكمية")); await userEvent.type(screen.getByLabelText("الكمية"), "9");
      await userEvent.click(tab("السجل"));
      await userEvent.click(tab("السطور"));
      expect(screen.getByLabelText("ملاحظة")).toHaveValue("T");
      expect(screen.getByLabelText("الكمية")).toHaveValue("9");
    } finally { delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__; }
  });
});

const submittedDoc = (over: Partial<CommercialDocument> = {}) => doc({ status: 2, revision: 3, submittedBy: "other", createdBy: "someone", lastEditedBy: "someone", ...over });
const stage = (n: number, required: number, approved: number, roleId: string | null = null) => ({ stage: n, required, approved, roleId });
const decision = (id: number, approver: string, st: number) => ({ id, revision: 3, approver, stage: st, decidedAtUtc: "2026-03-02T09:30:00Z" });
const openSubmitted = async (approvals: unknown, over: Record<string, unknown> = {}, current: CommercialDocument = submittedDoc()) => {
  const client = setup({ getCommercialApprovals: vi.fn().mockResolvedValue(approvals), ...over }, PERMS, ["commercial_test"], [current], current);
  await openDoc();
  return client;
};

describe("approval stage progress on the commercial-document screen (S5a)", () => {
  it("shows the stages in order with the current stage, and who decided when, in the History tab", async () => {
    await openSubmitted({ plan: [stage(1, 1, 1), stage(2, 2, 1), stage(3, 1, 0)], decisions: [decision(1, "approver1-xxxx", 1), decision(2, "u1", 2)] });
    await userEvent.click(tab("السجل"));
    const plan = within(screen.getByTestId("approval-plan"));
    expect(within(screen.getByTestId("stage-1")).getByText("مكتملة")).toBeInTheDocument();
    expect(within(screen.getByTestId("stage-2")).getByText("الحالية")).toBeInTheDocument();
    expect(screen.getByTestId("stage-2")).toHaveAttribute("aria-current", "step");
    expect(within(screen.getByTestId("stage-3")).getByText("بانتظار")).toBeInTheDocument();
    expect(within(screen.getByTestId("stage-2")).getByText("1 / 2")).toBeInTheDocument();
    expect(plan.getAllByRole("row")).toHaveLength(4);
    const decisions = within(screen.getByTestId("approval-decisions")).getAllByRole("row");
    expect(decisions).toHaveLength(3);
    expect(within(decisions[1]!).getByText("approver")).toBeInTheDocument();                              // the first 8 characters of the approver id
    expect(within(decisions[1]!).getByText("2026-03-02 09:30:00")).toBeInTheDocument();
    expect(within(decisions[2]!).getByText("أنت")).toBeInTheDocument();                                   // the signed-in user is named "you"
  });

  it("says that no policy matches when the plan is empty and keeps Approve for an independent approver", async () => {
    await openSubmitted({ plan: [], decisions: [] });
    await userEvent.click(tab("السجل"));
    expect(screen.getByTestId("approval-no-plan")).toHaveTextContent("لا توجد سياسة اعتماد مطابقة");
    expect(screen.getByTestId("approve")).toBeEnabled();
  });

  it("offers Approve for the open stage to an eligible user", async () => {
    await openSubmitted({ plan: [stage(1, 1, 1), stage(2, 1, 0, "r")], decisions: [decision(1, "approver1", 1)] });       // the stage role "r" is the one the test user holds
    expect(screen.getByTestId("approve")).toBeEnabled();
    expect(screen.queryByTestId("approve-not-eligible")).toBeNull();
  });

  it("hides Approve, with the reason, from a user who already decided on this revision", async () => {
    await openSubmitted({ plan: [stage(1, 2, 1)], decisions: [decision(1, "u1", 1)] });
    expect(screen.queryByTestId("approve")).toBeNull();
    expect(screen.getByTestId("approve-not-eligible")).toHaveTextContent("سجّلت قرارك على هذه النسخة");
  });

  it("hides Approve AND Reject, with the reason, from a user who does not hold the role of the open stage (the server refuses both)", async () => {
    await openSubmitted({ plan: [stage(1, 1, 0, "some-other-role")], decisions: [] });
    expect(screen.queryByTestId("approve")).toBeNull();
    expect(screen.queryByTestId("reject")).toBeNull();                                                       // Reject mirrors the server rule: a role-bound stage is rejected only by a holder of its role for the document's branch
    expect(screen.getByTestId("approve-not-eligible")).toHaveTextContent("المرحلة الحالية تتطلب دوراً لا تملكه");
  });

  it("hides Approve when every stage of the plan is complete, and keeps Reject", async () => {
    await openSubmitted({ plan: [stage(1, 1, 1)], decisions: [decision(1, "approver1", 1)] });
    expect(screen.queryByTestId("approve")).toBeNull();
    expect(screen.getByTestId("reject")).toBeEnabled();
    expect(screen.getByTestId("approve-not-eligible")).toHaveTextContent("اكتملت كل مراحل الاعتماد");
  });

  it("does not count a stage role held through a grant for ANOTHER branch, like the server: neither Approve nor Reject is offered", async () => {
    const grants = [
      { roleId: "viewer", scope: "company", scopeId: null, permissions: PERMS },                              // approve on the document's branch (company-wide)
      { roleId: "r", scope: "branch", scopeId: "other-branch", permissions: [] },                             // the stage role, held through ANOTHER branch's grant
    ];
    await openSubmitted({ plan: [stage(1, 1, 0, "r")], decisions: [] }, { accessMe: vi.fn().mockResolvedValue({ companyId: "c1", grants }) });
    expect(screen.queryByTestId("approve")).toBeNull();
    expect(screen.queryByTestId("reject")).toBeNull();
    expect(screen.getByTestId("approve-not-eligible")).toHaveTextContent("المرحلة الحالية تتطلب دوراً لا تملكه");
  });

  it.each([["company", null], ["branch", "b1"]])("offers Approve and Reject to a holder of the stage role through a %s grant covering the document's branch", async (scope, scopeId) => {
    const grants = [{ roleId: "viewer", scope: "company", scopeId: null, permissions: PERMS }, { roleId: "r", scope, scopeId, permissions: [] }];
    await openSubmitted({ plan: [stage(1, 1, 0, "r")], decisions: [] }, { accessMe: vi.fn().mockResolvedValue({ companyId: "c1", grants }) });
    expect(screen.getByTestId("approve")).toBeEnabled();
    expect(screen.getByTestId("reject")).toBeEnabled();
    expect(screen.queryByTestId("approve-not-eligible")).toBeNull();
  });

  it("keeps Reject for a stage without a role, and shows the server's generic 403 when a rejection is refused (the API never names the stage role)", async () => {
    const reject = vi.fn().mockRejectedValue(apiError(403, "forbidden"));                                    // what the real server answers for rejecter_role_required and for every other authorization refusal
    await openSubmitted({ plan: [stage(1, 1, 0)], decisions: [] }, { rejectCommercialDocument: reject });
    await userEvent.click(screen.getByTestId("reject"));
    await userEvent.type(screen.getByLabelText(/^السبب/), "no");
    await userEvent.click(screen.getByRole("button", { name: "تأكيد" }));
    expect(await screen.findByText("ليست لديك صلاحية لهذا الإجراء.")).toBeInTheDocument();
    expect(screen.getByTestId("reject")).toBeInTheDocument();                                                // the document is unchanged: still submitted, the action still offered
  });

  describe("Approve and Reject follow the approve permission for the DOCUMENT'S branch, like the server (C4 of PR #137)", () => {
    const NO_APPROVE = PERMS.filter((p) => p !== "company.commercialdocs.approve");
    const withGrants = (grants: unknown[]) => ({ accessMe: vi.fn().mockResolvedValue({ companyId: "c1", grants }) });
    const open = (grants: unknown[]) => openSubmitted({ plan: [], decisions: [] }, withGrants(grants));      // the document is in branch "b1"

    it("a grant of approve for ANOTHER branch hides Approve and Reject (and their notes): the server would refuse both", async () => {
      await open([
        { roleId: "viewer", scope: "company", scopeId: null, permissions: NO_APPROVE },
        { roleId: "approver", scope: "branch", scopeId: "other-branch", permissions: ["company.commercialdocs.approve"] },
      ]);
      expect(screen.queryByTestId("approve")).toBeNull();
      expect(screen.queryByTestId("reject")).toBeNull();
      expect(screen.queryByTestId("approve-not-eligible")).toBeNull();
      expect(screen.queryByTestId("self-approval-note")).toBeNull();
    });

    it("a grant of approve for the document's own branch shows both, enabled", async () => {
      await open([
        { roleId: "viewer", scope: "company", scopeId: null, permissions: NO_APPROVE },
        { roleId: "approver", scope: "branch", scopeId: "b1", permissions: ["company.commercialdocs.approve"] },
      ]);
      expect(screen.getByTestId("approve")).toBeEnabled();
      expect(screen.getByTestId("reject")).toBeEnabled();
    });

    it("a company-wide grant covers every branch (the document's branch included)", async () => {
      await open([{ roleId: "viewer", scope: "company", scopeId: null, permissions: PERMS }]);
      expect(screen.getByTestId("approve")).toBeEnabled();
      expect(screen.getByTestId("reject")).toBeEnabled();
    });

    it("another branch's approve grant does not turn into approval through a different permission, and a branch grant of something else gives nothing", async () => {
      await open([
        { roleId: "viewer", scope: "company", scopeId: null, permissions: NO_APPROVE },
        { roleId: "other", scope: "branch", scopeId: "b1", permissions: ["company.commercialdocs.submit"] },    // this branch, but not the approve permission
      ]);
      expect(screen.queryByTestId("approve")).toBeNull();
      expect(screen.queryByTestId("reject")).toBeNull();
    });

    it("user A with a branch approve grant signs out and user B, with only a view grant, signs in: B sees no Approve or Reject", async () => {
      const gA = [
        { roleId: "viewer", scope: "company", scopeId: null, permissions: NO_APPROVE },
        { roleId: "approver", scope: "branch", scopeId: "b1", permissions: ["company.commercialdocs.approve"] },
      ];
      const gB = [{ roleId: "viewer", scope: "company", scopeId: null, permissions: NO_APPROVE }];            // the same company-wide view/edit rights, but no approve anywhere
      const accessMe = vi.fn().mockResolvedValueOnce({ companyId: "c1", grants: gA }).mockResolvedValue({ companyId: "c1", grants: gB });
      await openSubmitted({ plan: [], decisions: [] }, { accessMe, login: vi.fn().mockResolvedValue({ user: { id: "u2", login: "b", displayName: "B", isIdentityAdministrator: false } }) });
      expect(screen.getByTestId("approve")).toBeEnabled();                                                     // user A may decide on branch b1
      await chooseAccountItem("nav-logout");
      await userEvent.type(await screen.findByLabelText(/اسم المستخدم/), "b");
      await userEvent.type(screen.getByLabelText(/كلمة المرور/), "pw");
      await userEvent.click(screen.getByRole("button", { name: "دخول" }));
      await openDoc();                                                                                        // user B opens the same submitted document
      expect(screen.queryByTestId("approve")).toBeNull();
      expect(screen.queryByTestId("reject")).toBeNull();
      expect(accessMe).toHaveBeenCalledTimes(2);                                                              // B's own grants were read, A's were not reused
    });
  });

  it("says a decision was recorded when the document stays submitted, reloads the progress, and says approved when it completes", async () => {
    const approve = vi.fn().mockResolvedValueOnce(submittedDoc()).mockResolvedValueOnce(approved());
    const progress = vi.fn().mockResolvedValueOnce({ plan: [stage(1, 1, 0), stage(2, 1, 0)], decisions: [] }).mockResolvedValueOnce({ plan: [stage(1, 1, 1), stage(2, 1, 0)], decisions: [decision(1, "u1", 1)] });
    await openSubmitted({}, { approveCommercialDocument: approve, getCommercialApprovals: progress });
    await userEvent.click(screen.getByTestId("approve"));
    expect(await screen.findByTestId("action-notice")).toHaveTextContent("تم تسجيل قرارك");
    await waitFor(() => expect(progress).toHaveBeenCalledTimes(2));                                          // the progress was reloaded after the decision
  });

  it("translates the refusal codes of the stages: forbidden (the server never sends a role-specific code over HTTP), already decided, stage complete", async () => {
    const approve = vi.fn().mockRejectedValueOnce(apiError(403, "forbidden")).mockRejectedValueOnce(apiError(409, "already_decided")).mockRejectedValueOnce(apiError(409, "approval_stage_complete"));
    await openSubmitted({ plan: [stage(1, 2, 0)], decisions: [] }, { approveCommercialDocument: approve });
    for (const text of ["ليست لديك صلاحية لهذا الإجراء.", "سجّلت قرارك على هذه النسخة من قبل.", "اكتملت هذه المرحلة؛ حدّث الصفحة."]) {
      await userEvent.click(screen.getByTestId("approve"));
      expect(await within(screen.getByTestId("form-error")).findByText(text)).toBeInTheDocument();
    }
  });

  it("works in English (LTR)", async () => {
    localStorage.setItem("hasm.locale", "en");
    const current = submittedDoc();
    setup({ getCommercialApprovals: vi.fn().mockResolvedValue({ plan: [stage(1, 1, 0)], decisions: [] }) }, PERMS, ["commercial_test"], [current], current);
    await go("#/commercial/documents");
    await userEvent.click(await screen.findByRole("button", { name: "View" }));
    await userEvent.click(await screen.findByRole("tab", { name: /^History/ }));
    expect(within(await screen.findByTestId("stage-1")).getByText("Current")).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Approval progress" })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("ltr");
  });
});

const link = (over: Record<string, unknown> = {}) => ({ id: "l1", fromDocumentId: "src", fromLineNo: 1, toDocumentId: "d1", toLineNo: 1, kind: 1, quantity: 4, createdBy: "u1", createdAtUtc: STAMP, replayed: false, ...over });
const qty = (over: Record<string, unknown> = {}) => ({ lineNo: 1, ordered: 10, fulfilled: 4, invoiced: 0, returned: 0, remainingToFulfil: 6, remainingToInvoice: 10, remainingToReturn: 10, ...over });
const source = approved({ id: "src", officialNumber: "2026-000002", lines: [{ lineNo: 1, itemId: "i1", unitId: "u-box", quantity: 10, warehouseId: null, lineNet: 100, pricingHash: "b".repeat(64) }, { lineNo: 2, itemId: "i1", unitId: "u-box", quantity: 3, warehouseId: null, lineNet: 30, pricingHash: "c".repeat(64) }] });
/** What the server does: every filter before paging, newest first (the array is ordered newest first), the exact total. */
const serverSearch = (all: CommercialDocument[]) => vi.fn().mockImplementation((q: { status?: number; branchId?: string; partyId?: string; currency?: string; docType?: string; search?: string; offset?: number; limit?: number }) => {
  const m = all.filter((d) => (q.status === undefined || d.status === q.status) && (!q.branchId || d.branchId === q.branchId) && (!q.partyId || d.partyId === q.partyId) && (!q.currency || d.currency === q.currency)
    && (!q.docType || d.docType === q.docType) && (!q.search || (d.officialNumber ?? "").toLowerCase().includes(q.search.toLowerCase())));
  const off = q.offset ?? 0;
  return Promise.resolve({ documents: m.slice(off, off + (q.limit ?? 50)), total: m.length });
});
const openLinks = async (over: Record<string, unknown> = {}, perms = PERMS, current: CommercialDocument = approved()) => {
  const client = setup({
    getCommercialDocument: vi.fn().mockImplementation((id: string) => Promise.resolve(id === "src" ? source : current)),
    searchCommercialDocuments: serverSearch([current, source, approved({ id: "other-party", partyId: "p2", officialNumber: "2026-000003" }), approved({ id: "other-ccy", currency: "USD", officialNumber: "2026-000004" })]),
    ...over,
  }, perms, ["commercial_test"], [current], current);
  await go("#/commercial/documents");
  await userEvent.click(within(await screen.findByTestId("doc-d1")).getByRole("button", { name: "عرض" }));
  await screen.findByTestId("commercial-editor");
  await userEvent.click(tab("الروابط"));
  return client;
};

describe("commercial document links (S2 API on the screen)", () => {
  it("shows the derived line quantities and the links in both directions of an approved document", async () => {
    await openLinks({
      listDocumentLinks: vi.fn().mockResolvedValue([link(), link({ id: "l2", fromDocumentId: "d1", toDocumentId: "next", fromLineNo: 1, toLineNo: 2, kind: 2, quantity: 1 })]),
      getLineQuantities: vi.fn().mockResolvedValue([qty()]),
    });
    const row = await screen.findByTestId("qty-1");
    expect(within(row).getAllByRole("cell").map((c) => c.textContent)).toEqual(["1", "10", "4", "0", "0", "6"]);
    expect(within(screen.getByTestId("link-l1")).getByText("إلى هذا المستند")).toBeInTheDocument();
    expect(within(screen.getByTestId("link-l1")).getByText("ينفّذ")).toBeInTheDocument();
    expect(within(screen.getByTestId("link-l2")).getByText("من هذا المستند")).toBeInTheDocument();
    expect(within(screen.getByTestId("link-l2")).getByText("يفوتر")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /حذف|إزالة/ })).toBeNull();                              // append-only: no remove button
  });

  it("explains the empty state (no type pair is activated in production) and a draft document is not linkable and asks the server for nothing", async () => {
    const client = await openLinks();
    expect(await screen.findByTestId("links-empty")).toHaveTextContent("لا توجد روابط لهذا المستند.");
    expect(screen.getByTestId("links-empty")).toHaveTextContent("لا يوجد في الإنتاج أي زوج أنواع مفعّل");
    document.body.innerHTML = "";
    window.location.hash = "";
    const draftClient = setup({}, PERMS, ["commercial_test"], [doc()], doc());
    await openDoc();
    await userEvent.click(tab("الروابط"));
    expect(screen.getByTestId("links-not-approved")).toHaveTextContent("لا يُربط إلا المستند المعتمد");
    expect(draftClient.listDocumentLinks).not.toHaveBeenCalled();
    expect(draftClient.getLineQuantities).not.toHaveBeenCalled();
    expect(screen.queryByTestId("create-link")).toBeNull();
    expect(client.listDocumentLinks).toHaveBeenCalledWith("d1");
  });

  it("creates a link with this document as the target, offers only valid sources, sends no creator or total, and starts a new idempotency key after a success", async () => {
    const create = vi.fn().mockResolvedValue(link());
    const client = await openLinks({ createDocumentLink: create });
    expect(within(await screen.findByLabelText(/^نوع الرابط/)).getAllByRole("option").map((o) => o.textContent)).toEqual(["— اختر —", "ينفّذ", "يفوتر", "يُرجع", "يعدّل"]);   // only the kinds of the registered pairs
    await userEvent.selectOptions(screen.getByLabelText(/^نوع الرابط/), "2");
    const sources = within(await screen.findByLabelText("المستند المصدر")).getAllByRole("option").map((o) => o.textContent);
    expect(sources.join("|")).toContain("2026-000002");
    expect(sources.join("|")).not.toContain("2026-000003");                                              // another party
    expect(sources.join("|")).not.toContain("2026-000004");                                              // another currency
    expect(sources.join("|")).not.toContain("2026-000001");                                              // the document itself
    await userEvent.selectOptions(screen.getByLabelText("المستند المصدر"), "src");
    await userEvent.selectOptions(await screen.findByLabelText(/^سطر المصدر/), "1");
    await userEvent.selectOptions(screen.getByLabelText(/^سطر هذا المستند/), "1");
    await userEvent.type(within(screen.getByTestId("links-panel")).getByLabelText(/^الكمية/), "٣");
    await userEvent.click(screen.getByTestId("create-link"));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    const first = create.mock.calls[0]![0] as Record<string, unknown>;
    expect(first).toEqual({ fromDocumentId: "src", fromLineNo: 1, toDocumentId: "d1", toLineNo: 1, kind: 2, quantity: 3, idempotencyKey: expect.stringMatching(/.{8,}/) });
    expect(JSON.stringify(first)).not.toMatch(/createdBy|price|total|tax/i);
    expect(await screen.findByTestId("link-created")).toHaveTextContent("تم إنشاء الرابط.");
    expect(client.listDocumentLinks).toHaveBeenCalledTimes(2);                                            // reloaded after the success
    await userEvent.type(within(screen.getByTestId("links-panel")).getByLabelText(/^الكمية/), "1");
    await userEvent.click(screen.getByTestId("create-link"));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect((create.mock.calls[1]![0] as { idempotencyKey: string }).idempotencyKey).not.toBe(first.idempotencyKey);
  });

  it("keeps the same idempotency key when the same attempt is retried after a failure, and refuses a bad quantity before sending", async () => {
    const create = vi.fn().mockRejectedValueOnce(apiError(409, "over_fulfilment")).mockResolvedValueOnce(link());
    await openLinks({ createDocumentLink: create });
    await userEvent.selectOptions(await screen.findByLabelText(/^نوع الرابط/), "1");
    await userEvent.selectOptions(await screen.findByLabelText("المستند المصدر"), "src");
    await userEvent.selectOptions(await screen.findByLabelText(/^سطر المصدر/), "1");
    await userEvent.selectOptions(screen.getByLabelText(/^سطر هذا المستند/), "1");
    await userEvent.type(within(screen.getByTestId("links-panel")).getByLabelText(/^الكمية/), "1,500");
    await userEvent.click(screen.getByTestId("create-link"));
    expect(await screen.findByText(/كمية غير صالحة/)).toBeInTheDocument();
    expect(create).not.toHaveBeenCalled();
    await userEvent.clear(within(screen.getByTestId("links-panel")).getByLabelText(/^الكمية/));
    await userEvent.type(within(screen.getByTestId("links-panel")).getByLabelText(/^الكمية/), "20");
    await userEvent.click(screen.getByTestId("create-link"));
    expect(await screen.findByTestId("link-error")).toHaveTextContent("تتجاوز الكمية المتبقية في أحد السطرين.");
    await userEvent.click(screen.getByTestId("create-link"));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect((create.mock.calls[1]![0] as { idempotencyKey: string }).idempotencyKey).toBe((create.mock.calls[0]![0] as { idempotencyKey: string }).idempotencyKey);
  });

  it("translates every refusal code of the server, on the field when it names one", async () => {
    const create = vi.fn()
      .mockRejectedValueOnce(apiError(400, "invalid_request", { fields: [{ field: "kind", code: "link_not_allowed" }] }))
      .mockRejectedValueOnce(apiError(409, "party_mismatch")).mockRejectedValueOnce(apiError(409, "link_exists")).mockRejectedValueOnce(apiError(409, "document_not_approved"));
    await openLinks({ createDocumentLink: create });
    await userEvent.selectOptions(await screen.findByLabelText(/^نوع الرابط/), "1");
    await userEvent.selectOptions(await screen.findByLabelText("المستند المصدر"), "src");
    await userEvent.selectOptions(await screen.findByLabelText(/^سطر المصدر/), "1");
    await userEvent.selectOptions(screen.getByLabelText(/^سطر هذا المستند/), "1");
    await userEvent.type(within(screen.getByTestId("links-panel")).getByLabelText(/^الكمية/), "1");
    await userEvent.click(screen.getByTestId("create-link"));
    expect(await screen.findByText("لا يُسمح بالربط بين هذين النوعين بهذا النوع من الروابط.")).toBeInTheDocument();
    for (const text of ["المستندان لطرفين مختلفين.", "يوجد رابط من هذا النوع بين هذين السطرين.", "لا يُربط إلا بمستندات معتمدة."]) {
      await userEvent.click(screen.getByTestId("create-link"));
      expect(await within(screen.getByTestId("link-error")).findByText(text)).toBeInTheDocument();
    }
  });

  it("offers no link form to a user without the update permission (reading is still allowed)", async () => {
    await openLinks({ listDocumentLinks: vi.fn().mockResolvedValue([link()]) }, PERMS.filter((p) => p !== "company.commercialdocs.update"));
    expect(await screen.findByTestId("link-l1")).toBeInTheDocument();
    expect(screen.queryByTestId("create-link")).toBeNull();
  });

  it("hides the link form and shows the informative empty state when no registered pair has this document's type as its target (production registers none)", async () => {
    for (const pairs of [[], [{ source: "commercial_test", target: "another_type", kind: 1 }]]) {
      const client = await openLinks({ listCommercialLinkPairs: vi.fn().mockResolvedValue(pairs) });
      expect(await screen.findByTestId("no-link-pairs")).toHaveTextContent("لا يُعرض نموذج الربط");
      expect(screen.queryByTestId("create-link")).toBeNull();
      expect(client.listCommercialLinkPairs).toHaveBeenCalled();
      document.body.innerHTML = "";
      window.location.hash = "";
    }
  });

  it("offers only the sources whose type is registered for the chosen kind", async () => {
    await openLinks({
      listCommercialLinkPairs: vi.fn().mockResolvedValue([{ source: "commercial_test", target: "commercial_test", kind: 1 }, { source: "special_source", target: "commercial_test", kind: 3 }]),
      searchCommercialDocuments: serverSearch([approved(), source, approved({ id: "sp", docType: "special_source", officialNumber: "2026-000009" })]),
    });
    const kindSelect = await screen.findByLabelText(/^نوع الرابط/);
    expect(within(kindSelect).getAllByRole("option").map((o) => o.textContent)).toEqual(["— اختر —", "ينفّذ", "يُرجع"]);
    await userEvent.selectOptions(kindSelect, "1");
    expect(within(screen.getByLabelText("المستند المصدر")).getAllByRole("option").map((o) => o.textContent).join("|")).toContain("2026-000002");
    expect(within(screen.getByLabelText("المستند المصدر")).getAllByRole("option").map((o) => o.textContent).join("|")).not.toContain("2026-000009");
    await userEvent.selectOptions(kindSelect, "3");
    const options = within(screen.getByLabelText("المستند المصدر")).getAllByRole("option").map((o) => o.textContent).join("|");
    expect(options).toContain("2026-000009");
    expect(options).not.toContain("2026-000002");
  });

  it("rotates the idempotency key when any field changes, and on a reuse refusal rotates it again and reloads the links", async () => {
    const create = vi.fn().mockRejectedValueOnce(apiError(409, "over_fulfilment")).mockRejectedValueOnce(apiError(409, "over_fulfilment")).mockRejectedValueOnce(apiError(409, "idempotency_key_reused")).mockResolvedValueOnce(link());
    const client = await openLinks({ createDocumentLink: create });
    const panel = () => within(screen.getByTestId("links-panel"));
    const keyOf = (n: number) => (create.mock.calls[n]![0] as { idempotencyKey: string }).idempotencyKey;
    await userEvent.selectOptions(await screen.findByLabelText(/^نوع الرابط/), "1");
    await userEvent.selectOptions(await screen.findByLabelText("المستند المصدر"), "src");
    await userEvent.selectOptions(await screen.findByLabelText(/^سطر المصدر/), "1");
    await userEvent.selectOptions(screen.getByLabelText(/^سطر هذا المستند/), "1");
    await userEvent.type(panel().getByLabelText(/^الكمية/), "20");
    await userEvent.click(screen.getByTestId("create-link"));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    await userEvent.click(screen.getByTestId("create-link"));                                         // the same payload again: the same key
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect(keyOf(1)).toBe(keyOf(0));
    await userEvent.clear(panel().getByLabelText(/^الكمية/));
    await userEvent.type(panel().getByLabelText(/^الكمية/), "21");                                    // another payload: another key
    await userEvent.click(screen.getByTestId("create-link"));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(3));
    expect(keyOf(2)).not.toBe(keyOf(0));
    expect(await within(screen.getByTestId("link-error")).findByText("مفتاح الإرسال مستعمل لرابط آخر.")).toBeInTheDocument();
    await waitFor(() => expect(client.listDocumentLinks).toHaveBeenCalledTimes(2));                  // the reuse refusal reloaded the links
    await userEvent.click(screen.getByTestId("create-link"));                                         // the key was rotated after the refusal
    await waitFor(() => expect(create).toHaveBeenCalledTimes(4));
    expect(keyOf(3)).not.toBe(keyOf(2));
  });

  it("reaches older approved sources: every filter is sent to the server, the page and total are exact, and an old source beyond the first page is found by its number", async () => {
    const recent = Array.from({ length: 120 }, (_, i) => approved({ id: `r${i}`, officialNumber: `2025-${String(1000 + i)}`, createdAtUtc: `2025-06-${String(28 - Math.floor(i / 10)).padStart(2, "0")}T10:00:00Z` }));
    const old = approved({ id: "src", officialNumber: "2024-000777", createdAtUtc: "2024-01-01T10:00:00Z" });
    const search = serverSearch([approved(), ...recent, old, approved({ id: "other-party", partyId: "p2", officialNumber: "2025-9999" }), approved({ id: "other-ccy", currency: "USD", officialNumber: "2025-9998" })]);
    await openLinks({ searchCommercialDocuments: search, getCommercialDocument: vi.fn().mockImplementation((id: string) => Promise.resolve(id === "src" ? source : approved())) });
    await userEvent.selectOptions(await screen.findByLabelText(/^نوع الرابط/), "1");
    const select = screen.getByLabelText("المستند المصدر");
    await waitFor(() => expect(within(select).getAllByRole("option").length).toBe(50));                  // one bounded page (50 from the server, this document itself removed) plus the empty choice: the old source is NOT among the newest
    expect(within(select).getAllByRole("option").map((o) => o.textContent).join("|")).not.toContain("2024-000777");
    await waitFor(() => expect(within(screen.getByTestId("cl-source-picker")).getByRole("status")).toHaveTextContent(/49.*121/));   // the exact total: the 120 recent ones and the old one; this document itself is never its own source
    expect(search).toHaveBeenCalledWith({ status: 3, branchId: "b1", partyId: "p1", currency: "JOD", docType: "commercial_test", search: undefined, limit: 50 });
    await userEvent.type(screen.getByLabelText(/المستند المصدر — /), "777");
    await waitFor(() => expect(within(select).getAllByRole("option").map((o) => o.textContent).join("|")).toContain("2024-000777"));   // reached by its number
    expect(search).toHaveBeenLastCalledWith(expect.objectContaining({ search: "777", partyId: "p1", currency: "JOD", status: 3, branchId: "b1" }));
    expect(within(select).getAllByRole("option").map((o) => o.textContent).join("|")).not.toContain("2025-9999");                           // another party is never offered
    await userEvent.selectOptions(select, "src");
    expect(await screen.findByLabelText(/^سطر المصدر/)).toBeEnabled();
  });

  it("works in English (LTR)", async () => {
    localStorage.setItem("hasm.locale", "en");
    setup({ listDocumentLinks: vi.fn().mockResolvedValue([link()]), getLineQuantities: vi.fn().mockResolvedValue([qty()]) }, PERMS, ["commercial_test"], [approved()], approved());
    await go("#/commercial/documents");
    await userEvent.click(await screen.findByRole("button", { name: "View" }));
    await userEvent.click(await screen.findByRole("tab", { name: /^Links/ }));
    expect(await screen.findByTestId("line-quantities")).toBeInTheDocument();
    expect(within(screen.getByTestId("link-l1")).getByText("Into this document")).toBeInTheDocument();
    expect(await screen.findByRole("heading", { name: "Link to another document" })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("ltr");
  });
});

const CLOSE = "company.commercialdocs.close";
const CLOSER = [...PERMS, CLOSE];
const shortClose = (over: Record<string, unknown> = {}) => ({ operationId: "op1", documentId: "d1", reason: "أوقف المورّد الصنف", createdBy: "closer-user-id", createdAtUtc: "2026-03-05T08:15:00Z", lines: [{ lineNo: 1, quantity: 2 }], replayed: false, ...over });
/** A partially fulfilled line: 10 ordered, 4 fulfilled, 6 still open (the server derives every figure). */
const openQty = (over: Record<string, unknown> = {}) => qty({ shortClosed: 0, open: 6, ...over });

describe("short close of a commercial document (D-201) on the shared screen", () => {
  it("shows what was closed short and what is open per line and the operations with their reasons, and offers no action without the close permission", async () => {
    const client = await openLinks({ getLineQuantities: vi.fn().mockResolvedValue([openQty({ shortClosed: 2, open: 4, remainingToFulfil: 4 })]), listShortCloses: vi.fn().mockResolvedValue([shortClose()]) });
    const panel = await screen.findByTestId("short-close-panel");
    expect(within(await within(panel).findByTestId("open-1")).getAllByRole("cell").map((c) => c.textContent)).toEqual(["1", "2", "4"]);
    const row = await within(panel).findByTestId("short-close-op1");
    expect(within(row).getByText("أوقف المورّد الصنف")).toBeInTheDocument();
    expect(within(row).getByText("2026-03-05 08:15:00")).toBeInTheDocument();
    expect(within(row).getByText("#1: 2")).toBeInTheDocument();
    expect(screen.queryByTestId("short-close")).toBeNull();                                               // the permission is separate: update, approve and cancel do not imply it
    expect(client.listShortCloseTypes).not.toHaveBeenCalled();
    expect(within(panel).queryByRole("button")).toBeNull();                                               // append-only: no edit, no remove
    expect(client.listShortCloses).toHaveBeenCalledWith("d1");
  });

  it("closes the remaining quantity with a mandatory reason, the revision as If-Match and one idempotency key, and sends no creator or quantity", async () => {
    const close = vi.fn().mockResolvedValue(shortClose({ lines: [{ lineNo: 1, quantity: 6 }] }));
    const quantities = vi.fn().mockResolvedValueOnce([openQty()]).mockResolvedValue([openQty({ shortClosed: 6, open: 0, remainingToFulfil: 0 })]);
    const closes = vi.fn().mockResolvedValueOnce([]).mockResolvedValue([shortClose({ lines: [{ lineNo: 1, quantity: 6 }] })]);
    const client = await openLinks({ shortCloseDocument: close, getLineQuantities: quantities, listShortCloses: closes }, CLOSER);
    expect(await screen.findByTestId("short-closes-empty")).toHaveTextContent("لم تُقفَل أي كمية من هذا المستند.");
    await userEvent.click(await screen.findByTestId("short-close"));
    const dialog = screen.getByRole("dialog");
    expect(within(dialog).getByText(/لن يمكن تنفيذها أو فوترتها/)).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "تأكيد" }));
    expect(await within(dialog).findByText("السبب مطلوب.")).toBeInTheDocument();                           // refused before anything is sent
    expect(close).not.toHaveBeenCalled();
    await userEvent.type(within(dialog).getByLabelText(/^السبب/), "  ألغى العميل الباقي  ");
    await userEvent.click(within(dialog).getByRole("button", { name: "تأكيد" }));
    expect(await screen.findByTestId("short-close-done")).toHaveTextContent("أُقفلت الكمية المتبقية.");
    expect(close).toHaveBeenCalledTimes(1);
    const [id, body, revision] = close.mock.calls[0] as [string, Record<string, unknown>, number];
    expect([id, revision]).toEqual(["d1", 5]);
    expect(Object.keys(body).sort()).toEqual(["idempotencyKey", "reason"]);                                // no creator, no document id, no quantity, no lines: the server closes what is open
    expect(body.reason).toBe("ألغى العميل الباقي");
    expect(String(body.idempotencyKey).length).toBeGreaterThanOrEqual(8);
    expect(screen.queryByRole("dialog")).toBeNull();
    // the derived figures and the operations are read again from the server; nothing is left open, so the action is gone
    await waitFor(() => expect(within(screen.getByTestId("open-1")).getAllByRole("cell").map((c) => c.textContent)).toEqual(["1", "6", "0"]));
    expect(await screen.findByTestId("short-close-op1")).toBeInTheDocument();
    expect(await screen.findByTestId("short-close-nothing")).toHaveTextContent("لا توجد كمية مفتوحة للإقفال.");
    expect(screen.queryByTestId("short-close")).toBeNull();
    expect(client.listShortCloseTypes).toHaveBeenCalled();
  });

  it("offers the action only for a closable type, a partially fulfilled document and an open quantity, and says why otherwise", async () => {
    await openLinks({ getLineQuantities: vi.fn().mockResolvedValue([openQty()]), listShortCloseTypes: vi.fn().mockResolvedValue([]) }, CLOSER);   // production: no closable type is registered
    expect(await screen.findByTestId("short-close-no-type")).toHaveTextContent("هذا النوع من المستندات لا يقبل الإقفال الناقص.");
    expect(screen.queryByTestId("short-close")).toBeNull();
  });

  it("does not offer the action for a document nothing was fulfilled or invoiced from (it is cancelled, not closed short)", async () => {
    await openLinks({ getLineQuantities: vi.fn().mockResolvedValue([openQty({ fulfilled: 0, invoiced: 0, open: 10, remainingToFulfil: 10 })]) }, CLOSER);
    expect(await screen.findByTestId("short-close-not-partial")).toHaveTextContent("المستند غير المنفَّذ يُلغى ولا يُقفَل ناقصاً");
    expect(screen.queryByTestId("short-close")).toBeNull();
  });

  it("offers the action for a document that was only invoiced in part", async () => {
    await openLinks({ getLineQuantities: vi.fn().mockResolvedValue([openQty({ fulfilled: 0, invoiced: 7, open: 3 })]) }, CLOSER);
    expect(await screen.findByTestId("short-close")).toHaveTextContent("إقفال الكمية المتبقية");
  });

  it("shows no short-close panel for a document that is not approved and asks the server for nothing", async () => {
    const client = setup({}, CLOSER, ["commercial_test"], [doc()], doc());
    await openDoc();
    await userEvent.click(tab("الروابط"));
    expect(await screen.findByTestId("links-not-approved")).toBeInTheDocument();
    expect(screen.queryByTestId("short-close-panel")).toBeNull();
    expect(client.listShortCloses).not.toHaveBeenCalled();
    expect(client.listShortCloseTypes).not.toHaveBeenCalled();
  });

  it("translates the server's refusals, keeps the idempotency key for a retry of the same reason and rotates it for another reason", async () => {
    const close = vi.fn()
      .mockRejectedValueOnce(apiError(409, "concurrent_change")).mockRejectedValueOnce(apiError(412, "revision_conflict")).mockRejectedValueOnce(apiError(403, "forbidden"))
      .mockRejectedValueOnce(apiError(409, "document_not_partially_fulfilled")).mockRejectedValueOnce(apiError(409, "short_close_not_allowed_for_type")).mockRejectedValueOnce(apiError(409, "nothing_to_close"))
      .mockRejectedValueOnce(apiError(409, "idempotency_key_reused"));
    await openLinks({ shortCloseDocument: close, getLineQuantities: vi.fn().mockResolvedValue([openQty()]) }, CLOSER);
    const attempt = async (reason: string) => {
      await userEvent.click(await screen.findByTestId("short-close"));
      await userEvent.type(within(screen.getByRole("dialog")).getByLabelText(/^السبب/), reason);
      await userEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "تأكيد" }));
    };
    const texts = ["تغيّر شيء أثناء العملية؛ أعد التحميل وحاول مجدداً.", "تغيّر المستند؛ أعد التحميل وحاول مجدداً.", "لا تملك صلاحية الإقفال الناقص لهذا المستند.",
      "لم يُنفَّذ أو يُفوتَر شيء من هذا المستند بعد؛ يُلغى ولا يُقفَل ناقصاً.", "هذا النوع من المستندات لا يقبل الإقفال الناقص.", "لا توجد كمية مفتوحة للإقفال.", "مفتاح الإرسال مستعمل لعملية إقفال أخرى."];
    for (const text of texts) {
      await attempt("السبب نفسه");
      expect(await within(await screen.findByTestId("short-close-error")).findByText(text)).toBeInTheDocument();
      expect(screen.queryByRole("dialog")).toBeNull();
    }
    const keys = close.mock.calls.map((c) => (c[1] as { idempotencyKey: string }).idempotencyKey);
    expect(new Set(keys).size).toBe(1);                                                                    // the same reason is the same request: a retry replays, never duplicates
    close.mockResolvedValueOnce(shortClose());
    await attempt("السبب نفسه");
    await screen.findByTestId("short-close-done");
    expect((close.mock.calls[7][1] as { idempotencyKey: string }).idempotencyKey).not.toBe(keys[0]);       // after a reuse refusal the key is rotated
    close.mockRejectedValueOnce(apiError(409, "concurrent_change"));
    await attempt("سبب آخر");
    await screen.findByTestId("short-close-error");
    expect((close.mock.calls[8][1] as { idempotencyKey: string }).idempotencyKey).not.toBe((close.mock.calls[7][1] as { idempotencyKey: string }).idempotencyKey);
  });

  it("works in English (LTR) and inside the Tauri shell with the same action", async () => {
    localStorage.setItem("hasm.locale", "en");
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    try {
      const close = vi.fn().mockResolvedValue(shortClose());
      setup({ getLineQuantities: vi.fn().mockResolvedValue([openQty()]), listShortCloses: vi.fn().mockResolvedValue([shortClose({ reason: "discontinued" })]), shortCloseDocument: close }, CLOSER, ["commercial_test"], [approved()], approved());
      await go("#/commercial/documents");
      await userEvent.click(await screen.findByRole("button", { name: "View" }));
      await userEvent.click(await screen.findByRole("tab", { name: /^Links/ }));
      expect(await screen.findByRole("heading", { name: "Short close" })).toBeInTheDocument();
      expect(within(await screen.findByTestId("short-close-op1")).getByText("discontinued")).toBeInTheDocument();
      await userEvent.click(await screen.findByRole("button", { name: "Close the remaining quantity" }));
      const dialog = screen.getByRole("dialog");
      await userEvent.keyboard("{Tab}");                                                                   // keyboard reachable: the dialog holds the focus
      await userEvent.type(within(dialog).getByLabelText(/^Reason/), "no longer needed");
      await userEvent.click(within(dialog).getByRole("button", { name: "Confirm" }));
      expect(await screen.findByTestId("short-close-done")).toHaveTextContent("The remaining quantity was closed.");
      expect(close).toHaveBeenCalledWith("d1", expect.objectContaining({ reason: "no longer needed" }), 5);
      expect(document.documentElement.dir).toBe("ltr");
    } finally { delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__; }
  });
});

describe("view preferences: filters and columns (W1-S4, D-295)", () => {
  it("hides only optional columns (branch, party); number, type, date, gross total, status and the open action stay; stored then cleared at sign-out", async () => {
    setup({}, PERMS, ["commercial_test"], [approved({ id: "d1" })]);
    await go("#/commercial/documents");
    const row = await screen.findByTestId("doc-d1");
    await hideOptional("commdocs-columns", ["number", "type", "date", "total", "status"], ["branch", "party"]);
    const table = row.closest("table")!;
    for (const k of ["commdoc.branch", "commdoc.party"]) expect(within(table.querySelector("thead")! as HTMLElement).queryByText(catalog.ar[k]!)).not.toBeInTheDocument();
    expect(within(row).getByText("2026-000001")).toBeInTheDocument();
    expect(within(row).getByText("معتمد")).toBeInTheDocument();
    expect(within(row).getByRole("button", { name: catalog.ar["commdoc.view"]! })).toBeInTheDocument();
    aligned(table);
    expect(storedHidden(prefs, "commdocs")).toEqual(["branch", "party"]);
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(Object.keys(localStorage).filter((k) => k.startsWith("hasm.pref.v1.view."))).toEqual([]));
  });

  it("collapsed filters keep fields mounted and a changed filter still reaches the server", async () => {
    const client = setup();
    await go("#/commercial/documents");
    await screen.findByTestId("doc-d1");
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    fireEvent.change(screen.getByLabelText(catalog.ar["commdoc.status"]!), { target: { value: "2" } });
    await waitFor(() => expect(client.listCommercialDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ status: 2 })));
    expect(screen.getByTestId("report-filters-summary")).toBeInTheDocument();
  });
});

describe("commercial documents: shared list toolbar (R4-5)", () => {
  it("Clear resets the type, status and branch filters and returns to page 1 while the column choice stays", async () => {
    const client = setup({ listCommercialDocuments: vi.fn().mockResolvedValue({ documents: [approved({ id: "d1" })], total: 120 }) });
    await go("#/commercial/documents");
    await screen.findByTestId("doc-d1");
    expect(screen.queryByTestId("commdocs-toolbar-clear")).toBeNull();
    await userEvent.selectOptions(screen.getByLabelText("الحالة"), "2");
    await userEvent.selectOptions(screen.getByLabelText("الفرع"), "b1");
    await userEvent.click(screen.getByTestId("paging-next"));
    await waitFor(() => expect(client.listCommercialDocuments).toHaveBeenLastCalledWith(expect.objectContaining({ status: 2, branchId: "b1", offset: 50 })));
    await userEvent.click(screen.getByTestId("commdocs-toolbar-clear"));
    await waitFor(() => expect(client.listCommercialDocuments).toHaveBeenLastCalledWith({ status: undefined, docType: undefined, branchId: undefined, offset: 0, limit: 50 }));
    expect(screen.getByLabelText("الحالة")).toHaveValue("");
    expect(screen.getByTestId("commdocs-columns")).toBeInTheDocument();
  });
});

describe("document header above the tabs (R4-7a, workbook Merge into header)", () => {
  const enView = async () => { await go("#/commercial/documents"); await userEvent.click(await screen.findByRole("button", { name: "View" })); await screen.findByTestId("commercial-editor"); };
  const REQUIRED = ["cd-doctype", "cd-branch", "cd-currency", "cd-date", "cd-mode", "cd-number"];
  const panels = () => screen.getAllByRole("tabpanel", { hidden: true });

  for (const [loc, tabs] of [["ar", ["السطور", "الروابط", "السجل"]], ["en", ["Lines", "Links", "History"]]] as const) {
    it(`keeps the identity fields, the seal metadata and Save visible from every tab with zero tab changes and no tab named Document (${loc})`, async () => {
      if (loc === "en") localStorage.setItem("hasm.locale", "en");
      const d = approved({ note: "n" });
      setup({}, PERMS, ["commercial_test"], [d], d);
      if (loc === "en") await enView(); else await openDoc();
      const head = screen.getByTestId("doc-header");
      expect(screen.queryByRole("tab", { name: /^(المستند|Document)$/ })).toBeNull();
      for (const id of REQUIRED) { const el = document.getElementById(id)!; expect(head.contains(el)).toBe(true); expect(panels().some((p) => p.contains(el))).toBe(false); }
      expect(panels().some((p) => p.contains(head))).toBe(false);
      expect(screen.getByRole("tab", { selected: true }).textContent).toMatch(new RegExp(`^${tabs[0]}`));    // Lines is the first and default tab
      for (const name of tabs) {
        await userEvent.click(tab(name));
        for (const id of REQUIRED) expect(document.getElementById(id)).toBeVisible();
        expect(screen.getByTestId("doc-status")).toBeVisible();
        expect(screen.getByTestId("seal-meta")).toBeVisible();
        expect(within(screen.getByTestId("commercial-actions")).getByRole("button", { name: loc === "ar" ? "حفظ" : "Save" })).toBeVisible();
        expect(screen.getByTestId("party-chosen")).toHaveTextContent("شركة الأمل");
      }
    });
  }

  it("sizes the header fields by role in one shared field row (type M, branch M, party L, currency S, date S, mode M, number S)", async () => {
    const d = approved();
    setup({}, PERMS, ["commercial_test"], [d], d);
    await openDoc();
    const wrap = (id: string) => document.getElementById(id)!.closest("[data-field-size]") as HTMLElement;
    const row = screen.getByTestId("doc-header").querySelector(".field-row")!;
    const sizes = Object.fromEntries(["cd-doctype", "cd-branch", "cd-currency", "cd-date", "cd-mode", "cd-number"].map((id) => [id, wrap(id).dataset.fieldSize]));
    expect(sizes).toEqual({ "cd-doctype": "m", "cd-branch": "m", "cd-currency": "s", "cd-date": "s", "cd-mode": "m", "cd-number": "s" });
    for (const id of Object.keys(sizes)) expect(wrap(id).parentElement).toBe(row);
    expect(screen.getByTestId("party-chosen").closest("[data-field-size]")).toHaveAttribute("data-field-size", "l");
    expect(screen.getByTestId("party-chosen").closest("[data-field-size]")!.parentElement).toBe(row);
    expect(document.getElementById("cd-currency")).not.toHaveAttribute("size");
  });

  it("carries exactly one size role on the party control: the inner search Field has none, so no flex-basis turns into a height in the new-document header", async () => {
    setup({}, PERMS, ["commercial_test"], []);
    await go("#/commercial/documents");
    await userEvent.click(await screen.findByRole("button", { name: "مستند جديد" }));
    const input = await waitFor(() => { const e = document.getElementById("cd-party"); expect(e).not.toBeNull(); return e!; });
    const sized = input.closest(".field")!.parentElement!.closest("[data-field-size]") as HTMLElement;
    expect(sized.dataset.fieldSize).toBe("l");
    expect(input.closest(".field")).not.toHaveAttribute("data-field-size");
    expect(sized.querySelectorAll("[data-field-size]")).toHaveLength(0);
  });

  it("saves from the History tab exactly the same payload and revision as before: only the edited field differs", async () => {
    const update = vi.fn().mockResolvedValue(doc({ revision: 2 }));
    setup({ updateCommercialDocument: update });
    await openDoc();
    await userEvent.click(tab("السجل"));
    const cur = screen.getByLabelText(/^العملة/);
    await userEvent.clear(cur); await userEvent.type(cur, "usd");
    await userEvent.click(within(screen.getByTestId("commercial-actions")).getByRole("button", { name: "حفظ" }));
    await waitFor(() => expect(update).toHaveBeenCalledTimes(1));
    expect(update.mock.calls[0]![0]).toBe("d1");
    expect(update.mock.calls[0]![2]).toBe(1);                       // the revision the screen read
    expect(update.mock.calls[0]![1]).toEqual({
      docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "USD", documentDate: "2026-03-10", mode: 1, note: null, idempotencyKey: expect.stringMatching(/.{8,}/),
      lines: [{ itemId: "i1", unitId: "u-box", quantity: 2 }],
    });
  });

  it("opens the Note disclosure only when it holds text or an error, lets the user close it, and keeps typed text across tab switches", async () => {
    setup({}, PERMS, ["commercial_test"], [doc({ note: "ملاحظة" })], doc({ note: "ملاحظة" }));
    await openDoc();
    const box = screen.getByTestId("note-disclosure") as HTMLDetailsElement;
    expect(box.open).toBe(true);                                      // a stored note is never hidden
    await userEvent.click(within(box).getByText("ملاحظة", { selector: "summary" }));
    expect(box.open).toBe(false);                                     // and the user can still collapse it
    await userEvent.click(tab("السجل")); await userEvent.click(tab("السطور"));
    expect(box.open).toBe(false);
    cleanup(); window.location.hash = "";
    setup();
    await openDoc();
    expect((screen.getByTestId("note-disclosure") as HTMLDetailsElement).open).toBe(false);   // an empty note starts closed
  });

  it("a server error on the Note opens the disclosure and its summary link focuses the textarea, with no tab change", async () => {
    const update = vi.fn().mockRejectedValue(apiError(400, "invalid_request", { fields: [{ field: "note", code: "too_long" }] }));
    setup({ updateCommercialDocument: update });
    await openDoc();
    await userEvent.click(tab("السجل"));
    await userEvent.click(within(screen.getByTestId("commercial-actions")).getByRole("button", { name: "حفظ" }));
    const summary = await screen.findByTestId("error-summary");
    expect((screen.getByTestId("note-disclosure") as HTMLDetailsElement).open).toBe(true);
    await userEvent.click(within(summary).getByRole("button", { name: /^ملاحظة/ }));
    expect(screen.getByLabelText("ملاحظة")).toHaveFocus();
    expect(screen.getByLabelText("ملاحظة")).toHaveAttribute("aria-invalid", "true");
    expect(tab("السجل")).toHaveAttribute("aria-selected", "true");   // a header target never switches the tab
  });

  it("a read-only document shows the party under a caption and no editable controls in the header, in English", async () => {
    localStorage.setItem("hasm.locale", "en");
    const d = approved();
    setup({}, [...ALL_PERMISSIONS, VIEW, "company.partyroles.view", "company.items.view", "company.branches.view"], ["commercial_test"], [d], d);
    await enView();
    const chosen = screen.getByTestId("party-chosen");
    expect(chosen).toHaveAccessibleName("Party");
    expect(document.documentElement.dir).toBe("ltr");
    expect(screen.getByLabelText(/^Currency/)).toHaveAttribute("readonly");
    expect(screen.getByLabelText(/^Document date/)).toHaveAttribute("readonly");
  });

  it("header help (R4-7b, D-400): the mode hint stays VISIBLE while the mode can still be chosen (irreversible), the currency format is on-demand help; both are accessible descriptions", async () => {
    setup();
    await openDoc();
    const mode = screen.getByLabelText(/^طريقة التنفيذ/);
    expect(mode).toHaveAccessibleDescription(catalog.ar["commdoc.mode_hint"]!);
    expect(document.getElementById("cd-mode-hint")).toBeVisible();
    expect(document.getElementById("cd-mode-hint")).toHaveTextContent(catalog.ar["commdoc.mode_hint"]!);
    expect(mode).not.toHaveAttribute("title");
    // currency: the description is always there, the text is drawn only after the help button is used
    const currency = screen.getByLabelText(/^العملة/);
    const text = catalog.ar["commdoc.currency_hint"]!;
    expect(currency).toHaveAccessibleDescription(text);
    expect(document.getElementById("cd-currency-hint")).toBeNull();
    expect(screen.getByTestId("cd-currency-help")).toHaveClass("visually-hidden");
    const button = screen.getByRole("button", { name: "مساعدة: العملة" });
    expect(button).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(button);
    expect(button).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByTestId("cd-currency-help")).toBeVisible();
    expect(screen.getByTestId("cd-currency-help")).not.toHaveClass("visually-hidden");
    await userEvent.keyboard("{Escape}");
    expect(button).toHaveAttribute("aria-expanded", "false");
  });

  it("once the number locks the mode its hint becomes on-demand help; the currency help opens by itself while the field has an error", async () => {
    setup({}, PERMS, ["commercial_test"], [approved()], approved());
    await openDoc();
    expect(document.getElementById("cd-mode-hint")).toBeNull();
    expect(screen.getByLabelText(/^طريقة التنفيذ/)).toHaveAccessibleDescription(catalog.ar["commdoc.mode_hint"]!);
    expect(screen.getByRole("button", { name: "مساعدة: طريقة التنفيذ" })).toHaveAttribute("aria-expanded", "false");
  });

  it("the currency help is drawn by itself while the field has an error (not only on click)", async () => {
    setup();
    await openDoc();
    expect(screen.getByTestId("cd-currency-help")).toHaveClass("visually-hidden");
    await userEvent.clear(screen.getByLabelText(/^العملة/));
    await userEvent.click(within(screen.getByTestId("commercial-actions")).getByRole("button", { name: "حفظ" }));
    await screen.findByTestId("error-summary");
    expect(screen.getByTestId("cd-currency-help")).toBeVisible();
    expect(screen.getByTestId("cd-currency-help")).not.toHaveClass("visually-hidden");
    expect(screen.getByRole("button", { name: "مساعدة: العملة" })).toHaveAttribute("aria-expanded", "true");
  });

  it("the collapse chevron is a left-right symmetric clip glyph: no borders (logical or physical) and no RTL flip, so it points down when open and up when collapsed in both directions (review F1)", () => {
    const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8");
    const rule = css.split("\n").find((l) => l.startsWith(".record-head-chevron {"))!;
    expect(rule).toContain("clip-path: polygon(0 20%, 12% 0, 50% 55%, 88% 0, 100% 20%, 50% 100%)");   // symmetric about the vertical axis: x and 100-x pair up
    expect(rule).not.toMatch(/border|scaleX|scale\(-/);
    expect(css).toContain(".record-head-collapsed .record-head-chevron { transform: rotate(180deg); }");
    // review F8: the glyph is a background, which forced colours (Windows High Contrast, the Tauri client) would paint Canvas: it keeps ButtonText there, GrayText when disabled
    expect(css).toMatch(/@media \(forced-colors: active\) \{ \.record-head-chevron \{ forced-color-adjust: none; background: ButtonText; \} \.record-head-toggle:disabled \.record-head-chevron \{ background: GrayText; \} \}/);
    expect(css).not.toMatch(/\[dir="rtl"\][^{]*record-head-chevron|record-head-chevron[^{]*:dir\(rtl\)/);
  });

  it("the Note label is drawn once: the disclosure summary names it and the field keeps it only as its accessible name (F10)", async () => {
    setup();
    await openDoc();
    const disclosure = screen.getByTestId("note-disclosure");
    await userEvent.click(disclosure.querySelector("summary")!);
    const visible = Array.from(disclosure.querySelectorAll("summary, label")).filter((el) => !el.classList.contains("visually-hidden") && el.textContent === "ملاحظة");
    expect(visible).toHaveLength(1);
    expect(screen.getByRole("textbox", { name: "ملاحظة" })).toBeInTheDocument();
  });

  it("the party search is on demand for a chosen party: one line with a Change button, the search box only after it (keyboard), Escape returns", async () => {
    setup();
    await openDoc();
    expect(screen.getByTestId("party-chosen")).toBeInTheDocument();
    expect(document.getElementById("cd-party")).toBeNull();
    const change = screen.getByTestId("party-change");
    change.focus();
    await userEvent.keyboard("{Enter}");
    expect(document.getElementById("cd-party")).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(document.getElementById("cd-party")).toBeNull();
    expect(screen.getByTestId("party-change")).toHaveFocus();
  });

  it("the header collapses to one summary line and back without losing typed input; errors force it open", async () => {
    setup();
    await openDoc();
    const toggle = screen.getByTestId("record-head-toggle");
    const currency = () => document.getElementById("cd-currency") as HTMLInputElement;
    await userEvent.clear(currency());
    await userEvent.type(currency(), "USD");
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    await userEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByTestId("record-head-summary")).toHaveTextContent("commercial_test");
    expect(currency()).not.toBeVisible();
    await userEvent.click(toggle);
    expect(currency()).toBeVisible();
    expect(currency().value).toBe("USD");
    // errors force the header open (the summary link must be able to focus a header control)
    await userEvent.clear(currency());
    await userEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(within(screen.getByTestId("commercial-actions")).getByRole("button", { name: "حفظ" }));
    expect(await screen.findByTestId("error-summary")).toBeVisible();
    expect(currency()).toBeVisible();
    expect(toggle).toBeDisabled();
  });

  it("a server error on an unknown field is plain text in the summary, never a dead link", async () => {
    const update = vi.fn().mockRejectedValue(apiError(400, "invalid_request", { fields: [{ field: "warehouseId", code: "required" }] }));
    setup({ updateCommercialDocument: update });
    await openDoc();
    await userEvent.click(within(screen.getByTestId("commercial-actions")).getByRole("button", { name: "حفظ" }));
    const summary = await screen.findByTestId("error-summary");
    const entry = summary.querySelector("[data-error-key=warehouseId]")!;
    expect(entry).not.toBeNull();
    expect(within(entry as HTMLElement).queryByRole("button")).toBeNull();
  });

  it("the Note summary link reopens a disclosure the user closed after the error and focuses the textarea", async () => {
    const update = vi.fn().mockRejectedValue(apiError(400, "invalid_request", { fields: [{ field: "note", code: "too_long" }] }));
    setup({ updateCommercialDocument: update });
    await openDoc();
    await userEvent.click(within(screen.getByTestId("commercial-actions")).getByRole("button", { name: "حفظ" }));
    const summary = await screen.findByTestId("error-summary");
    const box = screen.getByTestId("note-disclosure") as HTMLDetailsElement;
    expect(box.open).toBe(true);
    await userEvent.click(within(box).getByText("ملاحظة", { selector: "summary" }));
    expect(box.open).toBe(false);
    await userEvent.click(within(summary).getByRole("button", { name: /^ملاحظة/ }));
    expect(box.open).toBe(true);
    expect(screen.getByLabelText("ملاحظة")).toHaveFocus();
  });
});

describe("commercial document semantic field roles (RM-7c-6)", () => {
  it("uses bounded list filters and puts the populated list before the informational note", async () => {
    setup();
    await go("#/commercial/documents");
    await screen.findByTestId("doc-d1");
    for (const id of ["cd-type", "cd-status", "cd-branch"]) {
      expect(document.getElementById(id)?.closest(".field"), id).toHaveAttribute("data-field-size", "m");
    }
    expect(screen.getByTestId("commdocs-table").compareDocumentPosition(screen.getByTestId("no-effect-note")) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it("sizes line controls, keeps their accessible labels and preserves the document notice", async () => {
    setup();
    await openDoc();
    for (const [id, size] of Object.entries({ "cd-item-0": "m", "cd-unit-0": "s", "cd-qty-0": "s" })) {
      expect(document.getElementById(id)?.closest(".field"), id).toHaveAttribute("data-field-size", size);
    }
    expect(document.getElementById("cd-qty-0")).toHaveAccessibleName(catalog.ar["commdoc.quantity"]);
    expect(document.getElementById("cd-unit-0")).toHaveAccessibleName(catalog.ar["commdoc.unit"]);
    expect(document.getElementById("cd-item-0")).toHaveAccessibleName(catalog.ar["commdoc.find_item"]);
    expect(screen.getByTestId("no-effect-note")).toBeInTheDocument();
    expect(screen.getByTestId("line-0").compareDocumentPosition(screen.getByTestId("no-effect-note")) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });
});

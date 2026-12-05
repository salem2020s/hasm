import type { Branch, CostCenter } from "@hasm/api-client";
import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { listboxOptions, pickOption } from "./comboTestKit";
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

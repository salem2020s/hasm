import { WorkspaceLayoutProvider, I18nProvider } from "@hasm/ui";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

const renderWs = (client: ReturnType<typeof signedIn>) =>
  render(<I18nProvider catalog={catalog}><WorkspaceLayoutProvider><App client={client} /></WorkspaceLayoutProvider></I18nProvider>);
const withPerms = (...p: string[]) => signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }) }, [...ALL_PERMISSIONS, ...p]);

async function enter(hash: string, client = withPerms("company.journal.view", "company.accounts.view")) {
  window.location.hash = hash;
  renderWs(client);
  return screen.findByTestId("learning-toggle");
}

beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

describe("Learning panel (W3-S2)", () => {
  it("is hidden by default, opens from the toggle and shows the current page's content (Arabic RTL)", async () => {
    const toggle = await enter("#/accounting/journal");
    expect(toggle).toHaveAttribute("aria-pressed", "false");
    expect(screen.queryByTestId("learning-panel")).toBeNull();
    await userEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-pressed", "true");
    const panel = await screen.findByTestId("learning-panel");
    expect(panel).toHaveAttribute("data-page-id", "accounting.journal");
    expect(panel).toHaveAttribute("dir", "rtl");
    expect(within(panel).getByTestId("learning-what")).toHaveTextContent("شاشة قيود اليومية");
    expect(screen.getByTestId("workspace-secondary")).toHaveAttribute("aria-label", "وضع التعلّم");
    // no Tabs and no placeholder tab while there is a single view
    expect(screen.queryByRole("tablist")).toBeNull();
  });

  it("follows the route automatically without closing", async () => {
    const toggle = await enter("#/accounting/journal");
    await userEvent.click(toggle);
    await screen.findByTestId("learning-panel");
    window.location.hash = "#/company/accounts";
    await waitFor(() => expect(screen.getByTestId("learning-panel")).toHaveAttribute("data-page-id", "company.chart-of-accounts"));
    window.location.hash = "#/company/currencies";
    await waitFor(() => expect(screen.getByTestId("learning-empty")).toBeInTheDocument());
    expect(screen.getByTestId("learning-toggle")).toHaveAttribute("aria-pressed", "true");
  });

  it("switches content language instantly without reload", async () => {
    await userEvent.click(await enter("#/accounting/journal"));
    await screen.findByTestId("learning-panel");
    await userEvent.click(screen.getByRole("button", { name: /English|EN/ }));
    const panel = await screen.findByTestId("learning-panel");
    await waitFor(() => expect(panel).toHaveAttribute("dir", "ltr"));
    expect(within(panel).getByTestId("learning-what")).toHaveTextContent("The journal entries screen");
    expect(screen.getByTestId("learning-toggle")).toHaveTextContent("Learning Mode");
  });

  it("renders related links only when the user holds the target permission", async () => {
    const t1 = await enter("#/accounting/journal", withPerms("company.journal.view", "company.accounts.view"));
    await userEvent.click(t1);
    const panel = await screen.findByTestId("learning-panel");
    const link = within(panel).getByTestId("learning-link-company.chart-of-accounts");
    expect(link).toHaveAttribute("href", "#/company/accounts");
    await userEvent.click(link);
    await waitFor(() => expect(window.location.hash).toBe("#/company/accounts"));
  });

  it("shows plain text instead of a link without the target permission", async () => {
    await userEvent.click(await enter("#/accounting/journal", withPerms("company.journal.view")));
    const panel = await screen.findByTestId("learning-panel");
    expect(within(panel).queryByTestId("learning-link-company.chart-of-accounts")).toBeNull();
    expect(within(panel).queryByTestId("learning-nolink-company.chart-of-accounts")).not.toBeNull();
  });

  it("can be collapsed and closed with the region controls", async () => {
    await userEvent.click(await enter("#/accounting/journal"));
    await screen.findByTestId("learning-panel");
    await userEvent.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(screen.getByTestId("workspace-secondary")).toHaveClass("is-collapsed");
    await userEvent.click(screen.getByTestId("workspace-collapse-secondary"));
    await userEvent.click(screen.getByTestId("workspace-close-secondary"));
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    expect(screen.getByTestId("learning-toggle")).toHaveAttribute("aria-pressed", "false");
  });

  it("keeps typed input on a page with content while the panel opens, switches language and closes", async () => {
    const client = signedIn({
      listJournal: vi.fn().mockResolvedValue({ entries: [], can: { create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false } }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
      listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
      listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.costcenters.view"]);
    const toggle = await enter("#/accounting/journal", client);
    await userEvent.click(await screen.findByRole("button", { name: catalog.ar["jrn.new"]! }));
    await screen.findByTestId("jrn-lines");
    const input = screen.getAllByLabelText(catalog.ar["jrn.debit"]!)[0] as HTMLInputElement;
    await userEvent.type(input, "125");
    await userEvent.click(toggle);
    await screen.findByTestId("learning-what");
    await userEvent.click(screen.getByRole("button", { name: /English|EN/ }));
    await waitFor(() => expect(screen.getByTestId("learning-panel")).toHaveAttribute("dir", "ltr"));
    await userEvent.click(toggle);
    expect(input).toHaveValue("125");
  });

  it("without a workspace provider the app renders and has no Learning toggle", async () => {
    const { renderApp } = await import("./test-utils");
    window.location.hash = "#/accounting/journal";
    renderApp(withPerms("company.journal.view"));
    await screen.findByTestId("company-name");
    expect(screen.queryByTestId("learning-toggle")).toBeNull();
  });
});

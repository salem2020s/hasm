import { WorkspaceLayoutProvider, I18nProvider, PreferenceStoreProvider, createLocalPreferenceStore, createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";
import { chooseAccountItem } from "./accountMenu";

const prefs = createLocalPreferenceStore();
let persist = false;
// Lessons are the user's own opt-in (UI slice 6a, D-368): these tests are about the panel itself, so Contextual Learning Mode is switched on in the store they run with.
const renderWs = (client: ReturnType<typeof signedIn>) => {
  const store = persist ? prefs : createMemoryPreferenceStore();
  store.set("learning.mode", true);
  return render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={store}><WorkspaceLayoutProvider preferences={persist ? prefs : undefined}><App client={client} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
};
const withPerms = (...p: string[]) => signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }) }, [...ALL_PERMISSIONS, ...p]);

async function enter(hash: string, client = withPerms("company.journal.view", "company.accounts.view")) {
  window.location.hash = hash;
  renderWs(client);
  await screen.findByTestId("view-menu-button");
  return toggle;
}
/** The Learning Mode entry of the View menu (D-286 follow-up): opens the menu, chooses the entry. State is read from the entry's aria-checked. */
const toggle = async () => {
  await userEvent.click(screen.getByTestId("view-menu-button"));
  await userEvent.click(await screen.findByTestId("view-menu-learning"));
};
const learningOn = async () => {
  await userEvent.click(screen.getByTestId("view-menu-button"));
  const on = screen.getByTestId("view-menu-learning").getAttribute("aria-checked") === "true";
  await userEvent.keyboard("{Escape}");
  return on;
};

beforeEach(() => { persist = false; localStorage.clear(); window.location.hash = ""; });

describe("Learning panel (W3-S2)", () => {
  it("never exposes obsolete generic question headings in the bilingual catalog", () => {
    for (const locale of ["ar", "en"] as const) {
      for (const key of ["what", "why", "when"]) expect(catalog[locale][`learning.${key}`]).toBeUndefined();
      const entries = Object.entries(catalog[locale]).filter(([key]) => key.startsWith("learning."));
      for (const [key, value] of entries) {
        expect(value, key).not.toMatch(/^(?:ما هذه الشاشة|لماذا نستخدمها|متى نستخدمها|الغرض والاستخدام|الأهمية والأثر|حالات الاستخدام|What this page is|Why it is used|When to use it|Purpose and use|Importance and impact|Use cases)(?:[؟?]|$)/i);
      }
    }
  });

  it("is hidden by default, opens from the toggle and shows the current page's content (Arabic RTL)", async () => {
    await enter("#/accounting/journal");
    expect(await learningOn()).toBe(false);
    expect(screen.queryByTestId("learning-panel")).toBeNull();
    expect(screen.queryByTestId("learning-toggle")).toBeNull(); // the interim header button is gone
    await toggle();
    expect(await learningOn()).toBe(true);
    const panel = await screen.findByTestId("learning-panel");
    expect(panel).toHaveAttribute("data-page-id", "accounting.journal");
    expect(panel).toHaveAttribute("dir", "rtl");
    expect(within(panel).getByTestId("learning-what")).toHaveTextContent("تُستخدم قيود اليومية لتسجيل العمليات المحاسبية");
    for (const key of ["what", "why", "when"]) {
      const paragraph = within(panel).getByTestId(`learning-${key}`);
      expect(paragraph.tagName).toBe("P");
      expect(paragraph.parentElement?.querySelector("h3")).toBeNull();
    }
    expect(within(panel).getByRole("heading", { name: "خطوات العمل" })).toBeInTheDocument();
    expect(screen.getByTestId("workspace-secondary")).toHaveAttribute("aria-label", "وضع التعلّم");
    // no Tabs and no placeholder tab while there is a single view
    expect(screen.queryByRole("tablist")).toBeNull();
  });

  it("follows the route automatically without closing", async () => {
    await enter("#/accounting/journal");
    await toggle();
    await screen.findByTestId("learning-panel");
    window.location.hash = "#/company/accounts";
    await waitFor(() => expect(screen.getByTestId("learning-panel")).toHaveAttribute("data-page-id", "company.chart-of-accounts"));
    window.location.hash = "#/company/branches";
    await waitFor(() => expect(screen.getByTestId("learning-empty")).toBeInTheDocument());
    expect(await learningOn()).toBe(true);
  });

  it("switches content language instantly without reload", async () => {
    await enter("#/accounting/journal");
    await toggle();
    await screen.findByTestId("learning-panel");
    await userEvent.click(screen.getByRole("button", { name: /English|EN/ }));
    const panel = await screen.findByTestId("learning-panel");
    await waitFor(() => expect(panel).toHaveAttribute("dir", "ltr"));
    expect(within(panel).getByTestId("learning-what")).toHaveTextContent("Use journal entries to record accounting transactions");
    for (const key of ["what", "why", "when"]) {
      const paragraph = within(panel).getByTestId(`learning-${key}`);
      expect(paragraph.tagName).toBe("P");
      expect(paragraph.parentElement?.querySelector("h3")).toBeNull();
    }
    expect(within(panel).getByRole("heading", { name: "Procedure" })).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    expect(screen.getByTestId("view-menu-learning")).toHaveTextContent("Learning Mode");
    await userEvent.keyboard("{Escape}");
  });

  it("renders related links only when the user holds the target permission", async () => {
    await enter("#/accounting/journal", withPerms("company.journal.view", "company.accounts.view"));
    await toggle();
    const panel = await screen.findByTestId("learning-panel");
    const link = within(panel).getByTestId("learning-link-company.chart-of-accounts");
    expect(link).toHaveAttribute("href", "#/company/accounts");
    await userEvent.click(link);
    await waitFor(() => expect(window.location.hash).toBe("#/company/accounts"));
  });

  it("shows plain text instead of a link without the target permission", async () => {
    await enter("#/accounting/journal", withPerms("company.journal.view"));
    await toggle();
    const panel = await screen.findByTestId("learning-panel");
    expect(within(panel).queryByTestId("learning-link-company.chart-of-accounts")).toBeNull();
    expect(within(panel).queryByTestId("learning-nolink-company.chart-of-accounts")).not.toBeNull();
  });

  it("can be collapsed and closed with the region controls", async () => {
    await enter("#/accounting/journal");
    await toggle();
    await screen.findByTestId("learning-panel");
    await userEvent.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(screen.getByTestId("workspace-secondary")).toHaveClass("is-collapsed");
    await userEvent.click(screen.getByTestId("workspace-collapse-secondary"));
    await userEvent.click(screen.getByTestId("workspace-close-secondary"));
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    expect(await learningOn()).toBe(false);
  });

  it("keeps typed input on a page with content while the panel opens, switches language and closes", async () => {
    const client = signedIn({
      listJournal: vi.fn().mockResolvedValue({ entries: [], total: ([]).length, can: { create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false } }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
      listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
      listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.costcenters.view"]);
    await enter("#/accounting/journal", client);
    await userEvent.click(await screen.findByRole("button", { name: catalog.ar["jrn.new"]! }));
    await screen.findByTestId("jrn-lines");
    const input = screen.getAllByLabelText(catalog.ar["jrn.debit"]!)[0] as HTMLInputElement;
    await userEvent.type(input, "125");
    await toggle();
    await screen.findByTestId("learning-what");
    await userEvent.click(screen.getByRole("button", { name: /English|EN/ }));
    await waitFor(() => expect(screen.getByTestId("learning-panel")).toHaveAttribute("dir", "ltr"));
    await toggle();
    expect(input).toHaveValue("125");
  });

  it("without a workspace provider the app renders and has no View menu", async () => {
    const { renderApp } = await import("./test-utils");
    window.location.hash = "#/accounting/journal";
    renderApp(withPerms("company.journal.view"));
    await screen.findByTestId("company-name");
    expect(screen.queryByTestId("view-menu-button")).toBeNull();
  });

  it("sign-out clears the workspace preference keys but keeps the UI language", async () => {
    persist = true;
    await enter("#/accounting/journal");
    await toggle();
    await screen.findByTestId("learning-panel");
    localStorage.setItem("hasm.locale", "ar");
    expect(localStorage.getItem("hasm.pref.v1.workspace.layout")).not.toBeNull();
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(localStorage.getItem("hasm.pref.v1.workspace.layout")).toBeNull());
    expect(localStorage.getItem("hasm.pref.v1.workspace.focus")).toBeNull();
    expect(localStorage.getItem("hasm.locale")).toBe("ar");
  });
});

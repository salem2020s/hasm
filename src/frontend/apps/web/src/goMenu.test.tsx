import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { App } from "./App";
import type { ApiClient } from "@hasm/api-client";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { GO_ROUTES, GoMenu } from "./GoMenu";
import { catalog } from "./messages";
import { ApiError } from "@hasm/api-client";
import { signedIn } from "./test-utils";

/**
 * Revision 5, slice R5-1b: the application menu bar (Go, View, Help). Go lists five read-only routes of the existing route table, gated by the same permission-filtered navigation as the
 * sidebar; choosing runs the guarded navigation. No shortcut, no palette, no mutating command.
 */
const A = (k: string) => catalog.ar[k] ?? k;
const E = (k: string) => catalog.en[k] ?? k;
const PERMS = ["company.profile.view", "company.profile.update", "company.journal.view", "company.ledgerreports.view", "company.accounts.view", "company.items.view"];
const grants = (permissions: string[]) => ({ companyId: "c1", grants: [{ roleId: "r", scope: "company", scopeId: null, permissions }] });
/** The real application with the workspace layout provider of main.tsx (the View menu lives in it). */
function renderApp(client: ApiClient) {
  const prefs = createMemoryPreferenceStore();
  return render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={client} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
}
const header = () => document.querySelector(".header-tools") as HTMLElement;

beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const LABELS = new Map<string, string>([["/", "Home"], ["/accounting/journal", "Journal"], ["/company/accounts", "Accounts"], ["/inventory/items", "Items"], ["/accounting/reports", "Reports"], ["/company/taxes", "Taxes"]]);

function Host({ pages, route = "/", onOpen, onUnavailable, locale = "en" }: { pages: ReadonlyMap<string, string>; route?: string; onOpen: (r: string) => void; onUnavailable: (r: string) => void; locale?: "en" | "ar" }) {
  return <I18nProvider catalog={catalog} defaultLocale={locale}><GoMenu route={route} pages={pages} onOpen={onOpen} onUnavailable={onUnavailable} /></I18nProvider>;
}

describe("GoMenu component", () => {
  it("offers exactly the five routes, in order, never another page of the sidebar", async () => {
    render(<Host pages={LABELS} onOpen={vi.fn()} onUnavailable={vi.fn()} />);
    await userEvent.click(screen.getByTestId("go-menu-button"));
    expect(screen.getAllByRole("menuitem").map((e) => e.textContent)).toEqual(["Home", "Journal", "Accounts", "Items", "Reports"]);
    expect(GO_ROUTES).toHaveLength(5);
  });

  it("an unauthorized destination is absent (no name leak) and the current page is marked", async () => {
    const pages = new Map(LABELS); pages.delete("/accounting/journal");
    render(<Host pages={pages} route="/company/accounts" onOpen={vi.fn()} onUnavailable={vi.fn()} />);
    await userEvent.click(screen.getByTestId("go-menu-button"));
    expect(screen.queryByText("Journal")).toBeNull();
    expect(screen.getByTestId("go-company-accounts")).toHaveAttribute("aria-current", "page");
  });

  it("renders nothing when no destination is available", () => {
    render(<Host pages={new Map([["/company/taxes", "Taxes"]])} onOpen={vi.fn()} onUnavailable={vi.fn()} />);
    expect(screen.queryByTestId("go-menu-button")).toBeNull();
  });

  it("permission change while the menu is open: the lost entry disappears from the open menu, the rest keep working", async () => {
    const onOpen = vi.fn();
    const { rerender } = render(<Host pages={LABELS} onOpen={onOpen} onUnavailable={vi.fn()} />);
    await userEvent.click(screen.getByTestId("go-menu-button"));
    const pages = new Map(LABELS); pages.delete("/accounting/journal");
    rerender(<Host pages={pages} onOpen={onOpen} onUnavailable={vi.fn()} />);
    expect(screen.queryByTestId("go-accounting-journal")).toBeNull();
    await userEvent.click(screen.getByTestId("go-inventory-items"));
    expect(onOpen).toHaveBeenCalledExactlyOnceWith("/inventory/items");
  });

  it("stale command: an entry whose page became unavailable after the menu was drawn refuses, opens nothing and reports the route", async () => {
    const onOpen = vi.fn(), onUnavailable = vi.fn();
    const pages = new Map(LABELS);                         // mutated in place after the render: models a state change the drawn menu has not caught up with
    render(<Host pages={pages} onOpen={onOpen} onUnavailable={onUnavailable} />);
    await userEvent.click(screen.getByTestId("go-menu-button"));
    pages.delete("/accounting/journal");
    await userEvent.click(screen.getByTestId("go-accounting-journal"));
    expect(onOpen).not.toHaveBeenCalled();
    expect(onUnavailable).toHaveBeenCalledExactlyOnceWith("/accounting/journal");
  });

  it("concurrent actions: two quick choices open each destination once, in order, and never a refused one", async () => {
    const onOpen = vi.fn(), onUnavailable = vi.fn();
    render(<Host pages={LABELS} onOpen={onOpen} onUnavailable={onUnavailable} />);
    await userEvent.click(screen.getByTestId("go-menu-button"));
    await userEvent.click(screen.getByTestId("go-accounting-journal"));
    await userEvent.click(screen.getByTestId("go-menu-button"));
    await userEvent.click(screen.getByTestId("go-company-accounts"));
    expect(onOpen.mock.calls).toEqual([["/accounting/journal"], ["/company/accounts"]]);
    expect(onUnavailable).not.toHaveBeenCalled();
  });
});

describe.each([["ar", A], ["en", E]] as const)("menu bar in the application (%s)", (locale, L) => {
  const toLocale = async () => { if (locale === "en") await userEvent.click(within(header()).getByRole("button", { name: "English" })); };

  it("hosts View, Go (and Help where the page has a walkthrough) in one labelled group inside the header row, View first, then Go", async () => {
    renderApp(signedIn({}, PERMS));
    await screen.findByTestId("company-name");
    await toLocale();
    const bar = within(header()).getByRole("toolbar", { name: L("view.menu_bar") });
    const buttons = Array.from(bar.querySelectorAll("button[aria-haspopup='menu']")).map((b) => b.getAttribute("data-testid"));
    expect(buttons.slice(0, 2)).toEqual(["view-menu-button", "go-menu-button"]);
    expect(within(bar).getByTestId("go-menu-button")).toHaveAccessibleName(L("go.menu"));
    expect(document.dir || document.documentElement.dir).toBe(locale === "ar" ? "rtl" : "ltr");
  });

  it("Go lists the sidebar's own labels for the five routes; choosing one navigates and the menu marks it", async () => {
    renderApp(signedIn({}, PERMS));
    await screen.findByTestId("company-name");
    await toLocale();
    await userEvent.click(screen.getByTestId("go-menu-button"));
    const menu = screen.getByTestId("go-menu");
    expect(within(menu).getAllByRole("menuitem").map((e) => e.textContent)).toEqual([L("nav.home"), L("nav.journal"), L("nav.accounts"), L("nav.inventory_items"), L("nav.gl_reports")]);
    await userEvent.click(screen.getByTestId("go-accounting-journal"));
    await waitFor(() => expect(window.location.hash).toBe("#/accounting/journal"));
    await waitFor(() => expect(document.getElementById("content")).toHaveFocus());   // the existing navigation behaviour: focus moves to the new page content
    await userEvent.click(screen.getByTestId("go-menu-button"));
    expect(screen.getByTestId("go-accounting-journal")).toHaveAttribute("aria-current", "page");
  });

  it("hidden when the permission is absent: a user without journal and ledger report rights sees neither entry in Go, nor in the sidebar", async () => {
    renderApp(signedIn({}, PERMS.filter((p) => p !== "company.journal.view" && p !== "company.ledgerreports.view")));
    await screen.findByTestId("company-name");
    await toLocale();
    await userEvent.click(screen.getByTestId("go-menu-button"));
    const labels = within(screen.getByTestId("go-menu")).getAllByRole("menuitem").map((e) => e.textContent);
    expect(labels).toEqual([L("nav.home"), L("nav.accounts"), L("nav.inventory_items")]);
    // The sidebar agrees: expand Accounting (it holds the journal when permitted) and check its children.
    await userEvent.click(within(screen.getByTestId("sidebar")).getByRole("menuitem", { name: new RegExp(L("nav.accounting")) }));
    expect(within(screen.getByTestId("sidebar")).queryByRole("menuitem", { name: L("nav.journal") })).toBeNull();
    expect(within(screen.getByTestId("sidebar")).queryByRole("menuitem", { name: L("nav.gl_reports") })).toBeNull();
  });

  it("an unsaved draft is guarded: Go to another page asks first, Stay keeps the draft and the page, Discard goes", async () => {
    const client = signedIn({ getProfile: vi.fn().mockResolvedValue({ profile: { nameAr: "شركة الأمل", nameEn: "Amal Co", legalName: null, commercialRegistrationNo: null, taxRegistrationNo: null, countryCode: "SA", addressLine1: null, addressLine2: null, city: "Riyadh", region: null, postalCode: null, phone: null, email: null, website: null }, revision: 1, updatedAtUtc: null, projection: "synced" }) }, PERMS);
    renderApp(client);
    await screen.findByTestId("company-name");
    window.location.hash = "#/company/details";
    fireEvent(window, new HashChangeEvent("hashchange"));
    const city = await screen.findByDisplayValue("Riyadh");
    await userEvent.type(city, "X");
    await toLocale();
    await userEvent.click(screen.getByTestId("go-menu-button"));
    const hashChanges: string[] = [];
    const record = () => hashChanges.push(window.location.hash);
    window.addEventListener("hashchange", record);
    await userEvent.click(screen.getByTestId("go-company-accounts"));
    const dialog = await screen.findByRole("dialog");
    expect(dialog.textContent).not.toContain("RiyadhX");
    await userEvent.click(within(dialog).getByRole("button", { name: L("unsaved.stay") }));
    await new Promise((r) => setTimeout(r, 50));      // let any (wrong) raw hash assignment fire its event
    window.removeEventListener("hashchange", record);
    expect(hashChanges, "choosing a Go entry with a dirty draft must not touch the address before the decision").toEqual([]);
    expect(window.location.hash).toBe("#/company/details");
    expect(screen.getByDisplayValue("RiyadhX")).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("go-menu-button"));
    await userEvent.click(screen.getByTestId("go-company-accounts"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: L("unsaved.discard") }));
    await waitFor(() => expect(window.location.hash).toBe("#/company/accounts"));
  });

  it("company switch tears the bar down: changing company returns to company selection, no Go menu of the previous company remains", async () => {
    renderApp(signedIn({}, PERMS));
    await screen.findByTestId("company-name");
    await toLocale();
    await userEvent.click(within(header()).getByRole("button", { name: L("nav.change_company") }));
    await waitFor(() => expect(screen.queryByTestId("go-menu-button")).toBeNull());
    expect(screen.queryByTestId("app-menu-bar")).toBeNull();
    expect(screen.queryByTestId("company-name")).toBeNull();
  });

  it("keyboard: ArrowRight/ArrowLeft (mirrored in RTL) move from View to Go; ArrowDown opens, Escape returns focus to Go", async () => {
    renderApp(signedIn({}, PERMS));
    await screen.findByTestId("company-name");
    await toLocale();
    const go = screen.getByTestId("go-menu-button");
    screen.getByTestId("view-menu-button").focus();
    await userEvent.keyboard(locale === "ar" ? "{ArrowLeft}" : "{ArrowRight}");
    expect(go).toHaveFocus();
    await userEvent.keyboard(locale === "ar" ? "{ArrowRight}" : "{ArrowLeft}");
    expect(screen.getByTestId("view-menu-button")).toHaveFocus();
    await userEvent.keyboard(locale === "ar" ? "{ArrowLeft}" : "{ArrowRight}");
    expect(go).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    await waitFor(() => expect(screen.getByTestId("go-home")).toHaveFocus());
    await userEvent.keyboard("{Escape}");
    expect(go).toHaveFocus();
    expect(screen.queryByTestId("go-menu")).toBeNull();
  });
});

describe("permission change mid-session in the application", () => {
  it("a context reload that removes the journal permission removes it from the open Go menu and from the sidebar; the rest still opens", async () => {
    let reduced = false;
    const accessMe = vi.fn().mockImplementation(async () => grants(reduced ? PERMS.filter((p) => p !== "company.journal.view") : PERMS));
    const listNotes = vi.fn().mockRejectedValueOnce(new ApiError(409, "company_selection_changed")).mockResolvedValue([]);
    renderApp(signedIn({ accessMe, listNotes }, PERMS));
    await screen.findByTestId("company-name");
    await userEvent.click(screen.getByTestId("go-menu-button"));
    expect(screen.getByTestId("go-accounting-journal")).toBeInTheDocument();
    await userEvent.keyboard("{Escape}");
    reduced = true;                                   // the next server answer already carries the reduced grants
    const calls = accessMe.mock.calls.length;
    window.location.hash = "#/account/notes";          // this page's first call is answered "company selection changed": the shell reloads the access context
    fireEvent(window, new HashChangeEvent("hashchange"));
    await waitFor(() => expect(accessMe.mock.calls.length).toBeGreaterThan(calls));
    await waitFor(async () => {
      await userEvent.click(screen.getByTestId("go-menu-button"));
      expect(screen.queryByTestId("go-accounting-journal")).toBeNull();
    });
    expect(screen.getByTestId("go-company-accounts")).toBeInTheDocument();
  });
});

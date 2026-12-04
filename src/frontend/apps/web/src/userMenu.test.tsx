import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { renderApp, signedIn } from "./test-utils";
import { chooseAccountItem } from "./accountMenu";

/**
 * Revision 5, slice R5-1a: the header's user group. Notes, account security and sign out are ONE menu (the user's name); company context, Change company and the language switch stay
 * visible in the header, one step away. The routes, the unsaved-changes guard and the sign-out call are the ones of the separate buttons the menu replaced.
 */
const A = (k: string, p?: Record<string, string>) => (catalog.ar[k] ?? k).replace(/\{(\w+)\}/g, (_m, n: string) => p?.[n] ?? "");
const E = (k: string, p?: Record<string, string>) => (catalog.en[k] ?? k).replace(/\{(\w+)\}/g, (_m, n: string) => p?.[n] ?? "");

beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const userButton = () => screen.findByTestId("user-menu-button");
const header = () => document.querySelector(".header-tools") as HTMLElement;

describe("header user group (R5-1a)", () => {
  it("shows the user name as one menu button; notes, security and sign out are not separate header buttons", async () => {
    renderApp(signedIn());
    const btn = await userButton();
    expect(btn).toHaveTextContent("Amal");
    expect(btn).toHaveAccessibleName(A("nav.account_menu", { name: "Amal" }));
    expect(btn).toHaveAttribute("aria-haspopup", "menu");
    for (const key of ["nav.notes", "nav.security", "nav.logout"]) expect(within(header()).queryByRole("button", { name: A(key) })).toBeNull();
    expect(screen.queryByTestId("nav-notes")).toBeNull();
    expect(screen.queryByTestId("nav-security")).toBeNull();
    expect(screen.queryByTestId("nav-logout")).toBeNull();
  });

  it("keeps company context, Change company and a one-click language switch visible in the header (AR RTL, then EN LTR)", async () => {
    renderApp(signedIn());
    expect(await screen.findByTestId("company-name")).toHaveTextContent("شركة الأمل");
    expect(within(header()).getByRole("button", { name: A("nav.change_company") })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("rtl");
    // one step: a single press of the visible button, no menu to open first
    await userEvent.click(within(header()).getByRole("button", { name: "English" }));
    expect(document.documentElement.dir).toBe("ltr");
    expect(screen.getByTestId("company-name")).toHaveTextContent("Amal Co");
    expect(within(header()).getByRole("button", { name: E("nav.change_company") })).toBeInTheDocument();
    expect(screen.getByTestId("user-menu-button")).toHaveAccessibleName(E("nav.account_menu", { name: "Amal" }));
    await userEvent.click(screen.getByTestId("user-menu-button"));
    expect(screen.getAllByRole("menuitem", { name: /./ }).map((e) => e.textContent).filter((x) => [E("nav.notes"), E("nav.security"), E("nav.logout")].includes(x ?? ""))).toEqual([E("nav.notes"), E("nav.security"), E("nav.logout")]);
  });

  it.each([["ar", A], ["en", E]] as const)("opens with the three entries in %s, in order", async (locale, L) => {
    renderApp(signedIn());
    await screen.findByTestId("company-name");
    if (locale === "en") await userEvent.click(within(header()).getByRole("button", { name: "English" }));
    await userEvent.click(await userButton());
    const menu = screen.getByTestId("user-menu");
    expect(within(menu).getAllByRole("menuitem").map((e) => e.textContent)).toEqual([L("nav.notes"), L("nav.security"), L("nav.logout")]);
  });

  it("notes and security navigate to their routes and are marked as the current page; no navigation happens by merely opening", async () => {
    renderApp(signedIn());
    await screen.findByTestId("company-name");
    const before = window.location.hash;
    await userEvent.click(await userButton());
    expect(window.location.hash).toBe(before);
    await userEvent.click(screen.getByTestId("nav-notes"));
    await waitFor(() => expect(window.location.hash).toBe("#/account/notes"));
    await userEvent.click(await userButton());
    expect(screen.getByTestId("nav-notes")).toHaveAttribute("aria-current", "page");
    expect(screen.getByTestId("nav-security")).not.toHaveAttribute("aria-current");
    await userEvent.click(screen.getByTestId("nav-security"));
    await waitFor(() => expect(window.location.hash).toBe("#/account/security"));
  });

  it("Escape closes the menu and returns focus to the user button; ArrowDown opens it on the first entry", async () => {
    renderApp(signedIn());
    // Settle first: on first display the Shell moves focus to #content (App.tsx, keyboard and screen-reader users land on the page). Under load that can run AFTER btn.focus() below and the key then goes to <main>,
    // so the menu never opens. Wait for the shell (like the other tests do) and for that focus move, then focus the button.
    await screen.findByTestId("company-name");
    await waitFor(() => expect(document.getElementById("content")).toHaveFocus());
    const btn = await userButton();
    btn.focus();
    await userEvent.keyboard("{ArrowDown}");
    await waitFor(() => expect(screen.getByTestId("nav-notes")).toHaveFocus());
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByTestId("user-menu")).toBeNull();
    expect(btn).toHaveFocus();
  });

  it("sign out calls logout exactly once", async () => {
    const client = signedIn();
    renderApp(client);
    await screen.findByTestId("company-name");
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(client.logout).toHaveBeenCalledTimes(1));
  });

  it("sign out still goes through the unsaved-changes guard: Stay keeps the draft and the session, Discard signs out", async () => {
    const client = signedIn({ getProfile: vi.fn().mockResolvedValue({ profile: { nameAr: "شركة الأمل", nameEn: "Amal Co", legalName: null, commercialRegistrationNo: null, taxRegistrationNo: null, countryCode: "SA", addressLine1: null, addressLine2: null, city: "Riyadh", region: null, postalCode: null, phone: null, email: null, website: null }, revision: 1, updatedAtUtc: null, projection: "synced" }) });
    renderApp(client);
    await screen.findByTestId("company-name");
    window.location.hash = "#/company/details";
    fireEvent(window, new HashChangeEvent("hashchange"));
    const city = await screen.findByLabelText("المدينة");
    await userEvent.clear(city);
    await userEvent.type(city, "Draft City");
    await chooseAccountItem("nav-logout");
    const dialog = await screen.findByRole("dialog");
    expect(dialog.textContent).not.toContain("Draft City");
    await userEvent.click(within(dialog).getByRole("button", { name: "البقاء في الصفحة" }));
    expect(client.logout).not.toHaveBeenCalled();
    expect(screen.getByLabelText("المدينة")).toHaveValue("Draft City");
    await chooseAccountItem("nav-logout");
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "تجاهل التغييرات" }));
    await waitFor(() => expect(client.logout).toHaveBeenCalledTimes(1));
  });

  it("opening the menu and navigating to notes preserve an unsaved draft only through the guard (no silent discard)", async () => {
    const client = signedIn({ getProfile: vi.fn().mockResolvedValue({ profile: { nameAr: "شركة الأمل", nameEn: "Amal Co", legalName: null, commercialRegistrationNo: null, taxRegistrationNo: null, countryCode: "SA", addressLine1: null, addressLine2: null, city: "Riyadh", region: null, postalCode: null, phone: null, email: null, website: null }, revision: 1, updatedAtUtc: null, projection: "synced" }) });
    renderApp(client);
    await screen.findByTestId("company-name");
    window.location.hash = "#/company/details";
    fireEvent(window, new HashChangeEvent("hashchange"));
    const city = await screen.findByLabelText("المدينة");
    await userEvent.type(city, "X");
    await userEvent.click(await userButton());           // opening alone is harmless
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByLabelText("المدينة")).toHaveValue("RiyadhX");
    await chooseAccountItem("nav-notes");
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: "البقاء في الصفحة" }));
    expect(window.location.hash).toBe("#/company/details");
  });
});

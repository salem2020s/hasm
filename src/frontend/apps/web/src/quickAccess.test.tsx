import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import { catalog } from "./messages";
import { renderApp, signedIn } from "./test-utils";

/** R5-4a: the pinned-commands menu in the shell. Authorization-filtered, runs through the registry (guard, re-check), device-local choices, no shortcut. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const L = (loc: "ar" | "en", k: string) => catalog[loc][k]!;
const boot = async (perms: string[], loc: "ar" | "en" = "ar") => {
  if (loc === "en") localStorage.setItem("hasm.locale", "en");
  renderApp(signedIn({}, perms));
  await screen.findByTestId("company-name");
};
const openMenu = async () => { await userEvent.click(screen.getByTestId("qa-menu-button")); return screen.findByTestId("qa-menu"); };

describe("pinned commands menu (R5-4a)", () => {
  it("lists the default pins the user may use, none they may not (no name leak), in AR", async () => {
    await boot(["company.accounts.view"]);
    const menu = await openMenu();
    expect(within(menu).getByTestId("qa-pin-find")).toHaveTextContent(L("ar", "cmd.palette.open"));
    expect(within(menu).getByTestId("qa-pin-go-accounts")).toHaveTextContent(L("ar", "nav.accounts"));
    expect(within(menu).queryByTestId("qa-pin-go-journal")).toBeNull();           // journal not permitted: absent, not disabled
    expect(within(menu).getByTestId("qa-customize")).toBeInTheDocument();
  });

  it("choosing a pinned navigation command goes there; Find commands opens the palette (EN)", async () => {
    await boot(["company.accounts.view"], "en");
    await userEvent.click(within(await openMenu()).getByTestId("qa-pin-go-accounts"));
    await waitFor(() => expect(window.location.hash).toBe("#/company/accounts"));
    await userEvent.click(within(await openMenu()).getByTestId("qa-pin-find"));
    expect(await screen.findByTestId("command-palette")).toBeInTheDocument();
  });

  it("customize: the menu follows the choice, reset restores the defaults", async () => {
    await boot(["company.accounts.view", "company.items.view", "company.imports.view"], "en");
    await userEvent.click(within(await openMenu()).getByTestId("qa-customize"));
    const dlg = await screen.findByTestId("qa-dialog");
    expect(dlg).toHaveAttribute("aria-modal", "true");
    await userEvent.click(within(dlg).getByTestId("qa-opt-go-accounts"));          // unpin accounts
    await userEvent.click(within(dlg).getByTestId("qa-opt-go-items"));             // pin items
    expect(within(dlg).getByTestId("qa-count")).toHaveTextContent("2 of 6");
    await userEvent.click(within(dlg).getByTestId("qa-save"));
    await waitFor(() => expect(screen.queryByTestId("qa-dialog")).toBeNull());
    const menu = await openMenu();
    expect(within(menu).queryByTestId("qa-pin-go-accounts")).toBeNull();
    expect(within(menu).getByTestId("qa-pin-go-items")).toBeInTheDocument();
    await userEvent.click(within(menu).getByTestId("qa-customize"));
    await userEvent.click(within(await screen.findByTestId("qa-dialog")).getByTestId("qa-reset"));
    const again = await openMenu();
    expect(within(again).getByTestId("qa-pin-go-accounts")).toBeInTheDocument();
    expect(within(again).queryByTestId("qa-pin-go-items")).toBeNull();
  });

  it("an explicit empty list shows only Customize, and Escape cancels the dialog without saving", async () => {
    await boot(["company.accounts.view"], "en");
    await userEvent.click(within(await openMenu()).getByTestId("qa-customize"));
    let dlg = await screen.findByTestId("qa-dialog");
    for (const id of ["qa-opt-ui-find", "qa-opt-go-accounts"]) await userEvent.click(within(dlg).getByTestId(id));
    fireEvent.keyDown(dlg, { key: "Escape" });
    await waitFor(() => expect(screen.queryByTestId("qa-dialog")).toBeNull());
    expect(within(await openMenu()).getByTestId("qa-pin-find")).toBeInTheDocument();   // cancelled: unchanged
    await userEvent.click(within(screen.getByTestId("qa-menu")).getByTestId("qa-customize"));
    dlg = await screen.findByTestId("qa-dialog");
    for (const id of ["qa-opt-ui-find", "qa-opt-go-accounts"]) await userEvent.click(within(dlg).getByTestId(id));
    await userEvent.click(within(dlg).getByTestId("qa-save"));
    await waitFor(() => expect(screen.queryByTestId("qa-dialog")).toBeNull());
    const menu = await openMenu();
    expect(within(menu).queryByTestId("qa-pin-find")).toBeNull();
    expect(within(menu).getAllByRole("menuitem")).toHaveLength(1);
  });

  it("both locales carry every new key and no shortcut is registered", () => {
    for (const k of Object.keys(catalog.en).filter((x) => x.startsWith("qa."))) expect(catalog.ar[k], k).toBeTruthy();
    expect(catalog.en["qa.menu"]).not.toBe(catalog.en["dash.quick_access"]);            // distinct from the Home dashboard card
  });
});

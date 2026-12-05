import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { App } from "./App";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-4a: pinned commands. Shown first in the Command Palette, chosen in a dialog opened from it; device-local, authorization-filtered, no shortcut, runs through the registry. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const L = (loc: "ar" | "en", k: string) => catalog[loc][k]!;
const boot = async (perms: string[], loc: "ar" | "en" = "ar") => {
  if (loc === "en") localStorage.setItem("hasm.locale", "en");
  const prefs = createMemoryPreferenceStore();
  render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={signedIn({}, perms)} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
};
const openPalette = async () => {
  await userEvent.click(screen.getByTestId("view-menu-button"));
  await userEvent.click(await screen.findByTestId("view-menu-find-commands"));
  return screen.findByTestId("command-palette");
};
const options = () => within(screen.getByTestId("command-palette-list")).getAllByRole("option").map((o) => o.getAttribute("data-testid"));

describe("pinned commands (R5-4a)", () => {
  it("default pins come first and are marked; an unauthorized pin is absent, not disabled (AR)", async () => {
    await boot(["company.accounts.view", "company.items.view"]);
    await openPalette();
    expect(options()[0]).toBe("palette-go.accounts");                                 // journal is pinned but not permitted: absent
    expect(screen.getByTestId("palette-go.accounts")).toHaveTextContent(L("ar", "qa.pinned_in").replace("{group}", L("ar", "cmd.menu.go")));
    expect(screen.queryByTestId("palette-go.journal")).toBeNull();
    expect(screen.getByTestId("palette-go.items")).not.toHaveTextContent("·");        // not pinned: plain group label
  });

  it("customize from the palette: choices apply at once, the palette order follows, reset restores the defaults (EN)", async () => {
    await boot(["company.accounts.view", "company.items.view"], "en");
    await openPalette();
    await userEvent.click(screen.getByTestId("command-palette-customize"));
    expect(screen.queryByTestId("command-palette")).toBeNull();                       // the palette closed first
    const dlg = await screen.findByTestId("qa-dialog");
    expect(dlg).toHaveAttribute("aria-modal", "true");
    await userEvent.click(within(dlg).getByTestId("qa-opt-go-accounts"));              // unpin accounts
    await userEvent.click(within(dlg).getByTestId("qa-opt-go-items"));                 // pin items
    expect(within(dlg).getByTestId("qa-count")).toHaveTextContent("1 of 6");
    await userEvent.click(within(dlg).getByTestId("qa-save"));
    await waitFor(() => expect(screen.queryByTestId("qa-dialog")).toBeNull());
    await openPalette();
    expect(options()[0]).toBe("palette-go.items");
    await userEvent.click(screen.getByTestId("command-palette-customize"));
    await userEvent.click(within(await screen.findByTestId("qa-dialog")).getByTestId("qa-reset"));
    await openPalette();
    expect(options()[0]).toBe("palette-go.accounts");
  });

  it("a pinned command runs through the registry like any other (navigates)", async () => {
    await boot(["company.accounts.view"], "en");
    await openPalette();
    await userEvent.click(screen.getByTestId("palette-go.accounts"));
    await waitFor(() => expect(window.location.hash).toBe("#/company/accounts"));
  });

  it("Escape cancels the dialog without saving; an explicit empty list is kept", async () => {
    await boot(["company.accounts.view"], "en");
    await openPalette();
    await userEvent.click(screen.getByTestId("command-palette-customize"));
    let dlg = await screen.findByTestId("qa-dialog");
    await userEvent.click(within(dlg).getByTestId("qa-opt-go-accounts"));
    fireEvent.keyDown(dlg, { key: "Escape" });
    await waitFor(() => expect(screen.queryByTestId("qa-dialog")).toBeNull());
    await openPalette();
    expect(screen.getByTestId("palette-go.accounts")).toHaveTextContent("·");           // unchanged: still pinned
    await userEvent.click(screen.getByTestId("command-palette-customize"));
    dlg = await screen.findByTestId("qa-dialog");
    await userEvent.click(within(dlg).getByTestId("qa-opt-go-accounts"));
    await userEvent.click(within(dlg).getByTestId("qa-save"));
    await waitFor(() => expect(screen.queryByTestId("qa-dialog")).toBeNull());
    await openPalette();
    expect(screen.getByTestId("palette-go.accounts")).not.toHaveTextContent("·");
  });

  it("both locales carry every new key; the label differs from the Home dashboard card", () => {
    for (const k of Object.keys(catalog.en).filter((x) => x.startsWith("qa."))) expect(catalog.ar[k], k).toBeTruthy();
    expect(catalog.en["qa.customize"]).not.toBe(catalog.en["dash.quick_access"]);
  });
});

import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { App } from "./App";
import { PinnedCommandsDialog } from "./PinnedCommandsDialog";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-4a: pinned commands. Shown first in the Command Palette, chosen in a dialog opened from it; device-local, authorization-filtered, no shortcut, runs through the registry. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const L = (loc: "ar" | "en", k: string) => catalog[loc][k]!;
const boot = async (perms: string[], loc: "ar" | "en" = "ar", initial: Record<string, unknown> = {}) => {
  if (loc === "en") localStorage.setItem("hasm.locale", "en");
  const prefs = createMemoryPreferenceStore(initial);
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
    await userEvent.click(screen.getByTestId("quick-access-button"));
    expect(screen.getByTestId("quick-access-go-accounts")).toBeVisible();
    expect(screen.queryByTestId("quick-access-go-journal")).toBeNull();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByTestId("quick-access-button")).toHaveFocus();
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

  it("the dialog offers only commands available now (no View commands without their surface, none the user may not use)", async () => {
    await boot(["company.accounts.view", "company.items.view"], "en");
    await openPalette();
    await userEvent.click(screen.getByTestId("command-palette-customize"));
    const dlg = await screen.findByTestId("qa-dialog");
    expect(within(dlg).getByTestId("qa-opt-go-accounts")).toBeInTheDocument();
    expect(within(dlg).getByTestId("qa-opt-go-items")).toBeInTheDocument();
    expect(within(dlg).queryByTestId("qa-opt-go-journal")).toBeNull();                 // not permitted
    expect(within(dlg).queryByTestId("qa-opt-view-calculator")).toBeNull();            // listed but unavailable: no such surface in the palette
    expect(within(dlg).queryByTestId("qa-opt-go-warehouses")).toBeNull();
  });

  it("a stale pinned id (a command that no longer exists) degrades safely: the palette still works and does not show it", async () => {
    await boot(["company.accounts.view"], "en", { "workspace.quickAccess": { v: 1, ids: ["go.removed-screen", "go.accounts"] } });
    await openPalette();
    expect(options()[0]).toBe("palette-go.accounts");
    expect(screen.queryByTestId("palette-go.removed-screen")).toBeNull();
  });

  it("both locales carry every new key; the label differs from the Home dashboard card", () => {
    for (const k of Object.keys(catalog.en).filter((x) => x.startsWith("qa."))) expect(catalog.ar[k], k).toBeTruthy();
    expect(catalog.en["qa.customize"]).not.toBe(catalog.en["dash.quick_access"]);
  });
});

describe("pinned commands dialog (R5-4a review)", () => {
  const cands = [{ id: "go.accounts", label: "Chart of accounts" }, { id: "go.items", label: "Items" }];
  const mount = (over: Partial<Parameters<typeof PinnedCommandsDialog>[0]> = {}) => {
    const prefs = createMemoryPreferenceStore();
    const saved: string[][] = [];
    render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}>
      <div className="app-shell" data-testid="shell"><button type="button">behind</button></div>
      <PinnedCommandsDialog candidates={cands} initial={["go.accounts"]} known={new Set(["go.accounts", "go.items", "go.hidden-elsewhere"])} onSave={(ids) => saved.push(ids)} onReset={() => {}} onCancel={() => saved.push(["cancel"])} returnFocus={() => null} {...over} />
    </PreferenceStoreProvider></I18nProvider>);
    return saved;
  };

  it("traps Tab and Shift+Tab inside the dialog, makes the page behind inert, and Escape cancels", async () => {
    const saved = mount();
    const dlg = screen.getByTestId("qa-dialog");
    expect(screen.getByTestId("shell")).toHaveAttribute("inert");
    const buttons = within(dlg).getAllByRole("button");
    const last = buttons[buttons.length - 1]!;
    expect(within(dlg).getAllByRole("checkbox")[0]).toHaveFocus();
    last.focus();
    await userEvent.tab();
    expect(within(dlg).getAllByRole("checkbox")[0]).toHaveFocus();                    // wrapped to the first control
    await userEvent.tab({ shift: true });
    expect(last).toHaveFocus();                                                      // and back to the last
    fireEvent.keyDown(last, { key: "Escape" });
    expect(saved).toEqual([["cancel"]]);
  });

  it("keeps a pin that is hidden in this company when saving, without showing or counting it", async () => {
    const saved = mount({ initial: ["go.hidden-elsewhere", "go.accounts"] });
    expect(screen.getByTestId("qa-count")).toHaveTextContent(/1.*6/);                 // only the visible pin is counted
    await userEvent.click(screen.getByTestId("qa-opt-go-items"));
    await userEvent.click(screen.getByTestId("qa-save"));
    expect(saved).toEqual([["go.accounts", "go.items", "go.hidden-elsewhere"]]);
  });

  it("six hidden pins do not strand the user: every visible command can still be ticked up to six, and the hidden ones survive the save", async () => {
    const hid = ["go.h1", "go.h2", "go.h3", "go.h4", "go.h5", "go.h6"];
    const many = Array.from({ length: 7 }, (_, i) => ({ id: `go.v${i}`, label: `Screen ${i}` }));
    const saved = mount({ candidates: many, initial: hid, known: new Set([...hid, ...many.map((m) => m.id)]) });
    expect(screen.getByTestId("qa-count")).toHaveTextContent(/0.*6/);
    expect(screen.getByTestId("qa-opt-go-v0")).not.toBeDisabled();                    // nothing visible is ticked, nothing is disabled
    for (let i = 0; i < 6; i++) await userEvent.click(screen.getByTestId(`qa-opt-go-v${i}`));
    expect(screen.getByTestId("qa-count")).toHaveTextContent(/6.*6/);
    expect(screen.getByTestId("qa-opt-go-v6")).toBeDisabled();                         // the visible cap still holds
    await userEvent.click(screen.getByTestId("qa-save"));
    expect(saved[0]).toEqual(["go.v0", "go.v1", "go.v2", "go.v3", "go.v4", "go.v5", ...hid]);
  });

  it("drops a stale pin (a command that no longer exists) on save, and it never takes a cap slot", async () => {
    const saved = mount({ initial: ["go.removed-screen", "go.hidden-elsewhere", "go.accounts"] });
    expect(screen.getByTestId("qa-count")).toHaveTextContent(/1.*6/);                // neither the stale nor the hidden one is counted
    await userEvent.click(screen.getByTestId("qa-save"));
    expect(saved).toEqual([["go.accounts", "go.hidden-elsewhere"]]);
  });
});

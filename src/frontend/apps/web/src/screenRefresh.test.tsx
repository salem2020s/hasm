import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { vi, beforeEach, describe, expect, it } from "vitest";
import { App } from "./App";
import { SCREEN_COMMANDS, createCommandRegistry, executeCommand, listCommands, registerScreenAction, screenCapabilities, screenViewPorts } from "./commands";
import { makeCtx, makePorts } from "./commands/testKit";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-3b: the "Refresh this list" command binds to the mounted list screen's own reload. Available only while a screen registered it; no permission of its own; reload only. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

describe("screen binding (pure)", () => {
  it("a handler is advertised while registered; an older cleanup never removes a newer handler", () => {
    expect(screenCapabilities()).toEqual([]);
    const a = vi.fn(), b = vi.fn();
    const offA = registerScreenAction("refresh", a);
    expect(screenCapabilities()).toEqual(["view.refresh"]);
    const offB = registerScreenAction("refresh", b);
    offA();                                                           // the previous screen unmounts after the next one mounted
    expect(screenCapabilities()).toEqual(["view.refresh"]);
    screenViewPorts().refresh!();
    expect(b).toHaveBeenCalledTimes(1); expect(a).not.toHaveBeenCalled();
    offB();
    expect(screenCapabilities()).toEqual([]);
    expect(screenViewPorts().refresh).toBeUndefined();
  });
});

describe("view.refresh command", () => {
  const registry = createCommandRegistry([...SCREEN_COMMANDS], catalog);
  it("is unavailable without a registered screen (absent from listings, refused when run) and runs the handler once with one", () => {
    const none = makeCtx({});
    expect(listCommands(registry, none).find((c) => c.id === "view.refresh")?.available).toBe(false);
    const p = makePorts("now");
    expect(executeCommand(registry, "view.refresh", none, { ...p.ports, view: {} }).kind).toBe("refused-stale");
    const run = vi.fn();
    const withScreen = makeCtx({ caps: ["view.refresh"] });
    expect(listCommands(registry, withScreen).find((c) => c.id === "view.refresh")?.available).toBe(true);
    expect(executeCommand(registry, "view.refresh", withScreen, { ...p.ports, view: { refresh: run } }).kind).toBe("executed");
    expect(run).toHaveBeenCalledTimes(1);
    expect(p.navigated).toEqual([]);                                 // it never navigates
  });
  it("labels exist in both languages", () => {
    for (const k of ["cmd.view.refresh", "cmd.alias.reload"]) { expect(catalog.ar[k]).toBeTruthy(); expect(catalog.en[k]).toBeTruthy(); }
  });
  it("refuses a refresh selected from a previous list route", () => {
    const run = vi.fn();
    const current = makeCtx({ caps: ["view.refresh"], route: "/company/imports" });
    const p = makePorts("now");
    const result = executeCommand(registry, "view.refresh", current, { ...p.ports, view: { refresh: run } }, {
      presentedFor: { companyId: current.company.id, epoch: current.session.epoch, route: "/company/parties" },
    });
    expect(result).toMatchObject({ kind: "refused-stale", reason: "context-changed" });
    expect(run).not.toHaveBeenCalled();
  });
});

describe("in the shell (Parties list)", () => {
  const caps = { view: true, create: false, update: false, submit: false, configure: false };
  const boot = async (perms: string[], loc: "ar" | "en", extra: Record<string, unknown> = {}) => {
    localStorage.setItem("hasm.locale", loc);
    const prefs = createMemoryPreferenceStore();
    const listParties = vi.fn().mockResolvedValue({ parties: [], total: 0 });
    const client = signedIn({ getPartyCapabilities: vi.fn().mockResolvedValue(caps), listParties, ...extra }, perms);
    render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={client} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
    await screen.findByTestId("view-menu-button");
    return listParties;
  };
  const openPalette = async () => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId("view-menu-find-commands")); return screen.findByTestId("command-palette-input"); };
  const go = (hash: string) => { window.location.hash = hash; window.dispatchEvent(new HashChangeEvent("hashchange")); };

  it.each(["ar", "en"] as const)("on the list the palette offers Refresh and running it reloads the list once more; not offered on the dashboard (%s)", async (loc) => {
    const list = await boot(["company.parties.view"], loc);
    let input = await openPalette();
    await userEvent.type(input, catalog[loc]["cmd.view.refresh"]!);
    expect(screen.queryByTestId("palette-view.refresh")).toBeNull();                 // dashboard: no list screen mounted
    await userEvent.keyboard("{Escape}");
    go("#/company/parties");
    await waitFor(() => expect(list).toHaveBeenCalledTimes(1));
    await screen.findByTestId("pty-toolbar");
    input = await openPalette();
    await userEvent.type(input, catalog[loc]["cmd.view.refresh"]!);
    await userEvent.click(await screen.findByTestId("palette-view.refresh"));
    await waitFor(() => expect(list).toHaveBeenCalledTimes(2));
    await waitFor(() => expect(screen.getByTestId("view-menu-button")).toHaveFocus());
  });

  it("a user without the screen's permission has no list mounted, so no Refresh command (AR)", async () => {
    const list = await boot(["company.accounts.view"], "ar");
    go("#/company/parties");
    await screen.findByTestId("forbidden");
    const input = await openPalette();
    await userEvent.type(input, catalog.ar["cmd.view.refresh"]!);
    expect(screen.queryByTestId("palette-view.refresh")).toBeNull();
    expect(list).not.toHaveBeenCalled();
  });

  it.each(["ar", "en"] as const)("New opens the existing editor only while creation is available (%s)", async (loc) => {
    await boot(["company.parties.view", "company.parties.create"], loc, {
      getPartyCapabilities: vi.fn().mockResolvedValue({ ...caps, create: true }),
    });
    go("#/company/parties");
    await screen.findByTestId("pty-toolbar");
    const input = await openPalette();
    await userEvent.type(input, catalog[loc]["cmd.view.create"]!);
    await userEvent.click(await screen.findByTestId("palette-view.create"));
    await waitFor(() => expect(document.getElementById("pty-code")).toBeInTheDocument());
    expect(screenCapabilities()).not.toContain("view.create");
  });

  it("leaving the list removes the command", async () => {
    await boot(["company.parties.view", "company.accounts.view"], "en");
    go("#/company/parties");
    await screen.findByTestId("pty-toolbar");
    expect(screenCapabilities()).toEqual(["view.refresh"]);
    go("#/");   // the dashboard has no list screen (the chart of accounts registers Refresh itself since D-439)
    await waitFor(() => expect(screenCapabilities()).toEqual([]));
  });
});

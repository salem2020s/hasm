import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { beforeEach, describe, expect, it } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/** R5-3c: the Command Palette finds the other sidebar screens by name (navigation commands over existing routes), only for users who may open them. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const boot = async (perms: string[], loc: "ar" | "en") => {
  localStorage.setItem("hasm.locale", loc);
  const prefs = createMemoryPreferenceStore();
  render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={signedIn({}, perms)} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
  await userEvent.click(screen.getByTestId("view-menu-button"));
  await userEvent.click(await screen.findByTestId("view-menu-find-commands"));
  return screen.findByTestId("command-palette-input");
};

describe("palette finds sidebar screens (R5-3c)", () => {
  it.each(["ar", "en"] as const)("a permitted screen is found by its sidebar label and opened (%s)", async (loc) => {
    const input = await boot(["company.currencies.view", "company.tax.view"], loc);
    const label = catalog[loc]["nav.currencies"]!;
    await userEvent.type(input, label);
    expect(await screen.findByTestId("palette-go.currencies")).toHaveTextContent(label);
    expect(screen.queryByTestId("palette-go.taxes")).toBeNull();                      // not matching the typed name
    await userEvent.keyboard("{Enter}");
    await waitFor(() => expect(window.location.hash).toBe("#/company/currencies"));
  });

  it("a screen the user may not open is neither listed nor matched (no name leak), in AR", async () => {
    const input = await boot(["company.tax.view"], "ar");
    expect(screen.queryByTestId("palette-go.currencies")).toBeNull();
    expect(screen.getByTestId("palette-go.taxes")).toBeInTheDocument();
    await userEvent.type(input, catalog.ar["nav.currencies"]!);
    expect(screen.queryByTestId("palette-go.currencies")).toBeNull();
    expect(screen.getByTestId("command-palette-status")).toHaveTextContent(catalog.ar["cmd.palette.none"]!);
  });
});

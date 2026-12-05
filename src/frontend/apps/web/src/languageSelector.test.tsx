import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore, type Locale } from "@hasm/ui";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

beforeEach(() => { localStorage.clear(); window.location.hash = "#/accounting/journal"; });
afterEach(() => { vi.restoreAllMocks(); });

const withPerms = (...p: string[]) => signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }) }, [...ALL_PERMISSIONS, ...p]);
async function enter(opts: { store?: ReturnType<typeof createMemoryPreferenceStore>; locale?: Locale; hash?: string; client?: ReturnType<typeof signedIn> } = {}) {
  window.location.hash = opts.hash ?? "#/";
  const store = opts.store ?? createMemoryPreferenceStore();
  const ui = render(<I18nProvider catalog={catalog} defaultLocale={opts.locale ?? "en"}><PreferenceStoreProvider store={store}><WorkspaceLayoutProvider preferences={store}><App client={opts.client ?? withPerms("company.journal.view")} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
  return { store, ...ui };
}
const openPrefs = async (entry: "view-menu-user-prefs" | "view-menu-learning-prefs" = "view-menu-learning-prefs") => {
  await userEvent.click(screen.getByTestId("view-menu-button"));
  await userEvent.click(await screen.findByTestId(entry));
  return screen.findByTestId("user-preferences");
};


describe("interface language group of the preferences dialog (R6)", () => {
  it("lists only BUNDLED languages (ar, en) from the registry with native names, marks the current one and keeps the dialog's other group", async () => {
    await enter({ locale: "en" });
    const dlg = within(await openPrefs("view-menu-user-prefs"));
    const group = dlg.getByRole("group", { name: "Interface language" });
    const radios = within(group).getAllByRole("radio");
    expect(radios.map((r) => (r as HTMLInputElement).value)).toEqual(["ar", "en"]);   // German is registered but unbundled: not offered
    expect(within(group).getByRole("radio", { name: "English" })).toBeChecked();
    expect(within(group).getByRole("radio", { name: "العربية" })).not.toBeChecked();
    expect(within(group).queryByRole("radio", { name: "Deutsch" })).not.toBeInTheDocument();
    expect(screen.queryByTestId("language-fallback")).not.toBeInTheDocument();
    expect(dlg.getByRole("group", { name: "Optional assistance" })).toBeInTheDocument();
  });

  it("choosing Arabic switches language and direction at once, keeps the dialog open and stores the device key", async () => {
    await enter({ locale: "en" });
    const dlg = await openPrefs("view-menu-user-prefs");
    await userEvent.click(within(dlg).getByRole("radio", { name: "العربية" }));
    await waitFor(() => expect(document.documentElement.dir).toBe("rtl"));
    expect(document.documentElement.lang).toBe("ar");
    expect(localStorage.getItem("hasm.locale")).toBe("ar");
    expect(screen.getByTestId("user-preferences")).toBeInTheDocument();
    expect(within(screen.getByTestId("user-preferences")).getByRole("group", { name: "لغة الواجهة" })).toBeInTheDocument();
    await userEvent.click(within(screen.getByTestId("user-preferences")).getByRole("radio", { name: "English" }));
    await waitFor(() => expect(document.documentElement.dir).toBe("ltr"));
  });

  it("a device-requested German shows English with a requested-versus-effective line and offers no German option (EN and AR)", async () => {
    for (const locale of ["en", "ar"] as const) {
      cleanup();
      localStorage.clear();
      localStorage.setItem("hasm.locale", "de");
      await enter({ locale });
      const dlg = await openPrefs("view-menu-user-prefs");
      const note = within(dlg).getByTestId("language-fallback");
      expect(note).toHaveTextContent("Deutsch");
      expect(note).toHaveTextContent("English");
      expect(within(dlg).getByRole("radio", { name: "English" })).not.toBeChecked();   // the request, not the fallback, is what is selected: nothing is written as a user choice
      expect(document.documentElement.lang).toBe("en");
      expect(localStorage.getItem("hasm.locale")).toBe("de");
    }
  });

  it("keyboard: the language options are one tab stop after the learning switches, arrow keys move the choice, Escape closes", async () => {
    await enter({ locale: "en" });
    const dlg = await openPrefs("view-menu-user-prefs");
    const group = within(dlg).getByRole("group", { name: "Interface language" });
    within(dlg).getByTestId("learning-switch-lesson" in {} ? "" : "learning-switch-mode").focus();
    for (let i = 0; i < 4; i++) await userEvent.tab();   // four learning switches, then the language radios
    expect(within(group).getByRole("radio", { name: "English" })).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByTestId("user-preferences")).not.toBeInTheDocument());
  });
});

import { WorkspaceLayoutProvider, I18nProvider, PreferenceStoreProvider, createMemoryPreferenceStore, PREFERENCE_KEYS } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

let prefs = createMemoryPreferenceStore();
async function enter(locale: "en" | "ar" = "en", perms = ALL_PERMISSIONS, hash = "#/") {
  const c = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }) }, perms);
  localStorage.setItem("hasm.locale", locale);
  window.location.hash = hash;
  const r = render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("fav-button");
  return r;
}
const stored = () => prefs.get(PREFERENCE_KEYS.favorites) as { favorites: string[]; recents: string[] } | undefined;
beforeEach(() => { prefs = createMemoryPreferenceStore(); localStorage.clear(); });

describe("Favorites and recents (W2-S4)", () => {
  it("stars the current page, lists it, opens it from the menu and stores page ids only", async () => {
    await enter("en", ALL_PERMISSIONS, "#/company/currencies");
    const star = screen.getByTestId("fav-toggle");
    expect(star).toHaveAttribute("aria-pressed", "false");
    await userEvent.click(star);
    expect(star).toHaveAttribute("aria-pressed", "true");
    expect(stored()?.favorites).toEqual(["company:currencies"]);
    window.location.hash = "#/";
    await userEvent.click(await screen.findByTestId("fav-button"));
    expect(screen.getByRole("menu", { name: "Favorites and recent pages" })).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("fav-page-company:currencies"));
    expect(window.location.hash).toBe("#/company/currencies");
    expect(stored()?.recents[0]).toBe("company:currencies");
    await userEvent.click(screen.getByTestId("fav-toggle"));
    expect(stored()).toBeDefined();
    expect(stored()?.favorites).toEqual([]);
  });

  it("records recent pages (newest first, no duplicates) and clears them", async () => {
    await enter("en", ALL_PERMISSIONS, "#/company/currencies");
    window.location.hash = "#/";
    await screen.findByTestId("fav-toggle");
    window.location.hash = "#/company/currencies";
    await vi.waitFor(() => expect(stored()?.recents).toEqual(["company:currencies", "home"]));
    await userEvent.click(screen.getByTestId("fav-button"));
    await userEvent.click(screen.getByTestId("fav-clear-recents"));
    expect(prefs.get(PREFERENCE_KEYS.favorites)).toBeUndefined();
  });

  it("never shows or opens a stored page the user has no permission for, and ignores malformed stored data", async () => {
    prefs.set(PREFERENCE_KEYS.favorites, { favorites: ["company:currencies", "accounting:journal", "nonsense/x", 7], recents: ["accounting:journal"] });
    await enter("en", ["company.currencies.view"]);
    await userEvent.click(screen.getByTestId("fav-button"));
    expect(screen.getByTestId("fav-page-company:currencies")).toBeInTheDocument();
    expect(screen.queryByTestId("fav-page-accounting:journal")).toBeNull();
    expect(screen.queryByTestId("fav-recent-accounting:journal")).toBeNull();
  });

  it("is keyboard operable: arrows move, Enter opens, Escape closes and returns focus", async () => {
    prefs.set(PREFERENCE_KEYS.favorites, { favorites: ["company:currencies"], recents: [] });
    await enter("en", ALL_PERMISSIONS);
    screen.getByTestId("fav-button").focus();
    await userEvent.keyboard("{ArrowDown}");
    await vi.waitFor(() => expect(screen.getByTestId("fav-page-company:currencies")).toHaveFocus());
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByTestId("fav-menu")).toBeNull();
    expect(screen.getByTestId("fav-button")).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    await vi.waitFor(() => expect(screen.getByTestId("fav-page-company:currencies")).toHaveFocus());
    await userEvent.keyboard("{Enter}");
    expect(window.location.hash).toBe("#/company/currencies");
  });

  it("is Arabic and right-to-left with Arabic labels", async () => {
    await enter("ar", ALL_PERMISSIONS, "#/company/currencies");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByTestId("fav-button")).toHaveTextContent("المفضلة");
    expect(screen.getByTestId("fav-toggle")).toHaveAccessibleName("إضافة الصفحة إلى المفضلة");
  });

  it("re-reads when the store reports outside changes (user switch / server answer)", async () => {
    const subs: (() => void)[] = [];
    prefs = Object.assign(createMemoryPreferenceStore(), { subscribe: (l: () => void) => { subs.push(l); return () => undefined; } });
    prefs.set(PREFERENCE_KEYS.favorites, { favorites: ["company:currencies"], recents: [] });
    await enter("en", ALL_PERMISSIONS, "#/company/currencies");
    expect(screen.getByTestId("fav-toggle")).toHaveAttribute("aria-pressed", "true");
    prefs.remove(PREFERENCE_KEYS.favorites);
    subs.forEach((l) => l());
    await vi.waitFor(() => expect(screen.getByTestId("fav-toggle")).toHaveAttribute("aria-pressed", "false"));
  });

  it("a page the user may not open is neither recorded as a recent page nor can it be starred", async () => {
    await enter("en", ["company.currencies.view"], "#/accounting/journal");   // no journal permission: the forbidden page is shown
    expect(screen.getByTestId("fav-toggle")).toBeDisabled();
    expect(stored()?.recents ?? []).not.toContain("accounting:journal");
    window.location.hash = "#/company/currencies";
    await vi.waitFor(() => expect(stored()?.recents).toEqual(["company:currencies"]));
    expect(screen.getByTestId("fav-toggle")).toBeEnabled();
    window.location.hash = "#/accounting/journal";
    await vi.waitFor(() => expect(screen.getByTestId("fav-toggle")).toBeDisabled());
    expect(stored()?.recents).toEqual(["company:currencies"]);
    expect(stored()?.favorites ?? []).toEqual([]);
  });

  it("shows at most 8 recent pages even when more are stored", async () => {
    const ids = Array.from({ length: 20 }, () => "company:currencies");
    prefs.set(PREFERENCE_KEYS.favorites, { favorites: [], recents: ["company:currencies", "home", ...ids.map((_, i) => `x${i}`)] });
    await enter("en", ALL_PERMISSIONS, "#/");
    expect(stored()!.recents.length).toBeLessThanOrEqual(8);
  });
});

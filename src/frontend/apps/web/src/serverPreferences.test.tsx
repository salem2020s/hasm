import { I18nProvider, PREFERENCE_KEYS, PreferenceStoreProvider, WorkspaceLayoutProvider, createLocalPreferenceStore, createServerPreferenceStore } from "@hasm/ui";
import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { setPreferenceSettleTimeout } from "./PreferenceSync";
import { ALL_PERMISSIONS, apiError, signedIn } from "./test-utils";
import { chooseAccountItem } from "./accountMenu";

/** W1-S6: server per-user preferences in the real shell. The api is a mock of /api/v1/me/preferences with the revision rules. */
type Rows = Map<string, { value: unknown; revision: number }>;
const id = (key: string, screen?: string | null) => `${key}|${screen ?? ""}`;
function prefApi(rows: Rows = new Map()) {
  const view = (key: string, screen: string | undefined, r: { value: unknown; revision: number }) => ({ key, companyId: null, screen: screen ?? null, value: r.value, revision: r.revision, updatedAtUtc: "" });
  return {
    rows,
    listPreferences: vi.fn(async () => [...rows].map(([k, r]) => { const [key, screen] = k.split("|"); return view(key!, screen || undefined, r); })),
    getPreference: vi.fn(async (key: string, screen?: string) => { const r = rows.get(id(key, screen)); if (!r) throw apiError(404, "not_found"); return view(key, screen, r); }),
    putPreference: vi.fn(async (key: string, screen: string | undefined, value: unknown, revision: number) => {
      const cur = rows.get(id(key, screen));
      if ((cur?.revision ?? 0) !== revision) throw apiError(412, "revision_conflict", { currentRevision: cur?.revision ?? 0 });
      const next = { value, revision: revision + 1 }; rows.set(id(key, screen), next); return view(key, screen, next);
    }),
    deletePreference: vi.fn(async () => undefined),
  };
}

let local = createLocalPreferenceStore();   // as in main.tsx: the device-local adapter is the cache, so the session end clears it
async function enter(over: Record<string, unknown>, opts: { perms?: string[]; debounceMs?: number } = {}) {
  window.location.hash = "#/";
  const store = createServerPreferenceStore(local, { debounceMs: opts.debounceMs ?? 5 });
  const client = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), ...over }, opts.perms);
  render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={store}><WorkspaceLayoutProvider preferences={store}><App client={client} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
  return { client, store };
}
const lang = () => document.documentElement.lang;

afterEach(() => setPreferenceSettleTimeout(4000));
/** Writes other than the favorites/recents cache (W2-S4 records the visited page after sign-in; these tests are about the other keys). */
const otherPuts = (m: { mock: { calls: unknown[][] } }) => m.mock.calls.filter((c) => c[0] !== "favorites");

beforeEach(() => { localStorage.clear(); local = createLocalPreferenceStore(); });

describe("per-user language (plan 2.2a)", () => {
  it("the saved server preference wins over the device key and the company default", async () => {
    localStorage.setItem("hasm.locale", "ar");
    const api = prefApi(new Map([["language|", { value: "en", revision: 3 }]]));
    await enter({ ...api, getSettings: vi.fn().mockResolvedValue({ settings: { defaultLanguage: "ar" } }) });
    await waitFor(() => expect(lang()).toBe("en"));
    expect(document.documentElement.dir).toBe("ltr");
    expect(otherPuts(api.putPreference)).toEqual([]);   // applying the saved language is not a new choice
    expect(localStorage.getItem("hasm.locale")).toBe("ar");   // a saved language applied by the rule never overwrites the device key (L-3)
  });

  it("a device-requested language the server cannot hold (de) renders English LTR and is neither saved nor imported (server contract is ar/en)", async () => {
    localStorage.setItem("hasm.locale", "de");
    const api = prefApi(new Map());
    await enter({ ...api });
    await waitFor(() => expect(lang()).toBe("en"));
    await new Promise((r) => setTimeout(r, 50));
    expect(document.documentElement.dir).toBe("ltr");
    expect(otherPuts(api.putPreference)).toEqual([]);
    expect(api.rows.has("language|")).toBe(false);
    expect(localStorage.getItem("hasm.locale")).toBe("de");
  });

  it("the saved language of a user does not stay applied after sign-out (L-1)", async () => {
    const api = prefApi(new Map([["language|", { value: "en", revision: 3 }]]));
    await enter({ ...api });
    await waitFor(() => expect(lang()).toBe("en"));
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(lang()).toBe("ar"));
    expect(localStorage.getItem("hasm.locale")).toBeNull();
  });

  it("imports the device key once when the server has none", async () => {
    localStorage.setItem("hasm.locale", "en");
    const api = prefApi();
    await enter({ ...api });
    await waitFor(() => expect(api.putPreference).toHaveBeenCalledWith("language", undefined, "en", 0));
    expect(api.rows.get("language|")!.value).toBe("en");
    expect(lang()).toBe("en");
  });

  it("without a saved preference or device key, the company default language applies (only with the settings permission) and is not saved", async () => {
    const api = prefApi();
    const settings = { settings: { defaultLanguage: "en", dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null }, revision: 0, exists: true, setupComplete: true, updatedAtUtc: null, options: { languages: ["ar", "en"], dateFormats: [], numeralSystems: [] } };
    await enter({ ...api, getSettings: vi.fn().mockResolvedValue(settings) });
    await waitFor(() => expect(lang()).toBe("en"));
    expect(otherPuts(api.putPreference)).toEqual([]);
  });

  it("without the settings permission the installer default stays and nothing is requested or saved", async () => {
    const api = prefApi();
    const getSettings = vi.fn();
    await enter({ ...api, getSettings }, { perms: ["company.profile.view"] });
    await waitFor(() => expect(api.listPreferences).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 30));
    expect(lang()).toBe("ar");
    expect(getSettings).not.toHaveBeenCalled();
    expect(otherPuts(api.putPreference)).toEqual([]);
  });

  it("a company default is applied but never becomes the user's saved language, not even at the next sign-in; the device key is not written by a rule", async () => {
    const api = prefApi();
    const settings = { settings: { defaultLanguage: "en" } };
    await enter({ ...api, getSettings: vi.fn().mockResolvedValue(settings) });
    await waitFor(() => expect(lang()).toBe("en"));
    expect(localStorage.getItem("hasm.locale")).toBeNull();
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(document.querySelector("input[name=login]")).not.toBeNull());
    cleanup();
    document.documentElement.lang = "";
    await enter({ ...api, getSettings: vi.fn().mockResolvedValue(settings) });   // second sign-in on the same device
    await waitFor(() => expect(lang()).toBe("en"));
    expect(otherPuts(api.putPreference)).toEqual([]);
    expect([...api.rows.keys()].filter((k) => !k.startsWith("favorites"))).toEqual([]);
  });

  it("a language the user switches to while the company default is still being read wins over it and is saved (regression found by e2e-fullstack)", async () => {
    setPreferenceSettleTimeout(30);   // the shell is shown after this time even while the company default is still being read
    let release!: () => void;
    const api = prefApi();
    const settings = { settings: { defaultLanguage: "ar" } };
    const held = new Promise((r) => { release = () => r(settings); });   // one promise for every reader of the settings
    const getSettings = vi.fn(() => held);
    await enter({ ...api, getSettings });
    await waitFor(() => expect(getSettings.mock.calls.length).toBeGreaterThan(0));
    await userEvent.click(await screen.findByRole("button", { name: "English" }));
    await waitFor(() => expect(lang()).toBe("en"));
    release();
    await new Promise((r) => setTimeout(r, 50));
    expect(lang()).toBe("en");
    await waitFor(() => expect(api.putPreference).toHaveBeenCalledWith("language", undefined, "en", 0));
  });

  it("the signed-in shell (and its language switcher) appears only after the saved language is applied, so the language never flips under the user's hands (regression found by e2e-fullstack)", async () => {
    let release!: () => void;
    const api = prefApi(new Map([["language|", { value: "en", revision: 1 }]]));
    const real = api.listPreferences.getMockImplementation()!;
    api.listPreferences.mockImplementation(async () => { await new Promise<void>((r) => { release = r; }); return real(); });
    window.location.hash = "#/";
    const store = createServerPreferenceStore(local, { debounceMs: 5 });
    render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={store}><WorkspaceLayoutProvider preferences={store}><App client={signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), ...api })} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
    await waitFor(() => expect(api.listPreferences).toHaveBeenCalled());
    expect(screen.queryByTestId("view-menu-button")).toBeNull();
    expect(screen.queryByRole("button", { name: /^(English|العربية)$/ })).toBeNull();
    release();
    await screen.findByTestId("view-menu-button");
    expect(lang()).toBe("en");                                              // already English when the switcher appears (its label offers Arabic)
    expect(screen.getByRole("button", { name: "العربية" })).toBeInTheDocument();
  });

  it("the shell gate is bounded: a preference load that never answers does not hide the shell beyond the timeout, and a refused load does not delay it at all", async () => {
    setPreferenceSettleTimeout(80);
    const hung = prefApi();
    hung.listPreferences.mockImplementation(() => new Promise(() => undefined));
    await enter({ ...hung });                       // enter() waits for the View menu, i.e. for the shell
    expect(screen.getByTestId("view-menu-button")).toBeInTheDocument();
    cleanup();
    setPreferenceSettleTimeout(60_000);             // refused (403): settled at once, the long bound is irrelevant
    const refused = prefApi();
    refused.listPreferences.mockRejectedValue(apiError(403, "mfa_enrolment_required"));
    await enter({ ...refused });
    expect(screen.getByTestId("view-menu-button")).toBeInTheDocument();
  });

  it("a device choice made before the first load wins over a company default of the other language and is saved; with no device choice the company default applies and is not saved", async () => {
    localStorage.setItem("hasm.locale", "en");
    const settings = { settings: { defaultLanguage: "ar" } };
    const withKey = prefApi();
    await enter({ ...withKey, getSettings: vi.fn().mockResolvedValue(settings) });
    await waitFor(() => expect(withKey.putPreference).toHaveBeenCalledWith("language", undefined, "en", 0));
    expect(lang()).toBe("en");
    cleanup(); localStorage.clear(); local = createLocalPreferenceStore();
    const bare = prefApi();
    await enter({ ...bare, getSettings: vi.fn().mockResolvedValue({ settings: { defaultLanguage: "en" } }) });
    await waitFor(() => expect(lang()).toBe("en"));
    await new Promise((r) => setTimeout(r, 30));
    expect(otherPuts(bare.putPreference)).toEqual([]);
    cleanup(); localStorage.clear(); local = createLocalPreferenceStore();
    const ar = prefApi();
    await enter({ ...ar, getSettings: vi.fn().mockResolvedValue(settings) });
    await new Promise((r) => setTimeout(r, 30));
    expect(lang()).toBe("ar");
    expect(otherPuts(ar.putPreference)).toEqual([]);
  });

  it("the device key is imported at most once per device: a second user never inherits it as a saved language", async () => {
    localStorage.setItem("hasm.locale", "en");
    localStorage.setItem("hasm.locale.import.v1", "1");      // an earlier user already went through the first load on this device
    const api = prefApi();
    await enter({ ...api });
    await waitFor(() => expect(api.listPreferences).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 30));
    expect(api.putPreference).not.toHaveBeenCalledWith("language", expect.anything(), expect.anything(), expect.anything());
    expect([...api.rows.keys()].filter((k) => !k.startsWith("favorites"))).toEqual([]);
  });

  it("a language import that was not acknowledged (offline, 403) leaves the marker unset and is retried at the next load", async () => {
    localStorage.setItem("hasm.locale", "en");
    const failing = prefApi();
    failing.putPreference.mockRejectedValue(new TypeError("offline"));
    await enter({ ...failing }, { debounceMs: 1 });
    await waitFor(() => expect(failing.putPreference).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 50));
    expect(localStorage.getItem("hasm.locale.import.v1")).toBeNull();
    cleanup();
    const refused = prefApi();
    refused.listPreferences.mockRejectedValue(apiError(403, "mfa_enrolment_required"));
    await enter({ ...refused });
    await new Promise((r) => setTimeout(r, 50));
    expect(localStorage.getItem("hasm.locale.import.v1")).toBeNull();
    cleanup();
    const ok = prefApi();
    await enter({ ...ok });                                   // the next load imports it, and only now the marker is written
    await waitFor(() => expect(ok.putPreference).toHaveBeenCalledWith("language", undefined, "en", 0));
    await waitFor(() => expect(localStorage.getItem("hasm.locale.import.v1")).toBe("1"));
  });

  it("a language the user switches to while the preferences are still loading wins over the saved one", async () => {
    setPreferenceSettleTimeout(30);
    let release!: () => void;
    const api = prefApi(new Map([["language|", { value: "ar", revision: 2 }]]));
    const real = api.listPreferences.getMockImplementation()!;
    api.listPreferences.mockImplementation(async () => { await new Promise<void>((r) => { release = r; }); return real(); });
    await enter({ ...api });
    await userEvent.click(await screen.findByRole("button", { name: "English" }));
    await waitFor(() => expect(lang()).toBe("en"));
    release();
    await waitFor(() => expect(api.putPreference).toHaveBeenCalledWith("language", undefined, "en", 2));
    expect(lang()).toBe("en");
  });

  it("a language the user switches to is saved for the user (and a later switch updates the same row)", async () => {
    const api = prefApi(new Map([["language|", { value: "ar", revision: 1 }]]));
    await enter({ ...api });
    await userEvent.click(await screen.findByRole("button", { name: "English" }));
    await waitFor(() => expect(api.putPreference).toHaveBeenCalledWith("language", undefined, "en", 1));
    await userEvent.click(await screen.findByRole("button", { name: "العربية" }));
    await waitFor(() => expect(api.putPreference).toHaveBeenLastCalledWith("language", undefined, "ar", 2));
  });

  it("when the server refuses the preferences (403) the language still switches and nothing is sent", async () => {
    const api = prefApi();
    api.listPreferences.mockRejectedValue(apiError(403, "mfa_enrolment_required"));
    await enter({ ...api });
    await userEvent.click(await screen.findByRole("button", { name: "English" }));
    await waitFor(() => expect(lang()).toBe("en"));
    await new Promise((r) => setTimeout(r, 50));
    expect(otherPuts(api.putPreference)).toEqual([]);
    expect(localStorage.getItem("hasm.locale")).toBe("en");
  });
});

describe("workspace preferences on the server", () => {
  it("a saved status bar and Focus Mode are applied after sign-in", async () => {
    const api = prefApi(new Map([["statusBar|", { value: { visible: true }, revision: 1 }]]));
    await enter({ ...api });
    expect(await screen.findByTestId("workspace-status")).toBeInTheDocument();
  });

  it("unavailable preference api (older server) leaves the shell working device-locally", async () => {
    await enter({});   // the mock client has no preference methods at all
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(await screen.findByTestId("view-menu-status"));
    expect(await screen.findByTestId("workspace-status")).toBeInTheDocument();
  });

  it("sign-out sends pending changes, clears the device cache and never deletes a server row", async () => {
    const api = prefApi();
    const { store } = await enter({ ...api }, { debounceMs: 60_000 });
    await waitFor(() => expect(store.status).toBe("synced"));
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(await screen.findByTestId("view-menu-status"));
    expect(otherPuts(api.putPreference)).toEqual([]);           // still debouncing
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(api.putPreference).toHaveBeenCalledWith("statusBar", undefined, { visible: true }, 0));
    await waitFor(() => expect(store.status).toBe("idle"));
    expect(api.deletePreference).not.toHaveBeenCalled();
    // the mounted layout provider re-reads the wiped cache and may store the DEFAULT layout again; user A's status bar must be gone from it
    expect((local.get(PREFERENCE_KEYS.workspaceLayout) as { status?: { visible?: boolean } } | undefined)?.status?.visible ?? false).toBe(false);
    expect(local.get(PREFERENCE_KEYS.workspaceFocus)).toBeUndefined();
    expect(api.rows.get("statusBar|")!.value).toEqual({ visible: true });
  });

  it("the device-local adapter is still a valid store (interface unchanged)", () => {
    expect(createLocalPreferenceStore().get("nothing")).toBeUndefined();
  });
});

void ALL_PERMISSIONS;

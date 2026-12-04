import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createLocalPreferenceStore, createMemoryPreferenceStore, createServerPreferenceStore, type Locale } from "@hasm/ui";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { KEY, NAMES, seed } from "./fixtures/learningKit";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, signedIn } from "./test-utils";
import { chooseAccountItem } from "./accountMenu";

/** UI slice 6a (D-368): the four independent per-user learning choices. Lazy-loading counters: the lesson chunk and the tour chunk register themselves when (and only when) they are really requested. */
const loads = vi.hoisted(() => ({ lessons: 0 }));
vi.mock("./learning/LearningPanel", async (orig) => { loads.lessons++; return await orig<object>(); });

beforeEach(() => { loads.lessons = 0; localStorage.clear(); window.location.hash = "#/accounting/journal"; });
afterEach(() => { vi.restoreAllMocks(); });

// ---------------------------------------------------------------------------------------------------------------------- the real shell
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
const sw = (n: (typeof NAMES)[number]) => screen.getByTestId(`learning-switch-${n}`) as HTMLInputElement;

describe("View menu and the preferences dialog", () => {
  it("both menu entries open the same dialog; the four native switches are all OFF for a new user and each has its own accessible name", async () => {
    await enter();
    for (const entry of ["view-menu-learning-prefs", "view-menu-user-prefs"] as const) {
      const dlg = await openPrefs(entry);
      expect(dlg).toHaveAttribute("aria-modal", "true");
      expect(within(dlg).getByRole("heading", { name: "User preferences" })).toBeInTheDocument();
      expect(within(dlg).getByTestId("prefs-user")).toHaveTextContent("Signed in as");
      const switches = within(dlg).getAllByRole("switch");
      expect(switches).toHaveLength(4);
      for (const s of switches) expect(s).not.toBeChecked();
      expect(within(dlg).getByRole("switch", { name: "Contextual Learning Mode" })).toBeInTheDocument();
      expect(within(dlg).getByRole("switch", { name: "Interactive guided assistance" })).toBeInTheDocument();
      expect(within(dlg).getByRole("switch", { name: "Field-level contextual help" })).toBeInTheDocument();
      expect(within(dlg).getByRole("switch", { name: "First-visit walkthrough suggestions" })).toBeInTheDocument();
      await userEvent.click(screen.getByTestId("user-preferences-close"));
      expect(screen.queryByTestId("user-preferences")).toBeNull();
    }
  });

  it("one switch never sets another; each is saved as its own boolean; reopening shows the saved state", async () => {
    const { store } = await enter();
    await openPrefs();
    for (const n of NAMES) {
      const before = Object.fromEntries(NAMES.map((m) => [m, store.get(KEY[m])])) as Record<(typeof NAMES)[number], unknown>;
      await userEvent.click(sw(n));
      for (const m of NAMES.filter((x) => x !== n)) expect(sw(m).checked, `${n} -> ${m}`).toBe(before[m] === true);
      expect(sw(n).checked).toBe(true);
      expect(store.get(KEY[n])).toBe(true);
      for (const m of NAMES.filter((x) => x !== n)) expect(store.get(KEY[m]), `${n} wrote ${m}`).toBe(before[m]);
      await userEvent.click(sw(n));
      expect(store.get(KEY[n])).toBe(false);
    }
    await userEvent.click(sw("fieldHelp"));
    await userEvent.click(screen.getByTestId("user-preferences-close"));
    await openPrefs("view-menu-user-prefs");
    expect(sw("fieldHelp").checked).toBe(true);
    expect(sw("mode").checked).toBe(false);
  });

  it("is keyboard operable: Escape closes, Space toggles, focus starts in the dialog, stays inside and returns to the opener", async () => {
    await enter();
    await openPrefs();
    expect(sw("mode")).toHaveFocus();
    await userEvent.keyboard(" ");
    expect(sw("mode").checked).toBe(true);
    await userEvent.tab();
    expect(sw("guided")).toHaveFocus();
    await userEvent.tab({ shift: true }); await userEvent.tab({ shift: true });
    expect(screen.getByTestId("user-preferences-close")).toHaveFocus();   // wrapped inside the dialog
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByTestId("user-preferences")).toBeNull();
    await waitFor(() => expect(screen.getByTestId("view-menu-button")).toHaveFocus());
  });

  it("changing a choice never remounts the document or loses typed input, focus-independent state or the language", async () => {
    const client = signedIn({
      listJournal: vi.fn().mockResolvedValue({ entries: [], total: ([]).length, can: { create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false } }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
      listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
      listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.costcenters.view"]);
    await enter({ hash: "#/accounting/journal", client });
    await userEvent.click(await screen.findByRole("button", { name: catalog.en["jrn.new"]! }));
    await screen.findByTestId("jrn-lines");
    const input = screen.getAllByLabelText(catalog.en["jrn.debit"]!)[0] as HTMLInputElement;
    await userEvent.type(input, "125");
    const main = document.getElementById("content")!;
    const lines = screen.getByTestId("jrn-lines");
    await openPrefs();
    for (const n of NAMES) await userEvent.click(sw(n));
    for (const n of NAMES) await userEvent.click(sw(n));
    for (const n of NAMES) await userEvent.click(sw(n));
    await userEvent.click(screen.getByTestId("user-preferences-close"));
    expect(document.getElementById("content")).toBe(main);
    expect(screen.getByTestId("jrn-lines")).toBe(lines);          // the very same DOM node: not remounted
    expect(input.isConnected).toBe(true);
    expect(input).toHaveValue("125");
    expect(listCalls(client.listJournal)).toBeLessThanOrEqual(1);  // the query scope was not re-run by a preference change
  });

  it("turning Field-level help on attaches ONE focus listener to the document and turning it off removes it again", async () => {
    await enter();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(await screen.findByTestId("view-menu-learning"));       // the panel is open, every choice off
    const add = vi.spyOn(document, "addEventListener");
    const remove = vi.spyOn(document, "removeEventListener");
    await openPrefs();
    await userEvent.click(sw("fieldHelp"));
    const attached = add.mock.calls.filter((c) => c[0] === "focusin");
    expect(attached).toHaveLength(1);
    expect(await screen.findByTestId("assist-field-help")).toBeInTheDocument();
    await userEvent.click(sw("fieldHelp"));
    expect(remove.mock.calls.filter((c) => c[0] === "focusin" && c[1] === attached[0]![1])).toHaveLength(1);
    expect(screen.queryByTestId("assist-field-help")).toBeNull();
  });

  it("Reset workspace layout keeps all four choices", async () => {
    const { store } = await enter({ store: createMemoryPreferenceStore(seed({ mode: true, guided: false, fieldHelp: true, firstVisit: true })) });
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(await screen.findByTestId("view-menu-reset"));
    expect(store.get(KEY.mode)).toBe(true);
    expect(store.get(KEY.guided)).toBe(false);
    expect(store.get(KEY.fieldHelp)).toBe(true);
    expect(store.get(KEY.firstVisit)).toBe(true);
    await openPrefs();
    expect(sw("mode").checked).toBe(true);
    expect(sw("guided").checked).toBe(false);
    expect(sw("fieldHelp").checked).toBe(true);
    expect(sw("firstVisit").checked).toBe(true);
  });

  it("opening the Learning panel with every choice off does not opt the user in and loads no lesson; the panel offers the preferences", async () => {
    const { store } = await enter();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(await screen.findByTestId("view-menu-learning"));
    expect(await screen.findByTestId("assist-off")).toHaveTextContent("Optional assistance is off.");
    expect(screen.queryByTestId("learning-panel")).toBeNull();
    expect(loads.lessons).toBe(0);
    for (const n of NAMES) expect(store.get(KEY[n]), n).toBeUndefined();
    await userEvent.click(screen.getByTestId("assist-open-prefs"));
    expect(await screen.findByTestId("user-preferences")).toBeInTheDocument();
    await userEvent.click(sw("mode"));
    await userEvent.click(screen.getByTestId("user-preferences-close"));
    expect(await screen.findByTestId("learning-panel")).toBeInTheDocument();    // the panel follows the choice at once
    expect(screen.queryByTestId("assist-off")).toBeNull();
  });

  it("renders Arabic right-to-left and English left-to-right with the right control names", async () => {
    const ar = await enter({ locale: "ar" });
    const dlg = await openPrefs();
    expect(document.documentElement.dir).toBe("rtl");
    expect(within(dlg).getByRole("switch", { name: "وضع التعلّم السياقي" })).toBeInTheDocument();
    expect(within(dlg).getByRole("switch", { name: "المساعدة التفاعلية الموجّهة" })).toBeInTheDocument();
    expect(within(dlg).getByRole("switch", { name: "تعليمات الحقول السياقية" })).toBeInTheDocument();
    expect(within(dlg).getByRole("switch", { name: "اقتراحات الجولة عند أول زيارة" })).toBeInTheDocument();
    expect(within(dlg).getByRole("heading", { name: "تفضيلات المستخدم" })).toBeInTheDocument();
    ar.unmount();
    await enter({ locale: "en" });
    await openPrefs();
    expect(document.documentElement.dir).toBe("ltr");
  });

});
const listCalls = (m: unknown) => (m as { mock: { calls: unknown[] } }).mock.calls.length;

// ---------------------------------------------------------------------------------------------------------------------- server: two users, sign-out/in, offline, conflict
type Rows = Map<string, { value: unknown; revision: number }>;
const rid = (key: string) => `${key}|`;
function prefApi(rows: Rows, over: { list?: () => Promise<never> } = {}) {
  const view = (key: string, r: { value: unknown; revision: number }) => ({ key, companyId: null, screen: null, value: r.value, revision: r.revision, updatedAtUtc: "" });
  return {
    rows,
    listPreferences: vi.fn(over.list ?? (async () => [...rows].map(([k, r]) => view(k.split("|")[0]!, r)))),
    getPreference: vi.fn(async (key: string) => { const r = rows.get(rid(key)); if (!r) throw apiError(404, "not_found"); return view(key, r); }),
    putPreference: vi.fn(async (key: string, _s: string | undefined, value: unknown, revision: number) => {
      const cur = rows.get(rid(key));
      if ((cur?.revision ?? 0) !== revision) throw apiError(412, "revision_conflict", { currentRevision: cur?.revision ?? 0 });
      const next = { value, revision: revision + 1 }; rows.set(rid(key), next); return view(key, next);
    }),
    deletePreference: vi.fn(async () => undefined),
  };
}
describe("with the server-backed store (cache isolation, sign-out/in, conflict, offline)", () => {
  const local = createLocalPreferenceStore();
  const shell = (api: ReturnType<typeof prefApi>, user = "u1") => {
    const store = createServerPreferenceStore(local, { debounceMs: 5 });
    const client = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), ...api, login: vi.fn().mockResolvedValue({ user: { id: user, login: user, displayName: user, isIdentityAdministrator: false } }) }, [...ALL_PERMISSIONS, "company.journal.view"]);
    window.location.hash = "#/";
    render(<I18nProvider catalog={catalog} defaultLocale="en"><PreferenceStoreProvider store={store}><WorkspaceLayoutProvider preferences={store}><App client={client} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
    return { store, client };
  };
  beforeEach(() => { localStorage.clear(); });

  it("a saved choice is applied after sign-in, changes are saved with If-Match, and a conflict keeps the current local choice", async () => {
    const rows: Rows = new Map([[rid("learningMode"), { value: true, revision: 2 }]]);
    const api = prefApi(rows);
    shell(api);
    await screen.findByTestId("view-menu-button");
    await openPrefs();
    await waitFor(() => expect(sw("mode").checked).toBe(true));
    expect(sw("guided").checked).toBe(false);
    rows.set(rid("learningGuided"), { value: false, revision: 7 });   // another device wrote the row after our load
    await userEvent.click(sw("guided"));
    await waitFor(() => expect(rows.get(rid("learningGuided"))).toEqual({ value: true, revision: 8 }));
    expect(api.putPreference.mock.calls.some((c) => c[0] === "learningGuided" && c[3] === 0)).toBe(true);   // first attempt with a stale revision ...
    expect(api.putPreference.mock.calls.some((c) => c[0] === "learningGuided" && c[3] === 7)).toBe(true);   // ... retried with the reloaded one
    expect(rows.has(rid("learningFieldHelp"))).toBe(false);                                                 // nothing else was written
  });

  it("migration through the synced store: an explicit panels.learning opt-in is PUT as learningMode true exactly once, nothing else, and never again at the next sign-in", async () => {
    localStorage.setItem("hasm.pref.v1.__owner", JSON.stringify("u1"));
    localStorage.setItem("hasm.pref.v1.workspace.panels", JSON.stringify({ learning: true, info: false }));
    const rows: Rows = new Map();
    const api = prefApi(rows);
    shell(api, "u1");
    await screen.findByTestId("view-menu-button");
    await waitFor(() => expect(rows.get(rid("learningMode"))).toEqual({ value: true, revision: 1 }));
    await openPrefs();
    expect(sw("mode").checked).toBe(true);
    for (const n of ["guided", "fieldHelp", "firstVisit"] as const) expect(sw(n).checked, n).toBe(false);
    for (const k of ["learningGuided", "learningFieldHelp", "learningFirstVisit"]) expect(rows.has(rid(k))).toBe(false);
    expect(api.putPreference.mock.calls.filter((c) => c[0] === "learningMode")).toHaveLength(1);
  });

  it("the dialog makes the page behind it inert while open and restores it on close", async () => {
    await enter();
    await openPrefs();
    expect(document.querySelector(".app-shell")).toHaveAttribute("inert");
    await userEvent.click(screen.getByTestId("user-preferences-close"));
    expect(document.querySelector(".app-shell")).not.toHaveAttribute("inert");
  });

  it("a second user on the same device never inherits the first user's choices, and the first user's cache is wiped at sign-out", async () => {
    const api = prefApi(new Map([[rid("learningMode"), { value: true, revision: 1 }], [rid("learningFirstVisit"), { value: true, revision: 1 }]]));
    shell(api, "u1");
    await screen.findByTestId("view-menu-button");
    await userEvent.click(screen.getByTestId("view-menu-button"));
    await userEvent.click(await screen.findByTestId("view-menu-learning"));
    expect(await screen.findByTestId("learning-panel")).toBeInTheDocument();
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(document.querySelector("input[name=login]")).not.toBeNull());
    expect(localStorage.getItem("hasm.pref.v1.learning.mode")).toBeNull();
    expect(localStorage.getItem("hasm.pref.v1.learning.firstVisit")).toBeNull();
    cleanup();
    const api2 = prefApi(new Map());
    shell(api2, "u2");
    await screen.findByTestId("view-menu-button");
    await openPrefs();
    for (const n of NAMES) expect(sw(n).checked, n).toBe(false);
    expect(api2.putPreference.mock.calls.filter((c) => c[0] !== "favorites")).toEqual([]);   // nothing of user 1 was written into user 2's account (the visited-page cache is another key)
  });

  it("offline restart: with the server unreachable the cached choices still apply", async () => {
    const up = prefApi(new Map([[rid("learningFieldHelp"), { value: true, revision: 1 }]]));
    const first = shell(up, "u1");
    await screen.findByTestId("view-menu-button");
    await openPrefs();
    await waitFor(() => expect(sw("fieldHelp").checked).toBe(true));
    expect(first.store.get(KEY.fieldHelp)).toBe(true);
    cleanup();                                                       // the window is closed with the session still valid (no sign-out): the device cache stays
    const down = prefApi(new Map(), { list: () => Promise.reject(new Error("offline")) });
    shell(down, "u1");
    await screen.findByTestId("view-menu-button");
    await openPrefs();
    expect(sw("fieldHelp").checked).toBe(true);
    expect(sw("mode").checked).toBe(false);
  });
});

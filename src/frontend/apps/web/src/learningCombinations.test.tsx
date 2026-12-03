import { PREFERENCE_KEYS, createMemoryPreferenceStore, createServerPreferenceStore } from "@hasm/ui";
import { COMBOS, Harness, KEY, NAMES, label, seed, tour } from "./fixtures/learningKit";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { migrateLearningSettings } from "./learning/settings";
import { catalog } from "./messages";
import { learningPrefsAr, learningPrefsEn } from "./messages.learningprefs";

/** UI slice 6a (D-368): the four independent per-user learning choices. Lazy-loading counters: the lesson chunk and the tour chunk register themselves when (and only when) they are really requested. */

beforeEach(() => { localStorage.clear(); window.location.hash = "#/accounting/journal"; });
afterEach(() => { vi.restoreAllMocks(); });

// ---------------------------------------------------------------------------------------------------------------------- registry / catalog
describe("the choices and their texts", () => {
  it("every control and hint has an Arabic and an English text, and the two catalogs have the same keys", () => {
    expect(Object.keys(learningPrefsAr).sort()).toEqual(Object.keys(learningPrefsEn).sort());
    for (const n of NAMES) for (const suffix of ["", ".hint"]) { expect(learningPrefsAr[`pref.learning.${n}${suffix}`], n).toBeTruthy(); expect(learningPrefsEn[`pref.learning.${n}${suffix}`], n).toBeTruthy(); }
    expect(catalog.ar["pref.learning.mode"]).toBe("وضع التعلّم السياقي");
    expect(catalog.en["pref.learning.mode"]).toBe("Contextual Learning Mode");
  });
});

// ---------------------------------------------------------------------------------------------------------------------- the 16 combinations
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
describe("all 16 combinations of the four choices", () => {
  it.each(COMBOS.map((c) => [label(c), c] as const))("%s: each choice enables exactly its own part and nothing else", async (_l, c) => {
    const focusListeners = vi.spyOn(document, "addEventListener");
    render(<Harness store={createMemoryPreferenceStore(seed(c))} tours={[tour]} />);
    const none = !c.mode && !c.guided && !c.fieldHelp;
    // the assistance panel: lessons, guided state, field help, or the quiet "off" state
    expect(!!screen.queryByTestId("assist-off")).toBe(none);
    expect(!!screen.queryByTestId("assist-guided")).toBe(c.guided);
    expect(!!screen.queryByTestId("assist-field-help")).toBe(c.fieldHelp);
    if (c.mode) expect(await screen.findByTestId("learning-panel")).toBeInTheDocument(); else expect(screen.queryByTestId("learning-panel")).toBeNull();
    // the first-visit offer
    if (c.firstVisit) expect(await screen.findByTestId("tour-offer")).toBeInTheDocument(); else expect(screen.queryByTestId("tour-offer")).toBeNull();
    // the field help subscribes to focus ONLY when on (and to nothing else: no change/input/validation subscription)
    const focusIn = focusListeners.mock.calls.filter((a) => a[0] === "focusin").length;
    expect(focusIn).toBe(c.fieldHelp ? 1 : 0);
    expect(focusListeners.mock.calls.some((a) => a[0] === "input" || a[0] === "change" || a[0] === "keydown")).toBe(false);
    if (c.fieldHelp) {
      expect(screen.getByTestId("assist-field-state")).toHaveTextContent("Select a field that has help to see it here.");
      fireEvent.focusIn(screen.getByLabelText("date"));
      // the journal date has bilingual help (slice 7b): its text appears after the lazy help module has loaded
      await waitFor(() => expect(screen.getByTestId("assist-field-state")).toHaveTextContent("The entry date decides the fiscal period"));
      fireEvent.focusIn(screen.getByLabelText("plain"));
      expect(screen.getByTestId("assist-field-state")).toHaveTextContent("Select a field that has help to see it here.");
    }
    // the Help menu (explicit request) is independent of every choice
    expect(screen.getByTestId("help-menu-button")).toBeInTheDocument();
  });

  it("each combination leaves the other choices exactly as stored (reading never writes a choice)", () => {
    for (const c of COMBOS) {
      const store = createMemoryPreferenceStore(seed(c));
      const { unmount } = render(<Harness store={store} tours={[tour]} />);
      for (const n of NAMES) expect(store.get(KEY[n]), `${label(c)} ${n}`).toBe(c[n]);
      unmount();
    }
  });
});

// ---------------------------------------------------------------------------------------------------------------------- migration
describe("late load (slow server)", () => {
  it("a load that ends after the shell was shown still migrates the explicit opt-in, once the store is synced", async () => {
    const { PreferenceSyncStub } = await import("./fixtures/lateStore");
    const { store, finishLoad } = PreferenceSyncStub({ [PREFERENCE_KEYS.workspacePanels]: { learning: true } });
    render(<Harness store={store} tours={[tour]} />);
    expect(store.get(KEY.mode)).toBeUndefined();
    finishLoad();
    await waitFor(() => expect(store.get(KEY.mode)).toBe(true), { timeout: 3000 });
  });
});

describe("migration of the interim state (O-1, D-368)", () => {
  it("an explicit workspace.panels.learning opt-in becomes Learning Mode ON and nothing else", () => {
    const store = createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspacePanels]: { learning: true, info: false } });
    expect(migrateLearningSettings(store)).toBe(true);
    expect(store.get(KEY.mode)).toBe(true);
    for (const n of ["guided", "fieldHelp", "firstVisit"] as const) expect(store.get(KEY[n]), n).toBeUndefined();
  });
  it("a user with no stored choice and no opt-in gets no choice written (all OFF by default)", () => {
    for (const panels of [undefined, { learning: false, info: true }, { info: true }, { learning: "yes" }]) {
      const store = createMemoryPreferenceStore(panels ? { [PREFERENCE_KEYS.workspacePanels]: panels } : {});
      migrateLearningSettings(store);
      for (const n of NAMES) expect(store.get(KEY[n]), JSON.stringify(panels)).toBeUndefined();
    }
  });
  it("an explicit stored choice is never overwritten, true or false", () => {
    for (const mode of [true, false]) {
      const store = createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspacePanels]: { learning: true }, [KEY.mode]: mode });
      migrateLearningSettings(store);
      expect(store.get(KEY.mode)).toBe(mode);
    }
  });
  it("runs once: a panel opened LATER is never read as an opt-in", () => {
    const store = createMemoryPreferenceStore();
    migrateLearningSettings(store);
    store.set(PREFERENCE_KEYS.workspacePanels, { learning: true, info: false });
    expect(migrateLearningSettings(store)).toBe(false);
    expect(store.get(KEY.mode)).toBeUndefined();
  });
  it("a server-backed store is migrated only after a successful load", async () => {
    const store = createServerPreferenceStore(createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspacePanels]: { learning: true } }));
    expect(migrateLearningSettings(store)).toBe(false);          // idle: nothing was read from the server
    expect(store.get(KEY.mode)).toBeUndefined();
  });
  it("existing dismissed tours are preserved and a dismissed tour is not offered again with the offer on", async () => {
    const store = createMemoryPreferenceStore({ [PREFERENCE_KEYS.tours]: { dismissed: ["t.journal"] }, [PREFERENCE_KEYS.workspacePanels]: { learning: true }, ...seed({ firstVisit: true }) });
    render(<Harness store={store} tours={[tour]} />);
    await screen.findByTestId("assistance-panel");
    await new Promise((r) => setTimeout(r, 30));
    expect(screen.queryByTestId("tour-offer")).toBeNull();
    expect(store.get(PREFERENCE_KEYS.tours)).toEqual({ dismissed: ["t.journal"] });
    expect(store.get(KEY.mode)).toBe(true);                       // the legacy opt-in became Learning Mode
    expect(store.get(KEY.firstVisit)).toBe(true);                 // untouched
  });
  it("the offer records nothing until the user answers; Not now stores ONLY the stable tour id", async () => {
    const store = createMemoryPreferenceStore(seed({ firstVisit: true }));
    render(<Harness store={store} tours={[tour]} />);
    await screen.findByTestId("tour-offer");
    expect(store.get(PREFERENCE_KEYS.tours)).toBeUndefined();     // displaying the offer is not a record
    await userEvent.click(screen.getByRole("button", { name: "Not now" }));
    expect(store.get(PREFERENCE_KEYS.tours)).toEqual({ dismissed: ["t.journal"] });
    expect(store.get(KEY.firstVisit)).toBe(true);                 // the choice itself is kept
  });
});


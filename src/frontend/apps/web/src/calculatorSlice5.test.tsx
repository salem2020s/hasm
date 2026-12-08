import { WorkspaceLayoutProvider, I18nProvider, PREFERENCE_KEYS, PreferenceStoreProvider, createMemoryPreferenceStore } from "@hasm/ui";
import type { Account, JournalEntry } from "@hasm/api-client";
import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { checkInsert, calcInsertField, calcInsertFieldSigned, insertInto } from "./calculator/insertTarget";
import { DEFAULT_POS, canFitFloating, chooseDefaultPlacement, chooseDefaultPosition, clampPos, needsCalcMigration, readCalcWindow } from "./calculator/calcWindow";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, chooseOption, signedIn } from "./test-utils";

/**
 * UI slice 5: the redesigned Professional Calculator on the real application. English LTR and Arabic RTL; keypad, keyboard / Numpad, history, copy, floating and docked
 * modes with a persisted position, the explicit insertion contract (opt-in fields only, through the field's own onChange and validation) and state preservation.
 */
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
let prefs = createMemoryPreferenceStore();
beforeEach(() => { prefs = createMemoryPreferenceStore(); localStorage.clear(); window.location.hash = ""; });

const acc = (id: string, code: string, nameAr: string, nameEn: string) =>
  ({ id, code, nameAr, nameEn, parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "", updatedAtUtc: "" }) as unknown as Account;
const accounts = [acc("a1", "1101", "الصندوق", "Cash"), acc("a2", "4101", "المبيعات", "Sales")];

function mount(locale: "en" | "ar", hash: string, extra: Record<string, unknown> = {}, store = prefs) {
  const c = signedIn({
    selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }),
    listNotes: vi.fn().mockResolvedValue([]),
    listJournal: vi.fn().mockResolvedValue({ entries: [], total: ([]).length, can: { create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false } }),
    listAccounts: vi.fn().mockResolvedValue({ accounts, settings: null, templates: [], usageChecksImplemented: true, can: {} }),
    getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, unimplementedDomains: [] } }),
    listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    createJournalEntry: vi.fn().mockResolvedValue({ entry: { id: "j9", status: "draft", branchId: "b1", entryDate: "2026-03-10", revision: 1 }, lines: [], approvals: [], events: [], balanced: true, requiredApprovals: 1 } as unknown as JournalEntry),
    ...extra,
  }, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.currencies.view", "company.costcenters.view"]);
  localStorage.setItem("hasm.locale", locale);
  window.location.hash = hash;
  const ui = <I18nProvider catalog={catalog}><PreferenceStoreProvider store={store}><WorkspaceLayoutProvider preferences={store}><App client={c} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>;
  const r = render(ui);
  return { client: c, ...r };
}
const choose = async (id: string) => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId(`view-menu-${id}`)); };
const display = () => screen.getByTestId("calc-display") as HTMLInputElement;
const focus = (el: HTMLElement) => act(() => el.focus());
const click = async (...ids: string[]) => { for (const id of ids) await userEvent.click(screen.getByTestId(id)); };
const openCalc = async (locale: "en" | "ar" = "en", hash = "#/") => { const m = mount(locale, hash); await screen.findByTestId("view-menu-button"); await choose("calculator"); return m; };

describe.each([["en", "ltr", E], ["ar", "rtl", A]] as const)("calculator keypad and keyboard (%s, %s)", (loc, dir, T) => {
  it("shows the approved keypad layout, left to right in both languages, with accessible names", async () => {
    await openCalc(loc);
    expect(document.documentElement.dir).toBe(dir);
    const pad = screen.getByTestId("calculator").querySelector(".calc-pad") as HTMLElement;
    expect(pad).toHaveAttribute("dir", "ltr");
    expect(Array.from(pad.querySelectorAll("button")).map((b) => b.getAttribute("data-testid"))).toEqual([
      "calc-key-clear", "calc-key-back", "calc-key-negate", "calc-key-op-div",
      "calc-key-digit-7", "calc-key-digit-8", "calc-key-digit-9", "calc-key-op-mul",
      "calc-key-digit-4", "calc-key-digit-5", "calc-key-digit-6", "calc-key-op-sub",
      "calc-key-digit-1", "calc-key-digit-2", "calc-key-digit-3", "calc-key-op-add",
      "calc-key-percent", "calc-key-digit-0", "calc-key-point", "calc-key-equals",
    ]);
    expect(screen.getByTestId("calc-key-equals")).toHaveAccessibleName(T("calc.equals"));
    expect(screen.getByTestId("calc-key-percent")).toHaveAccessibleName(T("calc.percent"));
    expect(screen.getByRole("group", { name: T("calc.title") })).toBeInTheDocument();
    expect(display()).toHaveAttribute("dir", "ltr");
    expect(display()).toHaveAccessibleName(T("calc.display"));
  });

  it("percent, repeated equals and the result live region work from the keypad", async () => {
    await openCalc(loc);
    await click("calc-key-digit-2", "calc-key-digit-5", "calc-key-digit-0", "calc-key-percent");
    expect(display().value).toBe("2.5");
    await click("calc-key-clear", "calc-key-digit-2", "calc-key-op-add", "calc-key-digit-3", "calc-key-equals");
    expect(screen.getByTestId("calc-result-live")).toHaveTextContent("5");
    await click("calc-key-equals", "calc-key-equals");
    expect(display().value).toBe("11");
  });

  it("history lists finished calculations, copies one result exactly and clears", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    await openCalc(loc);
    Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });
    expect(screen.getByTestId("calc-history-empty")).toHaveTextContent(T("calc.history_empty"));
    display().focus();
    await userEvent.keyboard("0.1+0.2{Enter}7*6{Enter}");
    const items = screen.getByTestId("calc-history").querySelectorAll("li");
    expect(items).toHaveLength(2);
    expect(screen.getByTestId("calc-history-0").textContent).toContain("42");     // newest first
    expect(screen.getByTestId("calc-history-1").textContent).toContain("0.3");
    expect(screen.getByTestId("calc-history")).toHaveAttribute("dir", "ltr");
    await userEvent.click(screen.getByTestId("calc-history-1").querySelector("button")!);
    expect(writeText).toHaveBeenCalledWith("0.3");
    await userEvent.click(screen.getByTestId("calc-history-clear"));
    expect(screen.getByTestId("calc-history-empty")).toBeInTheDocument();
  });

  it("keyboard: digits, operators, Enter and =, %, Backspace, Escape; the Numpad decimal key; Ctrl+C copies the exact canonical figure", async () => {
    await openCalc(loc);
    display().focus();
    await userEvent.keyboard("12.55{Backspace}+1=");
    expect(display().value).toBe("13.5");
    await userEvent.keyboard("{Escape}50%");
    expect(display().value).toBe("0.5");
    await userEvent.keyboard("{Escape}");
    fireEvent.keyDown(display(), { key: ",", code: "NumpadDecimal" });            // a Numpad on a comma-decimal layout
    fireEvent.keyDown(display(), { key: "5", code: "Numpad5" });
    expect(display().value).toBe("0.5");
    const setData = vi.fn();
    fireEvent.copy(display(), { clipboardData: { setData } });
    expect(setData).toHaveBeenCalledWith("text/plain", "0.5");
  });

  it("the keypad and display have no horizontal reordering: digits typed in Arabic-Indic form are read exactly", async () => {
    await openCalc(loc);
    display().focus();
    await userEvent.keyboard("١٢٫٥*٢{Enter}");
    expect(display().value).toBe("25");
  });
});

describe("floating and docked calculator", () => {
  const float = async () => userEvent.click(screen.getByTestId("calc-mode"));

  it("Float moves the calculator into a labelled floating window without losing state, Dock brings it back; the region is not left empty", async () => {
    await openCalc("en");
    display().focus();
    await userEvent.keyboard("12.5+");
    expect(screen.getByTestId("workspace-toolbay")).toBeInTheDocument();
    await float();
    const win = await screen.findByTestId("calc-float");
    expect(win).toHaveAttribute("role", "dialog");
    expect(win).toHaveAccessibleName("Calculator");
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    expect(screen.getByTestId("calc-trace")).toHaveTextContent("12.5 +");        // the same state, in the window
    expect(screen.getByTestId("calc-mode")).toHaveFocus();                        // focus is not dropped to the page
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating" });
    display().focus();
    await userEvent.keyboard("7.5{Enter}");
    expect(display().value).toBe("20");
    await userEvent.click(screen.getByTestId("calc-mode"));                       // Dock
    expect(screen.queryByTestId("calc-float")).toBeNull();
    expect(screen.getByTestId("workspace-toolbay")).toBeInTheDocument();
    expect(display().value).toBe("20");
    expect(screen.getByTestId("calc-history-0")).toBeInTheDocument();
    expect(screen.getByTestId("calc-mode")).toHaveFocus();
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toBeUndefined();               // docked with no remembered position: nothing stored
  });

  it("the View entry shows and hides the floating window; Escape and the close button hide it and return focus; the mode is remembered", async () => {
    await openCalc("en");
    await float();
    expect(screen.getByTestId("view-menu-button")).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    expect(screen.getByTestId("view-menu-calculator")).toHaveAttribute("aria-checked", "true");
    await userEvent.click(screen.getByTestId("view-menu-calculator"));
    expect(screen.queryByTestId("calc-float")).toBeNull();
    await choose("calculator");                                                    // back, floating again (the mode persisted)
    expect(await screen.findByTestId("calc-float")).toBeInTheDocument();
    display().focus();
    await userEvent.keyboard("{Escape}");                                          // nothing to clear: closes
    await waitFor(() => expect(screen.queryByTestId("calc-float")).toBeNull());
    await choose("calculator");
    await userEvent.click(await screen.findByTestId("calc-close"));
    expect(screen.queryByTestId("calc-float")).toBeNull();
    await waitFor(() => expect(screen.getByTestId("view-menu-button")).toHaveFocus());
  });

  it("Escape with something typed clears the calculator first and does not close the window", async () => {
    await openCalc("en");
    await float();
    display().focus();
    await userEvent.keyboard("42{Escape}");
    expect(display().value).toBe("0");
    expect(screen.getByTestId("calc-float")).toBeInTheDocument();
  });

  it("keyboard movement (LTR): ArrowLeft grows the offset from the inline-end edge, Shift moves 4 steps, Home resets; the position is persisted and restored", async () => {
    const { unmount } = await openCalc("en");
    await float();
    const grip = screen.getByTestId("calc-grip");
    grip.focus();
    await userEvent.keyboard("{ArrowLeft}");
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating", end: DEFAULT_POS.end + 12, top: DEFAULT_POS.top });
    await userEvent.keyboard("{Shift>}{ArrowDown}{/Shift}");
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating", end: 24, top: 12 + 48 });
    expect(screen.getByTestId("calc-float")).toHaveAttribute("data-end", "24");
    unmount();
    mount("en", "#/");                                                             // a new session with the same preference store
    await screen.findByTestId("view-menu-button");
    expect(await screen.findByTestId("calc-float")).toHaveAttribute("data-top", "60");
    screen.getByTestId("calc-grip").focus();
    await userEvent.keyboard("{Home}");
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating" });
    expect(screen.getByTestId("calc-float")).toHaveAttribute("data-end", String(DEFAULT_POS.end));
  });

  it("keyboard movement (Arabic RTL): the arrow keys are physical, so ArrowRight moves toward the inline-start edge", async () => {
    await openCalc("ar");
    await float();
    screen.getByTestId("calc-grip").focus();
    await userEvent.keyboard("{ArrowRight}");
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating", end: 24, top: 12 });
    await userEvent.keyboard("{ArrowLeft}{ArrowLeft}{ArrowLeft}");                // never below the edge
    expect((prefs.get(PREFERENCE_KEYS.calculator) as { end: number }).end).toBe(0);
    expect(screen.getByTestId("calc-grip")).toHaveAccessibleName(A("calc.move"));
    expect(screen.getByTestId("calc-mode")).toHaveAccessibleName(A("calc.placement.side"));
  });

  it("a floating window drags by its title bar and keeps the dragged position", async () => {
    await openCalc("en");
    await float();
    const bar = screen.getByTestId("calc-float-bar");
    fireEvent.pointerDown(bar, { button: 0, clientX: 500, clientY: 100, pointerId: 1 });
    fireEvent.pointerMove(bar, { clientX: 470, clientY: 130, pointerId: 1 });
    fireEvent.pointerUp(bar, { pointerId: 1 });
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating", end: 12 + 30, top: 12 + 30 });
  });

  it("opening, floating, moving and docking never remount the active document or lose unsaved input, selection or focus", async () => {
    mount("en", "#/account/notes");
    await screen.findByTestId("view-menu-button");
    await userEvent.click(await screen.findByTestId("notes-new"));
    const body = (await screen.findByTestId("note-body")) as HTMLTextAreaElement;
    const title = screen.getByTestId("note-title") as HTMLInputElement;
    fireEvent.change(title, { target: { value: "T-1" } });
    fireEvent.change(body, { target: { value: "unsaved body 123" } });
    const same = () => {
      expect(screen.getByTestId("note-body")).toBe(body);
      expect(screen.getByTestId("note-title")).toBe(title);
      expect(title.value).toBe("T-1");
      expect(body.value).toBe("unsaved body 123");
      expect(body.selectionStart).toBe(3); expect(body.selectionEnd).toBe(9);
    };
    body.focus(); body.setSelectionRange(3, 9);
    await choose("calculator"); same();
    await float(); same();
    screen.getByTestId("calc-grip").focus();
    await userEvent.keyboard("{ArrowLeft}{ArrowDown}"); same();
    await userEvent.click(screen.getByTestId("calc-mode")); same();               // Dock
    await choose("calculator"); same();                                            // hide
    await choose("calculator"); same();
    body.focus();
    expect(body).toHaveFocus();
  });

  it("the phone width keeps the docked drawer: no Float button", async () => {
    const original = window.matchMedia;
    window.matchMedia = ((q: string) => ({ matches: q.includes("48rem"), media: q, onchange: null, addEventListener() {}, removeEventListener() {}, addListener() {}, removeListener() {}, dispatchEvent: () => false })) as unknown as typeof window.matchMedia;
    try {
      await openCalc("en");
      expect(screen.queryByTestId("calc-mode")).toBeNull();
      expect(screen.queryByTestId("calc-float")).toBeNull();
    } finally { window.matchMedia = original; }
  });

  it("migrates legacy placement and rejects invalid stored geometry", () => {
    expect(readCalcWindow({ mode: "floating", end: 30, top: 40 })).toEqual({
      placement: "floating", pos: { end: 30, top: 40 }, size: null, minimized: false,
    });
    expect(readCalcWindow({ placement: "bottom", mode: "floating", end: Infinity, top: 3, width: 400, height: 480, minimized: true })).toEqual({
      placement: "side", pos: null, size: { w: 400, h: 480 }, minimized: true,   // the removed bottom dock maps to the default side dock
    });
    for (const raw of [null, undefined, 7, true, [], ["floating"], "floating", {}, { placement: "bottom" }, { placement: 3 }, { placement: { x: 1 } }, { mode: "evil", width: -2, height: 61, minimized: "true" },
      { placement: "bogus", end: NaN, top: -1, width: Infinity, height: "9" }]) {
      expect(readCalcWindow(raw)).toEqual({ placement: "side", pos: null, size: null, minimized: false });
    }
  });

  it("needsCalcMigration flags exactly the legacy, removed or malformed stored shapes", () => {
    for (const raw of [{ placement: "bottom" }, { placement: "bogus" }, { mode: "floating" }, "x", 3, [], true]) expect(needsCalcMigration(raw)).toBe(true);
    for (const raw of [undefined, null, {}, { placement: "side" }, { placement: "floating", end: 1, top: 2 }]) expect(needsCalcMigration(raw)).toBe(false);
  });

  it.each(["en", "ar"] as const)("%s: a stored bottom placement opens as the side dock, keeps its geometry and is rewritten once", async (locale) => {
    prefs.set(PREFERENCE_KEYS.calculator, { placement: "bottom", end: 30, top: 40, width: 400, height: 480 });
    prefs.set(PREFERENCE_KEYS.workspaceBottom, { calculator: true, widgets: false });
    mount(locale, "#/");
    const calc = await screen.findByTestId("calculator");
    expect(calc).toHaveAttribute("data-mode", "side");
    expect(screen.getByTestId("workspace-toolbay")).toContainElement(calc);
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    await waitFor(() => expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "side", end: 30, top: 40, width: 400, height: 480 }));
    await choose("calculator-floating");                                           // the saved geometry is still there for the floating window
    expect(await screen.findByTestId("calc-float")).toHaveAttribute("data-end", "30");
  });

  it("a stored legacy floating state stays floating and a malformed value or a failing store never crashes", async () => {
    prefs.set(PREFERENCE_KEYS.calculator, { mode: "floating", end: 20, top: 25 });
    prefs.set(PREFERENCE_KEYS.workspaceBottom, { calculator: true, widgets: false });
    const first = mount("en", "#/");
    expect(await screen.findByTestId("calc-float")).toHaveAttribute("data-top", "25");
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating", end: 20, top: 25 });
    first.unmount();
    prefs = createMemoryPreferenceStore();
    prefs.set(PREFERENCE_KEYS.calculator, { placement: "bottom", end: "x", top: [], width: null, height: {}, minimized: "yes" } as never);
    prefs.set(PREFERENCE_KEYS.workspaceBottom, { calculator: true, widgets: false });
    const second = mount("ar", "#/");
    expect(await screen.findByTestId("calculator")).toHaveAttribute("data-mode", "side");
    await waitFor(() => expect(prefs.get(PREFERENCE_KEYS.calculator)).toBeUndefined());
    second.unmount();
    const broken = { ...createMemoryPreferenceStore(), get: () => { throw new Error("storage unavailable"); }, set: () => { throw new Error("quota"); }, remove: () => { throw new Error("quota"); } };
    mount("en", "#/", {}, broken as never);
    await screen.findByTestId("view-menu-button");
    await choose("calculator");
    expect(await screen.findByTestId("calculator")).toHaveAttribute("data-mode", "side");
  });

  it.each(["en", "ar"] as const)("%s: only the side dock and the floating window are offered on the desktop; calculator, exact result and focus survive every switch", async (locale) => {
    await openCalc(locale);
    await userEvent.click(screen.getByTestId("view-menu-button"));
    expect(await screen.findByTestId("view-menu-calculator-side")).toBeInTheDocument();
    expect(screen.getByTestId("view-menu-calculator-floating")).toBeInTheDocument();
    expect(screen.queryByTestId("view-menu-calculator-bottom")).toBeNull();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByTestId("calculator")).toHaveAttribute("data-mode", "side");
    expect(screen.queryByTestId("calc-placement")).toBeNull();                       // no bottom button in the docked panel
    await click("calc-key-digit-0", "calc-key-point", "calc-key-digit-1", "calc-key-op-add", "calc-key-digit-0", "calc-key-point", "calc-key-digit-2", "calc-key-equals");
    expect(display().value.replace(/[^0-9.]/g, "")).toBe("0.3");                      // exact decimal arithmetic: 0.1 + 0.2 is 0.3, not 0.30000000000000004
    for (const next of ["floating", "side", "floating", "side"]) {
      await userEvent.click(screen.getByTestId("calc-mode"));
      expect(screen.getByTestId("calculator")).toHaveAttribute("data-mode", next);
      expect(display().value.replace(/[^0-9.]/g, "")).toBe("0.3");
      expect(screen.getByTestId("calc-mode")).toHaveFocus();
      expect(screen.queryByTestId("workspace-bottom")).toBeNull();
      expect(screen.queryByTestId("calc-placement")).toBeNull();
    }
    expect(screen.getByTestId("calc-history-0")).toBeInTheDocument();                  // history survived all four switches
  });

  it("the phone path renders the calculator in the bottom drawer without desktop placement controls", async () => {
    const original = window.matchMedia;
    window.matchMedia = ((q: string) => ({ matches: q.includes("48rem"), media: q, onchange: null, addEventListener() {}, removeEventListener() {}, addListener() {}, removeListener() {}, dispatchEvent: () => false })) as unknown as typeof window.matchMedia;
    try {
      prefs.set(PREFERENCE_KEYS.calculator, { placement: "floating", end: 20, top: 25 });
      await openCalc("ar");
      expect(screen.getByTestId("calculator")).toHaveAttribute("data-mode", "mobile");
      expect(screen.queryByTestId("calc-float")).toBeNull();
      expect(screen.queryByTestId("calc-mode")).toBeNull();
      await userEvent.click(screen.getByTestId("view-menu-button"));
      expect(screen.queryByTestId("view-menu-calculator-floating")).toBeNull();
      expect(screen.queryByTestId("view-menu-calculator-side")).toBeNull();
    } finally { window.matchMedia = original; }
  });

  it("clampPos keeps the window inside the usable area and never negative", () => {
    const b = { left: 0, right: 1000, top: 50, bottom: 600 };
    expect(clampPos({ end: 5000, top: 5000 }, b, { w: 264, h: 400 })).toEqual({ end: 736, top: 150 });
    expect(clampPos({ end: -5, top: -9 }, b, { w: 264, h: 400 })).toEqual({ end: 0, top: 0 });
    expect(clampPos({ end: -5, top: 7 }, null, { w: 264, h: 400 })).toEqual({ end: 0, top: 7 });
  });
});

describe("explicit insertion contract (unit)", () => {
  function Harness({ readOnly = false, optIn = true, signed = false }: { readOnly?: boolean; optIn?: boolean; signed?: boolean }) {
    const [v, setV] = useState("");
    const [changes, setChanges] = useState(0);
    const props = optIn ? (signed ? calcInsertFieldSigned : calcInsertField) : {};
    return (<>
      <input aria-label="amount" data-testid="amt" {...props} readOnly={readOnly} value={v} onChange={(e) => { setChanges((n) => n + 1); setV(e.target.value); }} />
      <output data-testid="changes">{changes}</output>
    </>);
  }
  it("inserts through the field's own onChange (state updates, change handler runs once)", () => {
    render(<Harness />);
    const el = screen.getByTestId("amt") as HTMLInputElement;
    expect(insertInto(el, "12.5").ok).toBe(true);
    expect(el.value).toBe("12.5");
    expect(screen.getByTestId("changes")).toHaveTextContent("1");
    expect(el).toHaveFocus();
  });
  it("refuses a field that did not opt in", () => {
    const { unmount } = render(<Harness optIn={false} />);
    expect(checkInsert(screen.getByTestId("amt"), "1")).toEqual({ ok: false, reason: "not_opted_in" });
    const el = screen.getByTestId("amt") as HTMLInputElement;
    insertInto(el, "1");
    expect(el.value).toBe("");
    unmount();
  });
  it("refuses a read-only field without touching it or running its change handler", () => {
    render(<Harness readOnly />);
    expect(checkInsert(screen.getByTestId("amt"), "1")).toEqual({ ok: false, reason: "read_only" });
    insertInto(screen.getByTestId("amt"), "1");
    expect((screen.getByTestId("amt") as HTMLInputElement).value).toBe("");
    expect(screen.getByTestId("changes")).toHaveTextContent("0");
  });
  it("refuses a disabled field, a negative value for a non-signed field, a non-number and a missing or detached target", () => {
    render(<Harness />);
    const a = screen.getByTestId("amt") as HTMLInputElement;
    a.disabled = true;
    expect(checkInsert(a, "1")).toEqual({ ok: false, reason: "read_only" });
    a.disabled = false;
    expect(checkInsert(a, "-3")).toEqual({ ok: false, reason: "negative" });
    expect(checkInsert(a, "abc")).toEqual({ ok: false, reason: "invalid_value" });
    expect(checkInsert(a, null)).toEqual({ ok: false, reason: "invalid_value" });
    expect(checkInsert(null, "1")).toEqual({ ok: false, reason: "no_target" });
    expect(checkInsert(document.createElement("input"), "1")).toEqual({ ok: false, reason: "no_target" });   // detached
  });
  it("a signed field accepts a negative value; nothing is rounded", () => {
    render(<Harness signed />);
    const el = screen.getByTestId("amt") as HTMLInputElement;
    expect(insertInto(el, "-0.66666666666666666667").ok).toBe(true);
    expect(el.value).toBe("-0.66666666666666666667");
  });
});

describe.each([["en", E], ["ar", A]] as const)("explicit insertion into the journal grid (%s)", (loc, T) => {
  const openJournal = async () => {
    const m = mount(loc, "#/accounting/journal");
    await userEvent.click(await screen.findByRole("button", { name: T("jrn.new") }));
    await screen.findByTestId("jrn-lines");
    await choose("calculator");
    return m;
  };
  const debit = (i: number) => screen.getAllByLabelText(T("jrn.debit"))[i] as HTMLInputElement;
  const credit = (i: number) => screen.getAllByLabelText(T("jrn.credit"))[i] as HTMLInputElement;

  it("the Insert button is disabled until an opted-in field was focused and there is a final result; it never inserts by itself", async () => {
    await openJournal();
    expect(screen.getByTestId("calc-insert")).toBeDisabled();
    expect(screen.getByTestId("calc-target")).toHaveTextContent(T("calc.target_none"));
    focus(debit(0));
    display().focus();
    await userEvent.keyboard("6*7");                                              // pending: no final result
    expect(screen.getByTestId("calc-insert")).toBeDisabled();
    await userEvent.keyboard("{Enter}");
    expect(screen.getByTestId("calc-insert")).toBeEnabled();                     // focus moved into the calculator, the field stays the target
  });

  it("inserts the result into the last focused amount field only on the explicit action; validation, dirty tracking and Save use the inserted value", async () => {
    const { client } = await openJournal();
    await chooseOption(screen.getAllByRole("combobox", { name: T("jrn.account") })[0]!, "1101");
    await chooseOption(screen.getAllByRole("combobox", { name: T("jrn.account") })[1]!, "4101");
    focus(debit(0));
    await click("calc-key-digit-1", "calc-key-digit-0", "calc-key-op-mul", "calc-key-digit-3", "calc-key-equals");
    expect(display().value).toBe("30");
    expect(debit(0).value).toBe("");                                              // nothing was inserted by computing
    expect(screen.getByTestId("calc-target")).toHaveTextContent(`${T("jrn.debit")} 1`);
    expect(screen.getByTestId("calc-insert")).toBeEnabled();
    await click("calc-insert");
    expect(debit(0).value).toBe("30");
    expect(debit(0)).toHaveFocus();
    expect(screen.getByTestId("calc-message")).toHaveTextContent(T("calc.inserted").replace("{field}", `${T("jrn.debit")} 1`));
    focus(credit(1));                                                             // another opted-in field becomes the target
    display().focus();
    await userEvent.keyboard("{Control>}{Enter}{/Control}");                       // the explicit keyboard shortcut
    expect(credit(1).value).toBe("30");
    await userEvent.click(screen.getByRole("button", { name: T("jrn.save_draft") }));
    await waitFor(() => expect(client.createJournalEntry).toHaveBeenCalledWith(expect.objectContaining({
      lines: [expect.objectContaining({ accountId: "a1", debit: "30" }), expect.objectContaining({ accountId: "a2", credit: "30" })],
    })));
  });

  it("an over-precise result is NOT rounded: the field shows its own validation and Save stays disabled", async () => {
    await openJournal();
    await chooseOption(screen.getAllByRole("combobox", { name: T("jrn.account") })[0]!, "1101");
    await chooseOption(screen.getAllByRole("combobox", { name: T("jrn.account") })[1]!, "4101");
    focus(debit(0));
    await click("calc-key-digit-2", "calc-key-op-div", "calc-key-digit-3", "calc-key-equals");
    expect(display().value).toBe("0.6667");                                        // shown at the display precision ...
    expect(screen.getByTestId("calc-exact")).toBeInTheDocument();                  // ... and the exact value to insert is announced
    await click("calc-insert");
    expect(debit(0).value).toBe("0.66666666666666666667");                         // ... but the exact value is what the field receives
    expect(debit(0)).toHaveAttribute("aria-invalid", "true");                      // the field's own validation (too many decimals) runs
    expect(screen.getByRole("button", { name: T("jrn.save_draft") })).toBeDisabled();
  });

  it("refuses a negative result and fields that did not opt in or are read-only; the text of the field is never changed", async () => {
    await openJournal();
    focus(debit(0));
    await click("calc-key-digit-2", "calc-key-op-sub", "calc-key-digit-5", "calc-key-equals");
    expect(display().value).toBe("−3");
    expect(screen.getByTestId("calc-insert")).toBeDisabled();                      // a debit field does not accept a negative value
    expect(screen.getByTestId("calc-target")).toHaveTextContent(T("calc.refused.negative"));
    expect(debit(0).value).toBe("");
    // a description field is not a target: focusing it drops the target
    await click("calc-key-clear", "calc-key-digit-9", "calc-key-equals");
    const desc = screen.getAllByLabelText(T("jrn.line_description"))[0]!;
    focus(desc);
    expect(screen.getByTestId("calc-insert")).toBeDisabled();
    expect(screen.getByTestId("calc-target")).toHaveTextContent(T("calc.target_none"));
    // a target that became read-only after it was focused is refused at the moment of insertion
    focus(debit(0));
    expect(screen.getByTestId("calc-insert")).toBeEnabled();
    debit(0).readOnly = true;
    await click("calc-insert");
    expect(debit(0).value).toBe("");
    expect(screen.getByTestId("calc-message")).toHaveTextContent(T("calc.refused.read_only"));
  });
});

describe("resizable floating window", () => {
  it.each(["en", "ar"] as const)("%s keeps calculation, history and focus through minimize and restore", async (locale) => {
    await openCalc(locale);
    await click("calc-mode");
    await click("calc-key-digit-7", "calc-key-op-add", "calc-key-digit-2", "calc-key-equals");
    const result = display().value;
    const toggle = screen.getByTestId("calc-minimize");
    await userEvent.click(toggle);
    expect(toggle).toHaveFocus();
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(display()).not.toBeVisible();
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toMatchObject({ placement: "floating", minimized: true });
    await userEvent.click(toggle);
    expect(toggle).toHaveFocus();
    expect(display()).toHaveValue(result);
    expect(screen.getByTestId("calc-history-0")).toHaveTextContent(result);
  });

  it("persists keyboard dimensions, keeps placement during reset, and stays closed when resized", async () => {
    await openCalc("en");
    await click("calc-mode");
    const resize = screen.getByTestId("calc-keyboard-resize");
    resize.focus();
    await userEvent.keyboard("{ArrowRight}{ArrowDown}");
    expect(resize).toHaveFocus();
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toMatchObject({ placement: "floating", width: 364, height: 412 });
    await click("calc-reset");
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toEqual({ placement: "floating" });
    await click("calc-close");
    fireEvent(window, new Event("resize"));
    expect(screen.queryByTestId("calc-float")).toBeNull();
    expect(screen.queryByTestId("calculator")).toBeNull();
  });
});

describe("workspace fit and non-obstructive default", () => {
  const bounds = { left: 40, right: 760, top: 60, bottom: 591 };
  const size = { w: 288, h: 320 };

  it.each([
    { width: 288, height: 320, root: 16, fits: true },
    { width: 287, height: 600, root: 16, fits: false },
    { width: 680, height: 319, root: 16, fits: false },
    { width: 359, height: 400, root: 20, fits: false },
    { width: 360, height: 400, root: 20, fits: true },
  ])("minimum sizing at $width × $height with $root px text", ({ width, height, root, fits }) => {
    expect(canFitFloating({ left: 0, top: 0, right: width, bottom: height }, root)).toBe(fits);
  });

  it.each([false, true])("avoids a visible field and the action bar when a clear site exists (RTL %s)", (rtl) => {
    const field = rtl ? { left: 40, right: 300, top: 60, bottom: 350 } : { left: 495, right: 760, top: 60, bottom: 350 };
    const actions = { left: 40, right: 760, top: 550, bottom: 591 };
    const pos = chooseDefaultPosition(bounds, size, rtl, [field, actions]);
    const left = rtl ? bounds.left + pos.end : bounds.right - pos.end - size.w;
    expect(pos).not.toEqual(DEFAULT_POS);
    expect(rtl ? left >= field.right : left + size.w <= field.left).toBe(true);
    expect(bounds.top + pos.top + size.h).toBeLessThanOrEqual(actions.top);
  });

  it.each([false, true])("opens at the smallest usable size, never smaller, when only that leaves the essential controls clear (RTL %s)", (rtl) => {
    // The 960x600 journal: the Branch field sits in the middle of the header and the usual 352x400 window cannot avoid it, a 288x320 window can (RM-8h-M2).
    const area = { left: 0, right: 720, top: 69, bottom: 600 };
    const branch = rtl ? { left: 323, right: 515, top: 240, bottom: 278 } : { left: 205, right: 397, top: 240, bottom: 278 };
    const usual = { w: 352, h: 400 }, min = { w: 288, h: 320 };
    const placed = chooseDefaultPlacement(area, usual, min, rtl, [branch], [branch]);
    const x = rtl ? area.left + placed.pos.end : area.right - placed.pos.end - placed.size.w;
    const y = area.top + placed.pos.top;
    const covers = x < branch.right && x + placed.size.w > branch.left && y < branch.bottom && y + placed.size.h > branch.top;
    expect(covers).toBe(false);
    expect(placed.size.w).toBeGreaterThanOrEqual(min.w);
    expect(placed.size.h).toBeGreaterThanOrEqual(min.h);
    expect(placed.size).not.toEqual(usual);
    // a window that is already at its minimum is never made smaller, and with nothing to avoid the usual size and corner stay
    expect(chooseDefaultPlacement(area, min, min, rtl, [branch], [branch]).size).toEqual(min);
    expect(chooseDefaultPlacement(area, usual, min, rtl, [], [])).toEqual({ pos: DEFAULT_POS, size: usual });
  });

  it("keeps the usual size when a clear site exists without shrinking, and stays fast with a realistic number of controls", () => {
    const area = { left: 0, right: 1100, top: 60, bottom: 700 };
    const fields = Array.from({ length: 120 }, (_, i) => ({ left: 20 + (i % 6) * 150, right: 150 + (i % 6) * 150, top: 70 + Math.floor(i / 6) * 28, bottom: 94 + Math.floor(i / 6) * 28 }));
    const started = performance.now();
    const placed = chooseDefaultPlacement(area, { w: 352, h: 400 }, { w: 288, h: 320 }, false, fields, fields.slice(0, 6));
    expect(performance.now() - started).toBeLessThan(1500);
    expect(placed.size.w).toBeGreaterThanOrEqual(288);
    expect(placed.size.h).toBeGreaterThanOrEqual(320);
  });

  it("keeps the normal default in a clear workspace", () => {
    expect(chooseDefaultPosition(bounds, size, false, [])).toEqual(DEFAULT_POS);
  });
});

describe("D-477 floating workspace safeguards", () => {
  it("releases the side bay and adds no editor reserve when floating or minimized", async () => {
    await openCalc("en");
    expect(screen.getByTestId("workspace-toolbay")).toBeInTheDocument();
    await click("calc-mode");
    expect(screen.queryByTestId("workspace-toolbay")).toBeNull();
    await click("calc-minimize");
    expect(screen.queryByTestId("workspace-toolbay")).toBeNull();
    expect(document.documentElement.style.getPropertyValue("--calc-float-reserve")).toBe("");
  });

  it("resizes the physical east edge in RTL without moving its left edge", async () => {
    await openCalc("ar");
    await click("calc-mode");
    const grip = screen.getByTestId("calc-resize-e");
    expect(grip).toHaveAttribute("data-inline-edge", "start");
    fireEvent.pointerDown(grip, { button: 0, pointerId: 7, clientX: 350, clientY: 100 });
    fireEvent.pointerMove(grip, { pointerId: 7, clientX: 374, clientY: 100 });
    fireEvent.pointerUp(grip, { pointerId: 7 });
    expect(prefs.get(PREFERENCE_KEYS.calculator)).toMatchObject({ end: DEFAULT_POS.end, width: 376 });
  });

  it("closes a minimized floating window on Escape and returns keyboard focus", async () => {
    await openCalc("en");
    await choose("calculator-floating");
    await click("calc-minimize");
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(screen.getByTestId("view-menu-button")).toHaveFocus());
    expect(screen.queryByTestId("calc-float")).toBeNull();
  });

  it("hides Float below the usable minimum and offers it again when the width returns", async () => {
    let width = 270;
    const original = HTMLElement.prototype.getBoundingClientRect;
    const rects = vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) {
      if (!this.classList.contains("app-main")) return original.call(this);
      return { x: 0, y: 0, top: 0, left: 0, right: width, bottom: 600, width, height: 600, toJSON: () => ({}) };
    });
    try {
      await openCalc("en");
      expect(screen.queryByTestId("calc-mode")).toBeNull();
      await click("view-menu-button");
      expect(screen.queryByTestId("view-menu-calculator-floating")).toBeNull();
      width = 720;
      fireEvent(window, new Event("resize"));
      await screen.findByTestId("view-menu-calculator-floating");
    } finally { rects.mockRestore(); }
  });

  it("chooses a clear interval between fields when the coarse starting points overlap", () => {
    const bounds = { left: 0, top: 0, right: 750, bottom: 320 };
    const position = chooseDefaultPosition(bounds, { w: 288, h: 320 }, false, [
      { left: 0, top: 0, right: 105, bottom: 320 },
      { left: 410, top: 0, right: 750, bottom: 320 },
    ]);
    const left = bounds.right - position.end - 288;
    expect(left).toBeGreaterThanOrEqual(105);
    expect(left + 288).toBeLessThanOrEqual(410);
  });
});

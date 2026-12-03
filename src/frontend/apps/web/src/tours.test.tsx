import { I18nProvider, PREFERENCE_KEYS, PreferenceStoreProvider, createMemoryPreferenceStore, useI18n, type Locale } from "@hasm/ui";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { Fragment } from "react";
import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { toursAr, toursEn } from "./messages.tours";
import type { Tour } from "./learning/tours";
import { LearningSettingsProvider } from "./learning/settings";
import { HelpMenu } from "./tours/HelpMenu";
import { TourOffer } from "./tours/TourOffer";
import { TourProvider } from "./tours/TourContext";

let perms = new Set<string>();
vi.mock("./auth", () => ({ useAuth: () => ({ can: (p: string) => perms.has(p) }) }));

const L = (ar: string, en: string) => ({ ar, en });
const tour: Tour = {
  id: "t.journal", pageId: "accounting.journal", featureId: "journal-entries", contentVersion: 1, appliesFrom: "1.0.0", sources: ["fixture"], title: L("إدخال قيد", "Journal entry"),
  steps: [
    { target: "date", title: L("التاريخ", "Date"), body: L("اختر التاريخ", "Pick the date") },
    { target: "lines", title: L("الأسطر", "Lines"), body: L("أضف الأسطر", "Add lines") },
    { target: "post", title: L("الترحيل", "Post"), body: L("زر الترحيل", "The Post button"), requiresPermission: "company.journal.post" },
  ],
};

const clicked = vi.fn();
function Page() {
  return (
    <div>
      <input data-tour="date" defaultValue="2026-11-10" onClick={clicked} onFocus={clicked} />
      <div data-tour="lines" onClick={clicked}>lines</div>
      <button type="button" data-tour="post" onClick={clicked}>post</button>
    </div>
  );
}
function LangButton() { const { setLocale } = useI18n(); return <button type="button" data-testid="to-en" onClick={() => setLocale("en")}>en</button>; }
function mount(opts: { locale?: Locale; extra?: React.ReactNode; tours?: Tour[]; store?: ReturnType<typeof createMemoryPreferenceStore>; page?: boolean; firstVisit?: boolean } = {}) {
  const store = opts.store ?? createMemoryPreferenceStore();
  if (opts.firstVisit !== false && store.get(PREFERENCE_KEYS.learningFirstVisit) === undefined) store.set(PREFERENCE_KEYS.learningFirstVisit, true);   // the offer is the user's own opt-in (slice 6a)
  const ui = render(
    <I18nProvider catalog={catalog} defaultLocale={opts.locale ?? "en"}>
      <PreferenceStoreProvider store={store}>
        <LearningSettingsProvider>
          <TourProvider tours={opts.tours ?? [tour]}>
            <HelpMenu />
            <TourOffer />
            {opts.page === false ? null : <Page />}
            {opts.extra}
          </TourProvider>
        </LearningSettingsProvider>
      </PreferenceStoreProvider>
    </I18nProvider>,
  );
  return { store, ...ui };
}
/** What the walkthrough engine stored: everything except the learning choices themselves and the migration marker (those are the user's settings, not tour state). */
const stored = (s: ReturnType<typeof createMemoryPreferenceStore>) => Object.fromEntries(Object.entries(s.snapshot()).filter(([k]) => !k.startsWith("learning.")));
const open = async () => { await userEvent.click(screen.getByTestId("help-menu-button")); await userEvent.click(await screen.findByTestId("help-tour-t.journal")); return screen.findByTestId("tour-popover"); };

beforeEach(() => { perms = new Set(["company.journal.post"]); clicked.mockClear(); localStorage.clear(); window.location.hash = "#/accounting/journal"; });
afterEach(() => { vi.restoreAllMocks(); });

describe("walkthrough engine (W4-S1)", () => {
  it("offers an undismissed tour, never starts on its own, and 'Not now' stores ONLY the dismissed tour id", async () => {
    const { store } = mount();
    expect(await screen.findByTestId("tour-offer")).toBeInTheDocument();
    expect(screen.queryByTestId("tour-popover")).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Not now" }));
    expect(screen.queryByTestId("tour-offer")).toBeNull();
    expect(stored(store)).toEqual({ [PREFERENCE_KEYS.tours]: { dismissed: ["t.journal"] } });   // no progress, step, count or time
    expect(clicked).not.toHaveBeenCalled();
  });

  it("is restartable from the Help menu after being dismissed; walks the steps with Next and Back, announces the step, and ends with focus back on the Help button", async () => {
    mount({ store: createMemoryPreferenceStore({ [PREFERENCE_KEYS.tours]: { dismissed: ["t.journal"] } }) });
    expect(screen.queryByTestId("tour-offer")).toBeNull();                                          // dismissed: not offered again
    await userEvent.click(screen.getByTestId("help-menu-button"));
    expect(await screen.findByRole("menuitem", { name: /Restart walkthrough: Journal entry/ })).toBeInTheDocument();
    await userEvent.click(screen.getByRole("menuitem"));
    const pop = await screen.findByTestId("tour-popover");
    expect(pop).toHaveAttribute("role", "dialog"); expect(pop).toHaveAttribute("aria-modal", "false");
    expect(pop).toHaveFocus();
    expect(screen.getByText("Date")).toBeInTheDocument();
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 1 of 3");
    await userEvent.click(screen.getByRole("button", { name: "Next" }));
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 2 of 3");
    await userEvent.click(screen.getByRole("button", { name: "Back" }));
    expect(screen.getByText("Date")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Next" }));
    await userEvent.click(screen.getByRole("button", { name: "Next" }));
    expect(screen.getByText("The Post button")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Finish" }));
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
    await waitFor(() => expect(screen.getByTestId("help-menu-button")).toHaveFocus());
  });

  it("Escape and Close end it at any step; the arrows mirror in Arabic (right-to-left): Left is next", async () => {
    mount({ locale: "ar" });
    await userEvent.click(screen.getByTestId("help-menu-button"));
    await userEvent.click(await screen.findByRole("menuitem"));
    const pop = await screen.findByTestId("tour-popover");
    expect(pop).toHaveAttribute("dir", "rtl");
    expect(screen.getByText("التاريخ")).toBeInTheDocument();
    fireEvent.keyDown(pop, { key: "ArrowLeft" });
    expect(screen.getByText("الأسطر")).toBeInTheDocument();
    fireEvent.keyDown(pop, { key: "ArrowRight" });
    expect(screen.getByText("التاريخ")).toBeInTheDocument();
    fireEvent.keyDown(pop, { key: "Escape" });
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
  });

  it("skips a step without permission and a step whose target is not on the screen; with nothing showable no tour is offered or listed", async () => {
    perms = new Set();                                                                                  // no Post permission
    const first = mount();
    await open();
    await userEvent.click(screen.getByRole("button", { name: "Next" }));
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 2 of 2");                          // the Post step is not shown
    await userEvent.click(screen.getByRole("button", { name: "Finish" }));
    first.unmount();
    // no target of the tour is on the screen (W4-S2): the tour is neither listed nor offered
    const gone = mount({ tours: [{ ...tour, steps: [{ target: "nowhere", title: L("أ", "A"), body: L("ب", "B") }] }], page: false });
    expect(screen.queryByTestId("help-menu-button")).toBeNull();
    expect(screen.queryByTestId("tour-offer")).toBeNull();
    gone.unmount();
    // every step needs a permission the user lacks: no Help entry and no offer
    mount({ tours: [{ ...tour, steps: [{ ...tour.steps[2]!, requiresPermission: "company.journal.post" }] }] });
    expect(screen.queryByTestId("help-menu-button")).toBeNull();
    expect(screen.queryByTestId("tour-offer")).toBeNull();
  });

  it("never acts on the page: no request at all, no click or focus event on a target, no value changed, from the first step to the last (A17)", async () => {
    const fetchSpy = vi.fn(); vi.stubGlobal("fetch", fetchSpy);
    const xhr = vi.spyOn(XMLHttpRequest.prototype, "open");
    mount();
    const date = document.querySelector<HTMLInputElement>('[data-tour="date"]')!;
    await open();
    for (let i = 0; i < 2; i++) await userEvent.click(screen.getByRole("button", { name: "Next" }));
    await userEvent.click(screen.getByRole("button", { name: "Finish" }));
    expect(fetchSpy).not.toHaveBeenCalled(); expect(xhr).not.toHaveBeenCalled();
    expect(clicked).not.toHaveBeenCalled();
    expect(date.value).toBe("2026-11-10");
    vi.unstubAllGlobals();
  });

  it("ends when the page changes", async () => {
    mount();
    await open();
    act(() => { window.location.hash = "#/company/accounts"; window.dispatchEvent(new HashChangeEvent("hashchange")); });
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
    expect(screen.queryByTestId("help-menu-button")).toBeNull();                                         // the other page has no walkthrough
    act(() => { window.location.hash = "#/accounting/journal"; window.dispatchEvent(new HashChangeEvent("hashchange")); });
    await screen.findByTestId("help-menu-button");
    expect(screen.queryByTestId("tour-popover")).toBeNull();                                             // coming back does not resurrect it
  });


  it("skips a HIDDEN target (an inactive tab panel, a collapsed section) like a missing one, and drops a step whose target disappears while the tour runs", async () => {
    const hiddenTour: Tour = { ...tour, steps: [
      { target: "date", title: L("التاريخ", "Date"), body: L("أ", "A") },
      { target: "in-tab", title: L("داخل تبويب", "In a tab"), body: L("ب", "B") },
      { target: "lines", title: L("الأسطر", "Lines"), body: L("ج", "C") },
    ] };
    mount({ tours: [hiddenTour], extra: <div role="tabpanel" hidden><button type="button" data-tour="in-tab">x</button></div> });
    await open();
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 1 of 2");                          // the step in the inactive panel is neither shown nor counted
    await userEvent.click(screen.getByRole("button", { name: "Next" }));
    expect(screen.getByText("Lines")).toBeInTheDocument();
    // the current target is removed from the page while the tour runs: the step goes away and the tour ends when none is left
    act(() => { document.querySelector('[data-tour="lines"]')!.remove(); });
    await waitFor(() => expect(screen.getByText("Date")).toBeInTheDocument());
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 1 of 1");
    act(() => { document.querySelector('[data-tour="date"]')!.remove(); });
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
  });

  it("Escape closes the walkthrough even when the focus is in the page", async () => {
    mount();
    await open();
    (document.querySelector('[data-tour="date"]') as HTMLElement).focus();
    fireEvent.keyDown(document.querySelector('[data-tour="date"]')!, { key: "Escape" });
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
  });

  it("anchors the card to its target and does not cover it, keeping focus on the card (F-109)", async () => {
    const oldW = window.innerWidth, oldH = window.innerHeight;
    Object.defineProperty(window, "innerWidth", { configurable: true, value: 1366 }); Object.defineProperty(window, "innerHeight", { configurable: true, value: 768 });
    try {
    vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) {
      const r = this.getAttribute("data-tour") === "lines" ? { top: 100, left: 200, width: 700, height: 300 } : { top: 0, left: 0, width: 0, height: 0 };
      return { ...r, x: r.left, y: r.top, right: r.left + r.width, bottom: r.top + r.height, toJSON: () => ({}) } as DOMRect;
    });
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(180);
    mount();
    const pop = await open();
    await userEvent.click(screen.getByRole("button", { name: "Next" }));          // step 2 targets "lines"
    await waitFor(() => expect(pop).toHaveAttribute("data-anchored", "true"));
    const top = parseFloat(pop.style.top), left = parseFloat(pop.style.left), w = parseFloat(pop.style.width);
    const apart = top >= 100 + 300 + 4 || top + 180 <= 100 - 4 || left >= 200 + 700 + 4 || left + w <= 200 - 4;
    expect(apart).toBe(true);
    expect(pop).toHaveFocus();
    } finally { Object.defineProperty(window, "innerWidth", { configurable: true, value: oldW }); Object.defineProperty(window, "innerHeight", { configurable: true, value: oldH }); }
  });

  it("narrow viewports (48rem or less) keep the stylesheet's full-width bottom card: no inline position (F-109)", async () => {
    const oldW = window.innerWidth;
    Object.defineProperty(window, "innerWidth", { configurable: true, value: 600 });
    try {
      mount();
      const pop = await open();
      await userEvent.click(screen.getByRole("button", { name: "Next" }));
      expect(pop).toHaveAttribute("data-anchored", "false");
      expect(pop.getAttribute("style")).toBeNull();
    } finally { Object.defineProperty(window, "innerWidth", { configurable: true, value: oldW }); }
  });

  it("keeps the current step when the language is switched and shows it in the new language", async () => {
    mount({ locale: "ar", extra: <LangButton /> });
    await userEvent.click(screen.getByTestId("help-menu-button"));
    await userEvent.click(await screen.findByRole("menuitem"));
    await screen.findByTestId("tour-popover");
    await userEvent.click(screen.getByRole("button", { name: "التالي" }));
    expect(screen.getByText("الأسطر")).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("to-en"));
    expect(await screen.findByText("Lines")).toBeInTheDocument();
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 2 of 3");
    expect(screen.getByTestId("tour-popover")).toHaveAttribute("dir", "ltr");
  });

  it("is in-memory state of the shell: when the shell remounts (company switch, sign-out) no walkthrough is running afterwards, and nothing but the dismissed ids was stored", async () => {
    const store = createMemoryPreferenceStore();
    const tree = (epoch: number) => (
      <I18nProvider catalog={catalog} defaultLocale="en"><PreferenceStoreProvider store={store}>
        <Fragment key={epoch}><TourProvider tours={[tour]}><HelpMenu /><Page /></TourProvider></Fragment>
      </PreferenceStoreProvider></I18nProvider>
    );
    const ui = render(tree(1));
    await open();
    ui.rerender(tree(2));                                                                                  // the shell epoch changed
    expect(screen.queryByTestId("tour-popover")).toBeNull();
    expect(stored(store)).toEqual({});                                                                     // an interrupted tour recorded nothing
  });

  it("is accessible as a non-modal dialog: named and described, buttons with names, polite live counter, no focus trap, language and direction set", async () => {
    mount();
    const pop = await open();
    expect(pop.getAttribute("aria-labelledby")).toBe("tour-step-title"); expect(document.getElementById("tour-step-title")!.textContent).toBe("Date");
    expect(pop.getAttribute("aria-describedby")).toBe("tour-step-body"); expect(document.getElementById("tour-step-body")!.textContent).toBe("Pick the date");
    expect(screen.getByTestId("tour-counter")).toHaveAttribute("aria-live", "polite");
    for (const b of pop.querySelectorAll("button")) expect(b.textContent!.trim().length).toBeGreaterThan(0);
    expect(pop).toHaveAttribute("lang", "en");
    (document.querySelector('[data-tour="date"]') as HTMLElement).focus();                                  // the page stays operable: focus can leave the popover
    expect(document.activeElement).toBe(document.querySelector('[data-tour="date"]'));
    expect(screen.getByTestId("tour-ring")).toHaveAttribute("aria-hidden", "true");
  });

  it("never animates (reduced motion by construction): the scroll is instant and no tour or help rule has a transition or animation", async () => {
    const scroll = vi.fn(); Element.prototype.scrollIntoView = scroll;
    mount();
    await open();
    expect(scroll).toHaveBeenCalledWith(expect.objectContaining({ behavior: "auto" }));
    const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8");
    const rules = css.split("\n").filter((l) => /^\.(tour-|help-menu)/.test(l));
    expect(rules.length).toBeGreaterThan(5);
    for (const r of rules) expect(r).not.toMatch(/transition|animation/);
  });

  it("the walkthrough stylesheet only uses tokens that exist (an undefined variable without a fallback silently drops the border or outline)", () => {
    const here = dirname(fileURLToPath(import.meta.url));
    const css = readFileSync(join(here, "app.css"), "utf8");
    const tokens = readFileSync(join(here, "../../../packages/ui/src/tokens.css"), "utf8");
    const defined = new Set([...(tokens + css).matchAll(/(--[a-z0-9-]+)\s*:/g)].map((m) => m[1]));
    const rules = css.split("\n").filter((l) => /^\.(tour-|help-menu)/.test(l));
    for (const r of rules) for (const m of r.matchAll(/var\((--[a-z0-9-]+)(,[^)]*)?\)/g)) expect(defined.has(m[1]!) || !!m[2], `${m[1]} in ${r.slice(0, 40)}`).toBe(true);
  });

  it("treats the stored value as untrusted input", async () => {
    mount({ store: createMemoryPreferenceStore({ [PREFERENCE_KEYS.tours]: { dismissed: [7, null, { a: 1 }, "x".repeat(100)] } }) });
    expect(await screen.findByTestId("tour-offer")).toBeInTheDocument();
  });

  it("has the same texts and placeholders in Arabic and English", () => {
    expect(Object.keys(toursAr).sort()).toEqual(Object.keys(toursEn).sort());
    const ph = (s: string) => (s.match(/\{\w+\}/g) ?? []).sort().join();
    for (const k of Object.keys(toursAr)) expect(ph(toursAr[k]!), k).toBe(ph(toursEn[k]!));
  });
});

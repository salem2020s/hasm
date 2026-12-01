import { I18nProvider, PREFERENCE_KEYS, PreferenceStoreProvider, createMemoryPreferenceStore, type Locale } from "@hasm/ui";
import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { toursAr, toursEn } from "./messages.tours";
import type { Tour } from "./learning/tours";
import { HelpMenu } from "./tours/HelpMenu";
import { TourOffer } from "./tours/TourOffer";
import { TourProvider } from "./tours/TourContext";

let perms = new Set<string>();
vi.mock("./auth", () => ({ useAuth: () => ({ can: (p: string) => perms.has(p) }) }));

const L = (ar: string, en: string) => ({ ar, en });
const tour: Tour = {
  id: "t.journal", pageId: "accounting.journal", title: L("إدخال قيد", "Journal entry"),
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
function mount(opts: { locale?: Locale; tours?: Tour[]; store?: ReturnType<typeof createMemoryPreferenceStore>; page?: boolean } = {}) {
  const store = opts.store ?? createMemoryPreferenceStore();
  const ui = render(
    <I18nProvider catalog={catalog} defaultLocale={opts.locale ?? "en"}>
      <PreferenceStoreProvider store={store}>
        <TourProvider tours={opts.tours ?? [tour]}>
          <HelpMenu />
          <TourOffer />
          {opts.page === false ? null : <Page />}
        </TourProvider>
      </PreferenceStoreProvider>
    </I18nProvider>,
  );
  return { store, ...ui };
}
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
    expect(store.snapshot()).toEqual({ [PREFERENCE_KEYS.tours]: { dismissed: ["t.journal"] } });   // no progress, step, count or time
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
    // no target of the tour is on the screen: starting it shows nothing
    const gone = mount({ tours: [{ ...tour, steps: [{ target: "nowhere", title: L("أ", "A"), body: L("ب", "B") }] }], page: false });
    await userEvent.click(screen.getByTestId("help-menu-button"));
    await userEvent.click(await screen.findByRole("menuitem"));
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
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

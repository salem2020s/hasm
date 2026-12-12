import { I18nProvider, PreferenceStoreProvider, PREFERENCE_KEYS, clearWorkspacePreferences, createMemoryPreferenceStore, type PreferenceStore } from "@hasm/ui";
import type { LowStockPage } from "@hasm/api-client";
import { ApiError } from "@hasm/api-client";
import { act, render, screen } from "@testing-library/react";
import { useLayoutEffect } from "react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { LowStockWidget } from "./widgets/LowStockWidget";
import type { WidgetDef } from "./widgets/registry";
import { WidgetsPanel } from "./widgets/WidgetsPanel";

const auth = { user: { id: "u1" } as { id: string } | null, companyId: "c1" as string | null, canAny: (_p: string) => true, api: {} as never, handleError: vi.fn() };
vi.mock("./auth", () => ({ useAuth: () => auth }));
vi.mock("./useDisplayFormat", () => ({ useDisplayFormat: () => ({ format: { dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null }, settings: null }) }));

const defs: WidgetDef[] = [
  { id: "alpha", titleKey: "widgets.lowstock.title", allowed: () => true, render: () => <p data-testid="body-alpha">alpha body</p> },
  { id: "beta", titleKey: "widgets.title", allowed: (can) => can("beta.view"), render: () => <p data-testid="body-beta">beta body</p> },
  { id: "gamma", titleKey: "widgets.refresh", allowed: () => true, render: () => <p data-testid="body-gamma">gamma body</p> },
];
let prefs: PreferenceStore;
let subs: (() => void)[];
const mount = (locale: "en" | "ar" = "en") => {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WidgetsPanel defs={defs} /></PreferenceStoreProvider></I18nProvider>);
};
const order = () => Array.from(document.querySelectorAll("[data-testid^='widget-'][aria-labelledby]")).map((e) => e.getAttribute("data-testid"));
const stored = () => prefs.get(PREFERENCE_KEYS.workspaceWidgets) as { ids: string[] } | undefined;

beforeEach(() => {
  subs = [];
  prefs = Object.assign(createMemoryPreferenceStore(), { subscribe: (l: () => void) => { subs.push(l); return () => undefined; } });
  auth.user = { id: "u1" }; auth.companyId = "c1"; auth.canAny = (p) => p !== "beta.view";
});

describe("widget framework (W2-S6)", () => {
  it("shows every available widget by default, in registry order; a widget the user may not use is neither shown nor offered", () => {
    mount();
    expect(order()).toEqual(["widget-alpha", "widget-gamma"]);
    expect(screen.queryByTestId("body-beta")).toBeNull();
    expect(screen.queryByTestId("widget-add-beta")).toBeNull();
    expect(stored()).toBeUndefined();   // nothing is written for the default
  });

  it("removes a widget, offers it again, adds it back at the end, and resets to the default", async () => {
    mount();
    await userEvent.click(screen.getByTestId("widget-remove-alpha"));
    expect(order()).toEqual(["widget-gamma"]);
    expect(stored()).toEqual({ ids: ["gamma"] });
    expect(screen.getByTestId("widgets-panel")).toHaveFocus();   // focus is not lost to the page body
    await userEvent.click(screen.getByTestId("widget-add-alpha"));
    expect(order()).toEqual(["widget-gamma", "widget-alpha"]);
    expect(stored()).toEqual({ ids: ["gamma", "alpha"] });
    await userEvent.click(screen.getByTestId("widgets-reset"));
    expect(order()).toEqual(["widget-alpha", "widget-gamma"]);
    expect(stored()).toBeUndefined();
  });

  it("reorders with keyboard-operable buttons; the first cannot move up and the last cannot move down", async () => {
    mount();
    expect(screen.getByTestId("widget-up-alpha")).toBeDisabled();
    expect(screen.getByTestId("widget-down-gamma")).toBeDisabled();
    screen.getByTestId("widget-down-alpha").focus();
    await userEvent.keyboard("{Enter}");
    expect(order()).toEqual(["widget-gamma", "widget-alpha"]);
    expect(stored()).toEqual({ ids: ["gamma", "alpha"] });
    expect(screen.getByTestId("widget-up-alpha")).toHaveAccessibleName("Move Items below minimum stock up");
    expect(screen.getByTestId("widget-up-alpha")).toHaveFocus();   // alpha is now last: its "down" button is disabled, so focus moved to the still-enabled "up" button
    await userEvent.keyboard("{Enter}");
    expect(order()).toEqual(["widget-alpha", "widget-gamma"]);
    expect(screen.getByTestId("widget-down-alpha")).toHaveFocus();   // and back at the top: "up" is disabled, focus is on "down"
  });

  it("applies a stored order, ignores unknown or unavailable stored ids and never reveals them", () => {
    prefs.set(PREFERENCE_KEYS.workspaceWidgets, { ids: ["gamma", "beta", "ghost", "alpha"] });
    mount();
    expect(order()).toEqual(["widget-gamma", "widget-alpha"]);
    expect(screen.queryByTestId("body-beta")).toBeNull();
  });

  it("a malformed stored value is the default", () => {
    prefs.set(PREFERENCE_KEYS.workspaceWidgets, { ids: "alpha" });
    mount();
    expect(order()).toEqual(["widget-alpha", "widget-gamma"]);
  });

  it("another user's layout is never shown: a wipe at sign-out / user switch is re-read (isolation)", async () => {
    prefs.set(PREFERENCE_KEYS.workspaceWidgets, { ids: ["gamma"] });
    mount();
    expect(order()).toEqual(["widget-gamma"]);
    clearWorkspacePreferences(prefs);
    expect(prefs.get(PREFERENCE_KEYS.workspaceWidgets)).toBeUndefined();
    await act(async () => { subs.forEach((l) => l()); });
    expect(order()).toEqual(["widget-alpha", "widget-gamma"]);   // the next user starts from the default
    expect(stored()).toBeUndefined();                            // and the re-read wrote nothing back
  });

  it("clearWorkspacePreferences removes both bottom-panel keys", () => {
    prefs.set(PREFERENCE_KEYS.workspaceWidgets, { ids: ["alpha"] });
    prefs.set(PREFERENCE_KEYS.workspaceBottom, { calculator: true, widgets: true });
    clearWorkspacePreferences(prefs);
    expect(prefs.get(PREFERENCE_KEYS.workspaceWidgets)).toBeUndefined();
    expect(prefs.get(PREFERENCE_KEYS.workspaceBottom)).toBeUndefined();
  });

  it("is Arabic with Arabic labels", () => {
    mount("ar");
    expect(screen.getByTestId("widget-remove-alpha")).toHaveAccessibleName("إزالة مواد تحت الحد الأدنى للمخزون");
  });
});

const row = (over: Record<string, unknown> = {}) => ({ itemId: "i1", itemCode: "A-1", itemNameAr: "قلم", itemNameEn: "Pen", warehouseId: "w1", warehouseCode: "W1", warehouseNameAr: "الرئيسي", warehouseNameEn: "Main", baseUnitCode: "PCS", minQuantity: 10, onHandQuantity: 4, availableQuantity: null, availableQuantityReason: "reservations_not_implemented", shortfall: 6, thresholdRevision: 1, ...over });
const page = (items: unknown[], total = items.length) => ({ total, items }) as unknown as LowStockPage;
const deferred = <T,>() => { let resolve!: (v: T) => void; let reject!: (e: unknown) => void; const promise = new Promise<T>((res, rej) => { resolve = res; reject = rej; }); return { promise, resolve, reject }; };
const widget = (api: unknown, owner: string, onError?: (e: unknown) => void) =>
  <I18nProvider catalog={catalog}><LowStockWidget api={api as never} owner={owner} onError={onError} /></I18nProvider>;

describe("low-stock widget isolation (W2-S6)", () => {
  beforeEach(() => localStorage.setItem("hasm.locale", "en"));

  it("the scroll group carries the only accessible name; the inner table is not named a second time", async () => {
    const listLowStock = vi.fn().mockResolvedValue(page([row()]));
    render(widget({ listLowStock }, "userA:c1"));
    const table = await screen.findByTestId("widget-lowstock-table");
    expect(table).not.toHaveAttribute("aria-label");
    expect(screen.getAllByLabelText(catalog.en["widgets.lowstock.title"]!)).toHaveLength(1);
    expect(screen.getByRole("group", { name: catalog.en["widgets.lowstock.title"]! })).toBeInTheDocument();
  });

  it("a late answer of the previous user is dropped and never shown to the next user (token check after the await)", async () => {
    const a = deferred<LowStockPage>();
    const b = deferred<LowStockPage>();
    const listLowStock = vi.fn().mockReturnValueOnce(a.promise).mockReturnValueOnce(b.promise);
    const { rerender } = render(widget({ listLowStock }, "userA:c1"));
    rerender(widget({ listLowStock }, "userB:c1"));
    expect(listLowStock).toHaveBeenCalledTimes(2);
    await act(async () => { a.resolve(page([row({ itemCode: "SECRET-A" })])); });
    expect(screen.queryByText(/SECRET-A/)).toBeNull();
    expect(screen.getByTestId("widget-lowstock-loading")).toBeInTheDocument();
    await act(async () => { b.resolve(page([row({ itemCode: "B-OK" })])); });
    expect(screen.getByText(/B-OK/)).toBeInTheDocument();
    expect(screen.queryByText(/SECRET-A/)).toBeNull();
  });

  it("the rows of another company are not shown while the new owner's request is running, and a late failure of the old owner does not raise an error", async () => {
    const a = deferred<LowStockPage>();
    const b = deferred<LowStockPage>();
    const onError = vi.fn();
    const listLowStock = vi.fn().mockResolvedValueOnce(page([row({ itemCode: "CO1-ITEM" })])).mockReturnValueOnce(a.promise).mockReturnValueOnce(b.promise);
    const { rerender } = render(widget({ listLowStock }, "u1:c1", onError));
    expect(await screen.findByText(/CO1-ITEM/)).toBeInTheDocument();
    rerender(widget({ listLowStock }, "u1:c2", onError));
    expect(screen.queryByText(/CO1-ITEM/)).toBeNull();
    rerender(widget({ listLowStock }, "u2:c2", onError));
    await act(async () => { a.reject(new Error("late")); });
    expect(onError).not.toHaveBeenCalled();
    expect(screen.queryByTestId("widget-lowstock-error")).toBeNull();
    await act(async () => { b.resolve(page([])); });
    expect(screen.getByTestId("widget-lowstock-empty")).toBeInTheDocument();
  });

  it("an answer arriving after the widget was unmounted (sign-out) changes nothing and throws nothing", async () => {
    const a = deferred<LowStockPage>();
    const listLowStock = vi.fn().mockReturnValue(a.promise);
    const spy = vi.spyOn(console, "error").mockImplementation(() => undefined);
    const { unmount } = render(widget({ listLowStock }, "u1:c1"));
    unmount();
    await act(async () => { a.resolve(page([row()])); });
    expect(spy).not.toHaveBeenCalled();
    spy.mockRestore();
  });

  it("the previous owner's rows are not even committed for one frame after a user or company change (render-time owner check)", async () => {
    const listLowStock = vi.fn().mockResolvedValueOnce(page([row({ itemCode: "CO1-ITEM" })])).mockReturnValue(new Promise(() => undefined));
    const frames: string[] = [];
    const Probe = ({ box }: { box: React.RefObject<HTMLDivElement | null> }) => { useLayoutEffect(() => { frames.push(box.current?.textContent ?? ""); }); return null; };
    const box = { current: null as HTMLDivElement | null };
    const tree = (owner: string) => <I18nProvider catalog={catalog}><div ref={box}><LowStockWidget api={{ listLowStock } as never} owner={owner} /></div><Probe box={box} /></I18nProvider>;
    const { rerender } = render(tree("u1:c1"));
    expect(await screen.findByText(/CO1-ITEM/)).toBeInTheDocument();
    frames.length = 0;
    rerender(tree("u1:c2"));
    expect(frames.length).toBeGreaterThan(0);
    for (const f of frames) expect(f).not.toContain("CO1-ITEM");   // every committed frame after the change, the first one included
  });

  it("an older request that answers AFTER a newer one never overwrites it (ticket check)", async () => {
    const first = deferred<LowStockPage>();
    const second = deferred<LowStockPage>();
    const listLowStock = vi.fn().mockReturnValueOnce(first.promise).mockReturnValueOnce(second.promise);
    render(widget({ listLowStock }, "u1:c1"));
    expect(listLowStock).toHaveBeenCalledTimes(1);
    await userEvent.click(screen.getByTestId("widget-lowstock-refresh"));   // refreshing while the first request is still running: two overlapping requests
    expect(listLowStock).toHaveBeenCalledTimes(2);
    await act(async () => { second.resolve(page([row({ itemCode: "NEW" })])); });
    await act(async () => { first.resolve(page([row({ itemCode: "OLD" })])); });
    expect(screen.getByText(/NEW/)).toBeInTheDocument();
    expect(screen.queryByText(/OLD/)).toBeNull();
  });
});

describe("low-stock widget display (W2-S6)", () => {
  it.each([["en", "Not tracked (no reservations yet)"], ["ar", "غير متتبَّع (لا حجوزات بعد)"]] as const)("%s: a null available quantity reads as 'not tracked', never blank or 0", async (loc, text) => {
    localStorage.setItem("hasm.locale", loc);
    const listLowStock = vi.fn().mockResolvedValue(page([row()]));
    render(widget({ listLowStock }, "u1:c1"));
    const cell = await screen.findByTestId("lowstock-available-A-1-W1");
    expect(cell).toHaveTextContent(text);
    expect(cell.textContent).not.toMatch(/^\s*0?\s*$/);
    expect(cell.textContent).not.toMatch(/\b0\b/);
  });

  it("shows a known available quantity as a number with its unit", async () => {
    localStorage.setItem("hasm.locale", "en");
    render(widget({ listLowStock: vi.fn().mockResolvedValue(page([row({ availableQuantity: 3.5 })])) }, "u1:c1"));
    expect(await screen.findByTestId("lowstock-available-A-1-W1")).toHaveTextContent("3.5 PCS");
  });

  it("shows how many more exist, an empty message, and the failure message with the shared error handler", async () => {
    localStorage.setItem("hasm.locale", "en");
    const { unmount } = render(widget({ listLowStock: vi.fn().mockResolvedValue(page([row()], 25)) }, "u1:c1"));
    expect(await screen.findByTestId("widget-lowstock-more")).toHaveTextContent("Showing 1 of 25");
    await userEvent.click(screen.getByTestId("widget-lowstock-open-balances"));
    expect(window.location.hash).toBe("#/inventory/stock-balances");
    unmount();
    const onError = vi.fn();
    const boom = new Error("boom");
    render(widget({ listLowStock: vi.fn().mockRejectedValue(boom) }, "u1:c1", onError));
    expect(await screen.findByTestId("widget-lowstock-error")).toBeInTheDocument();
    expect(onError).toHaveBeenCalledWith(boom);
  });

  it("a user with the permission but no visible warehouse (403) sees an empty explanation, not an error, and the shared error handler is not called", async () => {
    localStorage.setItem("hasm.locale", "en");
    const onError = vi.fn();
    render(widget({ listLowStock: vi.fn().mockRejectedValue(new ApiError(403, "forbidden")) }, "u1:c1", onError));
    expect(await screen.findByTestId("widget-lowstock-no-warehouse")).toHaveTextContent("no warehouse");
    expect(screen.queryByTestId("widget-lowstock-error")).toBeNull();
    expect(onError).not.toHaveBeenCalled();
  });

  it("a 403 that is the second-factor enrolment refusal still goes to the shared handler", async () => {
    localStorage.setItem("hasm.locale", "en");
    const onError = vi.fn();
    render(widget({ listLowStock: vi.fn().mockRejectedValue(new ApiError(403, "mfa_enrolment_required")) }, "u1:c1", onError));
    expect(await screen.findByTestId("widget-lowstock-error")).toBeInTheDocument();
    expect(onError).toHaveBeenCalled();
  });

  it("requests the list once (no polling) and again only on refresh", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      localStorage.setItem("hasm.locale", "en");
      const listLowStock = vi.fn().mockResolvedValue(page([]));
      render(widget({ listLowStock }, "u1:c1"));
      await screen.findByTestId("widget-lowstock-empty");
      await act(async () => { vi.advanceTimersByTime(10 * 60_000); });
      expect(listLowStock).toHaveBeenCalledTimes(1);
      expect(listLowStock).toHaveBeenCalledWith({ limit: 10 });
      await userEvent.click(screen.getByTestId("widget-lowstock-refresh"));
      expect(listLowStock).toHaveBeenCalledTimes(2);
    } finally { vi.useRealTimers(); }
  });
});

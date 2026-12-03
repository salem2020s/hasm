import { readFileSync } from "node:fs";
import { join } from "node:path";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { I18nProvider, Tabs, useI18n, type TabItem } from "./index";

const catalog = {
  ar: { "tabs.unsaved": "تغييرات غير محفوظة", "tabs.has_errors": "يحتوي على أخطاء" },
  en: { "tabs.unsaved": "unsaved changes", "tabs.has_errors": "contains errors" },
};

function Form({ extra }: { extra?: Partial<Record<string, Partial<TabItem>>> }) {
  const [name, setName] = useState("");
  return (
    <Tabs label="Item" tabs={[
      { id: "general", label: "General", content: <input aria-label="Name" value={name} onChange={(e) => setName(e.target.value)} />, ...extra?.general },
      { id: "units", label: "Units", content: <input aria-label="Factor" defaultValue="" />, ...extra?.units },
      { id: "barcodes", label: "Barcodes", content: <input aria-label="Barcode" />, ...extra?.barcodes },
      { id: "tracking", label: "Tracking", content: <input aria-label="Flag" />, ...extra?.tracking },
    ]} />
  );
}
const setup = (locale: "ar" | "en", extra?: Parameters<typeof Form>[0]["extra"]) => {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog}><Form extra={extra} /></I18nProvider>);
};
const tab = (n: string) => screen.getByRole("tab", { name: new RegExp(n) });

describe("Tabs", () => {
  beforeEach(() => localStorage.clear());

  it("uses accessible tab semantics and switches the visible panel on click", async () => {
    setup("en");
    expect(screen.getByRole("tablist", { name: "Item" })).toBeInTheDocument();
    expect(tab("General")).toHaveAttribute("aria-selected", "true");
    expect(tab("General")).toHaveAttribute("aria-controls", screen.getByRole("tabpanel", { name: /General/ }).id);
    await userEvent.click(tab("Units"));
    expect(tab("Units")).toHaveAttribute("aria-selected", "true");
    expect(tab("General")).toHaveAttribute("aria-selected", "false");
    expect(screen.getByRole("tabpanel", { name: /Units/ })).toBeVisible();
    expect(screen.queryByRole("tabpanel", { name: /General/ })).toBeNull(); // hidden panels are not exposed
  });

  it("keeps unsaved input in every panel when switching tabs (panels stay mounted)", async () => {
    setup("en");
    await userEvent.type(screen.getByLabelText("Name"), "Widget");
    await userEvent.click(tab("Units"));
    await userEvent.type(screen.getByLabelText("Factor"), "12");
    await userEvent.click(tab("Barcodes"));
    await userEvent.click(tab("General"));
    expect(screen.getByLabelText("Name")).toHaveValue("Widget");
    await userEvent.click(tab("Units"));
    expect(screen.getByLabelText("Factor")).toHaveValue("12");
  });

  it("makes fields of inactive panels unreachable by keyboard (inert)", async () => {
    setup("en");
    const hidden = document.querySelector<HTMLElement>('[role="tabpanel"][hidden]')!;
    for (let i = 0; i < 12; i++) { await userEvent.tab(); expect(hidden.contains(document.activeElement)).toBe(false); }
  });

  it("shows error and unsaved indicators with text for assistive technology, on the right tabs only", () => {
    setup("en", { units: { invalid: true }, barcodes: { dirty: true } });
    expect(tab("Units")).toHaveTextContent("contains errors");
    expect(tab("Units").classList.contains("has-error")).toBe(true);
    expect(tab("Barcodes")).toHaveTextContent("unsaved changes");
    expect(tab("General")).not.toHaveTextContent("contains errors");
    expect(tab("General")).not.toHaveTextContent("unsaved changes");
  });

  it("indicators are translated with the language", () => {
    setup("ar", { units: { invalid: true } });
    expect(tab("Units")).toHaveTextContent("يحتوي على أخطاء");
  });

  it("LTR keyboard: ArrowRight moves forward, ArrowLeft back, Home/End jump, with roving tabindex and wrap-around", async () => {
    setup("en");
    tab("General").focus();
    await userEvent.keyboard("{ArrowRight}");
    await waitFor(() => expect(tab("Units")).toHaveFocus());
    expect(tab("Units")).toHaveAttribute("aria-selected", "true");
    expect(tab("Units")).toHaveAttribute("tabindex", "0");
    expect(tab("General")).toHaveAttribute("tabindex", "-1");
    await userEvent.keyboard("{End}");
    await waitFor(() => expect(tab("Tracking")).toHaveFocus());
    await userEvent.keyboard("{ArrowRight}");
    await waitFor(() => expect(tab("General")).toHaveFocus());
    await userEvent.keyboard("{ArrowLeft}");
    await waitFor(() => expect(tab("Tracking")).toHaveFocus());
    await userEvent.keyboard("{Home}");
    await waitFor(() => expect(tab("General")).toHaveFocus());
  });

  it("RTL keyboard is mirrored: ArrowLeft moves forward, ArrowRight back", async () => {
    setup("ar");
    expect(document.documentElement.dir).toBe("rtl");
    tab("General").focus();
    await userEvent.keyboard("{ArrowLeft}");
    await waitFor(() => expect(tab("Units")).toHaveFocus());
    await userEvent.keyboard("{ArrowRight}");
    await waitFor(() => expect(tab("General")).toHaveFocus());
  });

  it("skips disabled tabs and never activates them", async () => {
    setup("en", { units: { disabled: true } });
    expect(tab("Units")).toBeDisabled();
    tab("General").focus();
    await userEvent.keyboard("{ArrowRight}");
    await waitFor(() => expect(tab("Barcodes")).toHaveFocus());
    await userEvent.click(tab("Units"));
    expect(tab("Units")).toHaveAttribute("aria-selected", "false");
  });

  it("supports controlled use: the owner decides the active tab", async () => {
    const onChange = vi.fn();
    render(<I18nProvider catalog={catalog}><Tabs label="X" value="b" onChange={onChange} tabs={[{ id: "a", label: "A", content: "a" }, { id: "b", label: "B", content: "b" }]} /></I18nProvider>);
    expect(tab("B")).toHaveAttribute("aria-selected", "true");
    await userEvent.click(tab("A"));
    expect(onChange).toHaveBeenCalledWith("a");
    expect(tab("B")).toHaveAttribute("aria-selected", "true"); // not changed until the owner changes `value`
  });

  it("behaves identically inside the Tauri desktop shell (no platform-specific code path)", async () => {
    (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__ = {};
    try {
      setup("en");
      await userEvent.type(screen.getByLabelText("Name"), "W");
      fireEvent.click(tab("Units"));
      fireEvent.click(tab("General"));
      expect(screen.getByLabelText("Name")).toHaveValue("W");
    } finally { delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__; }
  });

  describe("keyboard focus never races with the user (no deferred focus)", () => {
    afterEach(() => vi.unstubAllGlobals());
    const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));
    /** Animation frames that arrive late (a busy or throttled window): 100 ms instead of ~16 ms. */
    const slowFrames = () => {
      const raf = vi.fn((cb: FrameRequestCallback) => window.setTimeout(() => cb(performance.now()), 100));
      vi.stubGlobal("requestAnimationFrame", raf);
      vi.stubGlobal("cancelAnimationFrame", (id: number) => window.clearTimeout(id));
      return raf;
    };

    it("moves focus to the chosen tab synchronously with the key press, even when animation frames are slow", () => {
      slowFrames();
      setup("en");
      tab("General").focus();
      fireEvent.keyDown(tab("General"), { key: "ArrowRight" });
      expect(tab("Units")).toHaveFocus(); // no waiting: nothing is left pending
      expect(tab("Units")).toHaveAttribute("aria-selected", "true");
      fireEvent.keyDown(tab("Units"), { key: "End" });
      expect(tab("Tracking")).toHaveFocus();
      fireEvent.keyDown(tab("Tracking"), { key: "Home" });
      expect(tab("General")).toHaveFocus();
    });

    it("does not steal focus from a field the user enters right after an arrow key (slow frames): typing and Enter stay in the field", async () => {
      slowFrames();
      localStorage.setItem("hasm.locale", "en");
      const onSubmit = vi.fn((e: { preventDefault(): void }) => e.preventDefault());
      render(
        <I18nProvider catalog={catalog}>
          <form onSubmit={onSubmit}>
            <Tabs label="Item" tabs={[
              { id: "general", label: "General", content: <input aria-label="Name" /> },
              { id: "units", label: "Units", content: <input aria-label="Factor" /> },
            ]} />
            <button type="submit">Save</button>
          </form>
        </I18nProvider>,
      );
      tab("General").focus();
      fireEvent.keyDown(tab("General"), { key: "ArrowRight" });
      await userEvent.setup({ delay: null }).click(screen.getByLabelText("Factor")); // at once, well inside the 100 ms frame
      expect(screen.getByLabelText("Factor")).toHaveFocus();
      await userEvent.setup({ delay: 40 }).keyboard("12345{Enter}"); // ~240 ms of typing, across the 100 ms frame
      await sleep(150); // every frame requested by the key press has fired by now
      expect(screen.getByLabelText("Factor")).toHaveFocus();
      expect(screen.getByLabelText("Factor")).toHaveValue("12345");
      expect(onSubmit).toHaveBeenCalledTimes(1); // Enter reached the field, not a tab button
      expect(tab("Units")).toHaveAttribute("aria-selected", "true");
    });

    it("does not pull focus back to the tab list when the user tabs into the panel right after an arrow key (slow frames)", async () => {
      slowFrames();
      setup("en");
      tab("General").focus();
      await userEvent.keyboard("{ArrowRight}");
      await userEvent.tab();
      expect(screen.getByLabelText("Factor")).toHaveFocus();
      await sleep(150);
      expect(screen.getByLabelText("Factor")).toHaveFocus();
    });

    it("unmounting right after an arrow key leaves nothing pending: no error and no focus on a removed tab", async () => {
      const raf = slowFrames();
      const errors = vi.spyOn(console, "error").mockImplementation(() => {});
      try {
        localStorage.setItem("hasm.locale", "en");
        const view = render(<I18nProvider catalog={catalog}><button type="button">Outside</button><Form /></I18nProvider>);
        tab("General").focus();
        fireEvent.keyDown(tab("General"), { key: "ArrowRight" });
        view.rerender(<I18nProvider catalog={catalog}><button type="button">Outside</button></I18nProvider>); // Tabs unmounted, frame (if any) still pending
        const outside = screen.getByRole("button", { name: "Outside" });
        outside.focus();
        await sleep(150);
        expect(outside).toHaveFocus();
        expect(screen.queryByRole("tab")).toBeNull();
        expect(errors).not.toHaveBeenCalled();
        expect(raf).not.toHaveBeenCalled(); // Tabs schedules no frame at all, so there is nothing to cancel on unmount
      } finally { errors.mockRestore(); }
    });
  });
});

describe("Tabs overflow cue (F-032)", () => {
  const metrics = (scrollWidth: number, clientWidth: number) => {
    Object.defineProperty(HTMLElement.prototype, "scrollWidth", { configurable: true, get: () => scrollWidth });
    Object.defineProperty(HTMLElement.prototype, "clientWidth", { configurable: true, get: () => clientWidth });
  };
  afterEach(() => { delete (HTMLElement.prototype as unknown as Record<string, unknown>).scrollWidth; delete (HTMLElement.prototype as unknown as Record<string, unknown>).clientWidth; });
  const strip = () => document.querySelector(".tabs-strip") as HTMLElement;

  it("marks the end edge when tabs are hidden, the start edge after scrolling, and nothing when everything fits", async () => {
    metrics(600, 300);
    setup("en");
    await waitFor(() => expect(strip()).toHaveAttribute("data-more-end"));
    expect(strip()).not.toHaveAttribute("data-more-start");
    const list = screen.getByRole("tablist");
    list.scrollLeft = 150;
    fireEvent.scroll(list);
    await waitFor(() => expect(strip()).toHaveAttribute("data-more-start"));
    expect(strip()).toHaveAttribute("data-more-end");
    list.scrollLeft = 300;
    fireEvent.scroll(list);
    await waitFor(() => expect(strip()).not.toHaveAttribute("data-more-end"));
    expect(strip()).toHaveAttribute("data-more-start");
  });

  it("uses the distance travelled in RTL, where scrollLeft is negative (start = inline-start)", async () => {
    metrics(600, 300);
    setup("ar");
    await waitFor(() => expect(strip()).toHaveAttribute("data-more-end"));
    const list = screen.getByRole("tablist");
    list.scrollLeft = -300;
    fireEvent.scroll(list);
    await waitFor(() => expect(strip()).not.toHaveAttribute("data-more-end"));
    expect(strip()).toHaveAttribute("data-more-start");
  });

  it("shows no cue when the strip fits, and the cue never changes the tab semantics or reachability", async () => {
    metrics(300, 300);
    setup("en");
    await userEvent.tab();
    expect(strip()).not.toHaveAttribute("data-more-end");
    expect(strip()).not.toHaveAttribute("data-more-start");
    expect(screen.getAllByRole("tab")).toHaveLength(4);
    expect(screen.getByRole("tablist")).toBeInTheDocument();
  });

  it("fades the strip content with a mask (no painted colour, so any background and dark mode work), mirrored in RTL, and wraps without a mask on phones", () => {
    const css = readFileSync(join(__dirname, "../../../apps/web/src/app.css"), "utf8");
    expect(css).not.toMatch(/\.tabs-strip::(before|after)/);
    expect(css).not.toMatch(/tabs-fade-bg/);
    expect(css).toMatch(/\.tabs \{[^}]*mask-image: linear-gradient\(to var\(--tabs-mask-dir\)/);
    expect(css).toMatch(/:root\[dir="rtl"\] \.tabs \{ --tabs-mask-dir: left; \}/);
    expect(css).toMatch(/\.tabs-strip\[data-more-start\] \.tabs \{ --tabs-fade-start: 1\.75rem/);
    expect(css).toMatch(/\.tabs-strip\[data-more-end\] \.tabs \{ --tabs-fade-end: 1\.75rem/);
    expect(css).toMatch(/@media \(max-width: 48rem\) \{ \.tabs \{ flex-wrap: wrap[^}]*mask-image: none/);
  });

  it("scrolls only the tablist to reveal a clipped active tab, never the window or scrollIntoView", async () => {
    metrics(600, 300);
    const into = vi.fn();
    (HTMLElement.prototype as unknown as { scrollIntoView: unknown }).scrollIntoView = into;
    const spy = vi.spyOn(window, "scrollTo").mockImplementation(() => {});
    try {
      setup("en");
      const list = screen.getByRole("tablist");
      const rect = (left: number, right: number) => ({ left, right, top: 0, bottom: 40, width: right - left, height: 40, x: left, y: 0, toJSON: () => ({}) }) as DOMRect;
      list.getBoundingClientRect = () => rect(0, 300);
      tab("Tracking").getBoundingClientRect = () => rect(420, 520);
      await userEvent.click(tab("Tracking"));
      expect(list.scrollLeft).toBe(248);   // 520 - (300 - 28): the tab ends clear of the 1.75rem end fade
      expect(into).not.toHaveBeenCalled();
      expect(spy).not.toHaveBeenCalled();
    } finally { delete (HTMLElement.prototype as unknown as Record<string, unknown>).scrollIntoView; spy.mockRestore(); }
  });

  describe("active tab clear of the edge fade (PR-390 N-1)", () => {
    const rect = (left: number, right: number) => ({ left, right, top: 0, bottom: 40, width: right - left, height: 40, x: left, y: 0, toJSON: () => ({}) }) as DOMRect;
    const run = async (locale: "en" | "ar", listRect: [number, number], tabRect: [number, number], start: number) => {
      metrics(600, 300);
      const into = vi.fn();
      (HTMLElement.prototype as unknown as { scrollIntoView: unknown }).scrollIntoView = into;
      const spy = vi.spyOn(window, "scrollTo").mockImplementation(() => {});
      try {
        setup(locale);
        const list = screen.getByRole("tablist");
        list.getBoundingClientRect = () => rect(...listRect);
        tab("Barcodes").getBoundingClientRect = () => rect(...tabRect);
        list.scrollLeft = start;
        await userEvent.click(tab("Barcodes"));
        expect(into).not.toHaveBeenCalled();
        expect(spy).not.toHaveBeenCalled();
        return list.scrollLeft;
      } finally { delete (HTMLElement.prototype as unknown as Record<string, unknown>).scrollIntoView; spy.mockRestore(); }
    };
    it("a fully visible tab inside the start fade zone is scrolled clear of it", async () => { expect(await run("en", [0, 300], [10, 90], 100)).toBe(100 - 18); });
    it("a fully visible tab inside the end fade zone is scrolled clear of it", async () => { expect(await run("en", [0, 300], [220, 295], 0)).toBe(23); });
    it("a tab already inside the unfaded zone does not move the strip", async () => { expect(await run("en", [0, 300], [60, 140], 50)).toBe(50); });
    it("RTL (scrollLeft is negative, the rule is geometric): clear of the physical right edge", async () => { expect(await run("ar", [0, 300], [220, 295], -100)).toBe(-100 + 23); });
    it("RTL: clear of the physical left edge", async () => { expect(await run("ar", [0, 300], [5, 85], -100)).toBe(-100 - 23); });
    it("a tab wider than the unfaded zone is only brought into view, without padding", async () => { expect(await run("en", [0, 300], [-10, 290], 100)).toBe(90); });
    it("the pad is the CSS fade width", () => {
      const src = readFileSync(join(__dirname, "Tabs.tsx"), "utf8");
      const css = readFileSync(join(__dirname, "../../../apps/web/src/app.css"), "utf8");
      expect(src).toContain("const FADE_REM = 1.75;");
      expect(css).toContain("--tabs-fade-start: 1.75rem");
      expect(css).toContain("--tabs-fade-end: 1.75rem");
    });
  });

  it("does not scroll anything on mount or when the strip fits", () => {
    metrics(300, 300);
    const into = vi.fn();
    (HTMLElement.prototype as unknown as { scrollIntoView: unknown }).scrollIntoView = into;
    try { setup("en"); expect(screen.getByRole("tablist").scrollLeft).toBe(0); expect(into).not.toHaveBeenCalled(); }
    finally { delete (HTMLElement.prototype as unknown as Record<string, unknown>).scrollIntoView; }
  });
});

describe("Tabs strip hardening (R4-6): 300 px fixture", () => {
  const rect = (left: number, right: number) => ({ left, right, top: 0, bottom: 40, width: right - left, height: 40, x: left, y: 0, toJSON: () => ({}) }) as DOMRect;
  const metrics = (scrollWidth: number, clientWidth: number) => {
    Object.defineProperty(HTMLElement.prototype, "scrollWidth", { configurable: true, get: () => scrollWidth });
    Object.defineProperty(HTMLElement.prototype, "clientWidth", { configurable: true, get: () => clientWidth });
  };
  const resizeCallbacks: Array<() => void> = [];
  beforeEach(() => {
    localStorage.clear();
    resizeCallbacks.length = 0;
    vi.stubGlobal("ResizeObserver", class { constructor(cb: () => void) { resizeCallbacks.push(cb); } observe() {} unobserve() {} disconnect() {} });
  });
  afterEach(() => {
    vi.unstubAllGlobals();
    delete (HTMLElement.prototype as unknown as Record<string, unknown>).scrollWidth;
    delete (HTMLElement.prototype as unknown as Record<string, unknown>).clientWidth;
  });
  const fire = () => resizeCallbacks.forEach((cb) => cb());

  it("End selects the last tab and brings it (with its label) into the strip, in both directions", async () => {
    for (const [locale, list, last, from, expected] of [["en", [0, 300], [420, 520], 0, 248], ["ar", [0, 300], [-120, -20], 0, -148]] as const) {
      metrics(600, 300);
      const view = setup(locale);
      const strip = screen.getByRole("tablist");
      strip.getBoundingClientRect = () => rect(list[0], list[1]);
      tab("Tracking").getBoundingClientRect = () => rect(last[0], last[1]);
      strip.scrollLeft = from;
      tab("General").focus();
      await userEvent.keyboard("{End}");
      expect(tab("Tracking")).toHaveFocus();
      expect(tab("Tracking")).toHaveAttribute("aria-selected", "true");
      expect(strip.scrollLeft).toBe(expected);
      view.unmount();
      localStorage.clear();
    }
  });

  it("re-reveals the selected tab when the strip width changes, without changing the selection", async () => {
    metrics(600, 300);
    setup("en");
    const strip = screen.getByRole("tablist");
    strip.getBoundingClientRect = () => rect(0, 300);
    tab("Tracking").getBoundingClientRect = () => rect(420, 520);
    await userEvent.click(tab("Tracking"));
    expect(strip.scrollLeft).toBe(248);
    strip.scrollLeft = 0; strip.getBoundingClientRect = () => rect(0, 260); // the window shrinks: the tab is clipped again
    fire();
    expect(strip.scrollLeft).toBe(520 - (260 - 28));
    expect(tab("Tracking")).toHaveAttribute("aria-selected", "true");
    expect(screen.getAllByRole("tab").filter((x) => x.getAttribute("tabindex") === "0")).toHaveLength(1); // one roving stop per strip
  });

  it("re-reveals when a label or badge changes the geometry, and when the language direction flips", async () => {
    metrics(600, 300);
    localStorage.setItem("hasm.locale", "en");
    const tabsFor = (dirty: boolean, label: string) => [
      { id: "a", label: "A", content: "a" }, { id: "b", label, content: "b", dirty }, { id: "c", label: "C", content: "c" },
    ];
    const ui = (dirty: boolean, label: string) => <I18nProvider catalog={catalog}><Tabs label="X" value="b" tabs={tabsFor(dirty, label)} /></I18nProvider>;
    const view = render(ui(false, "B"));
    const strip = screen.getByRole("tablist");
    strip.getBoundingClientRect = () => rect(0, 300);
    tab("B").getBoundingClientRect = () => rect(150, 290);
    strip.scrollLeft = 0;
    view.rerender(ui(false, "B"));
    expect(strip.scrollLeft).toBe(0); // inside the unfaded zone: nothing moves
    tab("B").getBoundingClientRect = () => rect(150, 330); // a longer label (or the dirty marker) pushes the tab past the end
    view.rerender(ui(true, "B with a longer label"));
    expect(strip.scrollLeft).toBe(330 - 272);
  });

  it("flipping the language direction re-reveals the selected tab (no label change, no resize event)", async () => {
    metrics(600, 300);
    localStorage.setItem("hasm.locale", "en");
    function Flip() {
      const { setLocale } = useI18n();
      return <><button type="button" onClick={() => setLocale("ar")}>flip</button><Tabs label="X" value="b" tabs={[{ id: "a", label: "A", content: "a" }, { id: "b", label: "B", content: "b" }, { id: "c", label: "C", content: "c" }]} /></>;
    }
    render(<I18nProvider catalog={catalog}><Flip /></I18nProvider>);
    const strip = screen.getByRole("tablist");
    strip.getBoundingClientRect = () => rect(0, 300);
    tab("B").getBoundingClientRect = () => rect(150, 230); // inside the unfaded zone: nothing moved on mount
    strip.scrollLeft = 0;
    expect(strip.scrollLeft).toBe(0);
    tab("B").getBoundingClientRect = () => rect(5, 85); // after the flip the browser lays the strip out mirrored: B sits in the start fade zone
    await userEvent.click(screen.getByRole("button", { name: "flip" }));
    expect(document.documentElement.dir).toBe("rtl");
    expect(strip.scrollLeft).toBe(-23);
  });

  it("a text-size change (a tab resizes) re-reveals the selected tab", async () => {
    metrics(600, 300);
    setup("ar");
    const strip = screen.getByRole("tablist");
    strip.getBoundingClientRect = () => rect(0, 300);
    tab("General").getBoundingClientRect = () => rect(10, 90);
    strip.scrollLeft = -100;
    fire();
    expect(strip.scrollLeft).toBe(-100 - 18);
  });

  it("keeps the focus ring inside the tab (negative offset) and lets a long single label wrap inside the strip", () => {
    const css = readFileSync(join(__dirname, "../../../apps/web/src/app.css"), "utf8");
    const rule = css.match(/\n\.tab \{[^}]*\}/)![0];
    expect(rule).toMatch(/max-width: 100%/);
    expect(rule).toMatch(/white-space: normal/);
    expect(rule).toMatch(/overflow-wrap: anywhere/);
    expect(rule).not.toMatch(/nowrap/);
    expect(css).toMatch(/\.tab:focus-visible \{ outline: 2px solid var\(--color-primary\); outline-offset: -2px; \}/);
  });
});

import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { CascadingMenu, I18nProvider, type MenuItem } from "./index";

const items: MenuItem[] = [
  { id: "/", label: "Home" },
  { id: "company", label: "Company", children: [{ id: "/p", label: "Profile" }, { id: "/s", label: "Settings" }] },
];
const catalog = { ar: {}, en: {} };

function setup(onSelect = vi.fn(), locale?: "ar" | "en") {
  if (locale) localStorage.setItem("hasm.locale", locale);
  render(<I18nProvider catalog={catalog}><CascadingMenu items={items} label="Main" onSelect={onSelect} hoverDelayMs={50} /></I18nProvider>);
  return onSelect;
}

describe("CascadingMenu", () => {
  beforeEach(() => { vi.useFakeTimers(); localStorage.clear(); });
  afterEach(() => vi.useRealTimers());

  it("expands a submenu on hover but never selects until a click", () => {
    const onSelect = setup();
    const company = screen.getByRole("menuitem", { name: /Company/ });
    fireEvent.mouseEnter(company.closest("li")!);
    expect(screen.queryByRole("menuitem", { name: "Profile" })).toBeNull(); // hover intent delay
    act(() => { vi.advanceTimersByTime(60); });
    const profile = screen.getByRole("menuitem", { name: "Profile" });
    fireEvent.mouseEnter(profile);
    fireEvent.mouseOver(profile);
    expect(onSelect).not.toHaveBeenCalled();
    fireEvent.click(profile);
    expect(onSelect).toHaveBeenCalledWith(expect.objectContaining({ id: "/p" }));
    expect(screen.queryByRole("menuitem", { name: "Profile" })).toBeNull(); // closes after selecting
  });

  it("selecting a leaf at the top level is a click as well", () => {
    const onSelect = setup();
    fireEvent.click(screen.getByRole("menuitem", { name: "Home" }));
    expect(onSelect).toHaveBeenCalledTimes(1);
  });

  it("click toggles a parent, with aria-expanded reflecting the state", () => {
    setup();
    const company = screen.getByRole("menuitem", { name: /Company/ });
    expect(company).toHaveAttribute("aria-expanded", "false");
    fireEvent.click(company);
    expect(company).toHaveAttribute("aria-expanded", "true");
    fireEvent.click(company);
    expect(company).toHaveAttribute("aria-expanded", "false");
  });

  it("opens with ArrowDown, closes with Escape, and Enter on a leaf selects", () => {
    const onSelect = setup();
    const company = screen.getByRole("menuitem", { name: /Company/ });
    company.focus();
    fireEvent.keyDown(company, { key: "ArrowDown" });
    expect(screen.getByRole("menuitem", { name: "Profile" })).toBeInTheDocument();
    fireEvent.keyDown(company, { key: "Escape" });
    expect(screen.queryByRole("menuitem", { name: "Profile" })).toBeNull();
    expect(onSelect).not.toHaveBeenCalled();
  });

  it("mirrors horizontal arrow keys in RTL (Arabic) and LTR (English)", () => {
    setup(vi.fn(), "ar");
    const home = screen.getByRole("menuitem", { name: "Home" });
    home.focus();
    fireEvent.keyDown(home, { key: "ArrowLeft" }); // forward in RTL
    expect(screen.getByRole("menuitem", { name: /Company/ })).toHaveFocus();
  });

  it("LTR: ArrowRight moves forward", () => {
    setup(vi.fn(), "en");
    const home = screen.getByRole("menuitem", { name: "Home" });
    home.focus();
    fireEvent.keyDown(home, { key: "ArrowRight" });
    expect(screen.getByRole("menuitem", { name: /Company/ })).toHaveFocus();
  });

  it("vertical orientation: Up/Down move, the arrow facing the content opens a submenu (mirrored in RTL); Enter/click selects", () => {
    for (const [locale, forward] of [["en", "ArrowRight"], ["ar", "ArrowLeft"]] as const) {
      localStorage.setItem("hasm.locale", locale);
      const onSelect = vi.fn();
      const { unmount } = render(<I18nProvider catalog={catalog}><CascadingMenu orientation="vertical" items={items} label="Main" onSelect={onSelect} /></I18nProvider>);
      expect(screen.getByRole("menubar")).toHaveAttribute("aria-orientation", "vertical");
      const home = screen.getByRole("menuitem", { name: "Home" });
      home.focus();
      fireEvent.keyDown(home, { key: "ArrowDown" });
      const company = screen.getByRole("menuitem", { name: /Company/ });
      expect(document.activeElement).toBe(company);
      fireEvent.keyDown(company, { key: forward });
      expect(screen.getByRole("menuitem", { name: "Profile" })).toBeInTheDocument();
      expect(onSelect).not.toHaveBeenCalled();
      unmount();
    }
  });

  it("a disabled item with a badge never selects and exposes the badge in its name", () => {
    const onSelect = vi.fn();
    render(<I18nProvider catalog={catalog}><CascadingMenu orientation="vertical" items={[{ id: "x", label: "Sales", disabled: true, badge: "Soon" }]} label="Main" onSelect={onSelect} /></I18nProvider>);
    const item = screen.getByRole("menuitem", { name: "Sales Soon" });
    fireEvent.click(item);
    fireEvent.keyDown(item, { key: "Enter" });
    expect(onSelect).not.toHaveBeenCalled();
  });
});


describe("CascadingMenu vertical accordion (QA-10)", () => {
  const long: MenuItem[] = [
    { id: "/", label: "Home" },
    { id: "acc", label: "Accounting", children: [{ id: "/j", label: "Journal" }, { id: "/r", label: "Reports" }] },
    { id: "company", label: "Company", children: [{ id: "/p", label: "Profile" }, { id: "/s", label: "Settings" }] },
    { id: "soon", label: "Sales", disabled: true, badge: "Soon" },
  ];
  const catalog2 = { ar: {}, en: {} };
  const mount = (props: Partial<React.ComponentProps<typeof CascadingMenu>> = {}, locale: "ar" | "en" = "en") => {
    localStorage.setItem("hasm.locale", locale);
    const onSelect = vi.fn();
    const view = render(<I18nProvider catalog={catalog2}><CascadingMenu orientation="vertical" items={long} label="Main" onSelect={onSelect} {...props} /></I18nProvider>);
    return { onSelect, ...view };
  };
  beforeEach(() => { vi.useFakeTimers(); localStorage.clear(); });   // requestAnimationFrame (focus after opening) is driven explicitly below
  afterEach(() => vi.useRealTimers());

  it("a click toggles a group and aria-expanded / aria-controls follow the state", () => {
    mount();
    const company = screen.getByRole("menuitem", { name: "Company" });
    expect(company).toHaveAttribute("aria-expanded", "false");
    expect(company).not.toHaveAttribute("aria-controls");
    fireEvent.click(company);
    expect(company).toHaveAttribute("aria-expanded", "true");
    expect(document.getElementById(company.getAttribute("aria-controls")!)).toContainElement(screen.getByRole("menuitem", { name: "Profile" }));
    fireEvent.click(company);
    expect(screen.queryByRole("menuitem", { name: "Profile" })).toBeNull();
    expect(company).toHaveAttribute("aria-expanded", "false");
  });

  it("hover (D-027): after a short delay it expands the group INLINE, never navigates, and a click on the hovered group keeps it open", () => {
    const { onSelect } = mount({ hoverDelayMs: 50 });
    const company = screen.getByRole("menuitem", { name: "Company" });
    fireEvent.mouseEnter(company.closest("li")!);
    expect(screen.queryByRole("menuitem", { name: "Profile" })).toBeNull();      // hover-intent delay
    act(() => { vi.advanceTimersByTime(60); });
    expect(company).toHaveAttribute("aria-expanded", "true");
    const profile = screen.getByRole("menuitem", { name: "Profile" });
    fireEvent.mouseEnter(profile.closest("li")!); fireEvent.mouseOver(profile);
    expect(onSelect).not.toHaveBeenCalled();
    fireEvent.click(company);                                                    // pins the hover-opened group
    expect(company).toHaveAttribute("aria-expanded", "true");
    fireEvent.click(profile);
    expect(onSelect).toHaveBeenCalledWith(expect.objectContaining({ id: "/p" }));
    expect(company).toHaveAttribute("aria-expanded", "true");
  });

  it("hover: passing over a group without resting on it opens nothing; opening another group closes the previous hover-opened one", () => {
    mount({ hoverDelayMs: 50 });
    const acc = screen.getByRole("menuitem", { name: "Accounting" });
    const company = screen.getByRole("menuitem", { name: "Company" });
    fireEvent.mouseEnter(acc.closest("li")!); fireEvent.mouseLeave(acc.closest("li")!);
    act(() => { vi.advanceTimersByTime(80); });
    expect(acc).toHaveAttribute("aria-expanded", "false");
    fireEvent.mouseEnter(acc.closest("li")!); act(() => { vi.advanceTimersByTime(60); });
    expect(acc).toHaveAttribute("aria-expanded", "true");
    fireEvent.mouseLeave(acc.closest("li")!);
    fireEvent.mouseEnter(company.closest("li")!); act(() => { vi.advanceTimersByTime(60); });
    expect(company).toHaveAttribute("aria-expanded", "true");
    expect(acc).toHaveAttribute("aria-expanded", "false");
  });

  it("hover: leaving the whole menu does not collapse at once, only after a grace period, and never a group holding keyboard focus or a clicked/current group", () => {
    mount({ hoverDelayMs: 50, currentId: "/s" });                                // Company is the current-route group
    const acc = screen.getByRole("menuitem", { name: "Accounting" });
    const nav = screen.getByRole("navigation");
    fireEvent.mouseEnter(acc.closest("li")!); act(() => { vi.advanceTimersByTime(60); });
    expect(acc).toHaveAttribute("aria-expanded", "true");
    fireEvent.mouseLeave(nav);
    act(() => { vi.advanceTimersByTime(100); });
    expect(acc).toHaveAttribute("aria-expanded", "true");                        // still inside the grace period
    fireEvent.mouseEnter(nav);                                                   // coming back cancels the collapse
    act(() => { vi.advanceTimersByTime(1000); });
    expect(acc).toHaveAttribute("aria-expanded", "true");
    screen.getByRole("menuitem", { name: "Journal" }).focus();                   // keyboard focus inside the group
    fireEvent.mouseLeave(nav);
    act(() => { vi.advanceTimersByTime(1000); });
    expect(acc).toHaveAttribute("aria-expanded", "true");
    screen.getByRole("menuitem", { name: "Home" }).focus();
    fireEvent.mouseLeave(nav);
    act(() => { vi.advanceTimersByTime(1000); });
    expect(acc).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByRole("menuitem", { name: "Company" })).toHaveAttribute("aria-expanded", "true");
  });

  it("touch devices (no hover) keep tap-to-toggle: mouseenter expands nothing", () => {
    const original = window.matchMedia;
    window.matchMedia = ((q: string) => ({ matches: false, media: q, addEventListener() {}, removeEventListener() {}, addListener() {}, removeListener() {}, dispatchEvent: () => false, onchange: null })) as typeof window.matchMedia;
    try {
      mount({ hoverDelayMs: 50 });
      const company = screen.getByRole("menuitem", { name: "Company" });
      fireEvent.mouseEnter(company.closest("li")!); act(() => { vi.advanceTimersByTime(100); });
      expect(company).toHaveAttribute("aria-expanded", "false");
      fireEvent.click(company);
      expect(company).toHaveAttribute("aria-expanded", "true");
    } finally { window.matchMedia = original; }
  });

  it("several groups stay open at once and choosing a leaf does not collapse anything", () => {
    const { onSelect } = mount();
    fireEvent.click(screen.getByRole("menuitem", { name: "Accounting" }));
    fireEvent.click(screen.getByRole("menuitem", { name: "Company" }));
    fireEvent.click(screen.getByRole("menuitem", { name: "Profile" }));
    expect(onSelect).toHaveBeenCalledWith(expect.objectContaining({ id: "/p" }));
    expect(screen.getByRole("menuitem", { name: "Journal" })).toBeInTheDocument();
    expect(screen.getByRole("menuitem", { name: "Settings" })).toBeInTheDocument();
  });

  it("the group of the current route is open from the start and opens when the route changes; the other groups keep their state", () => {
    const { rerender, onSelect } = mount({ currentId: "/s" });
    expect(screen.getByRole("menuitem", { name: "Company" })).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("menuitem", { name: "Settings" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("menuitem", { name: "Accounting" })).toHaveAttribute("aria-expanded", "false");
    rerender(<I18nProvider catalog={catalog2}><CascadingMenu orientation="vertical" items={long} label="Main" onSelect={onSelect} currentId="/j" /></I18nProvider>);
    expect(screen.getByRole("menuitem", { name: "Accounting" })).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("menuitem", { name: "Company" })).toHaveAttribute("aria-expanded", "true");   // the user's open group is not collapsed
  });

  it("the active item is scrolled into view on load and on a route change, once its group is open; a visible item does not move (QL34-M4a)", () => {
    const proto = HTMLElement.prototype as unknown as { getBoundingClientRect: () => DOMRect };
    const original = proto.getBoundingClientRect;
    // a sidebar box of 100px height whose content is taller; the active item reports a position below the box
    proto.getBoundingClientRect = function (this: HTMLElement) {
      if (this.getAttribute("aria-current") === "page") return { top: 180, bottom: 210, left: 0, right: 100, width: 100, height: 30, x: 0, y: 180, toJSON: () => ({}) } as DOMRect;
      if (this.id === "box") return { top: 0, bottom: 100, left: 0, right: 100, width: 100, height: 100, x: 0, y: 0, toJSON: () => ({}) } as DOMRect;
      return original.call(this);
    };
    const box = document.createElement("div");
    box.id = "box";
    Object.defineProperty(box, "scrollHeight", { value: 400, configurable: true });
    Object.defineProperty(box, "clientHeight", { value: 100, configurable: true });
    box.style.overflowY = "auto";
    document.body.appendChild(box);
    try {
      const view = render(<I18nProvider catalog={catalog2}><CascadingMenu orientation="vertical" items={long} label="Main" onSelect={vi.fn()} currentId="/s" /></I18nProvider>, { container: box });
      expect(box.scrollTop).toBe(110);                                     // direct URL: group opened at mount, then moved by bottom(210) - boxBottom(100)
      box.scrollTop = 0;
      view.rerender(<I18nProvider catalog={catalog2}><CascadingMenu orientation="vertical" items={long} label="Main" onSelect={vi.fn()} currentId="/j" /></I18nProvider>);
      expect(screen.getByRole("menuitem", { name: "Accounting" })).toHaveAttribute("aria-expanded", "true");
      expect(box.scrollTop).toBe(110);                                     // route change: its group opens first, then the item is revealed
      proto.getBoundingClientRect = function (this: HTMLElement) { return this.getAttribute("aria-current") === "page" ? { top: 20, bottom: 50, left: 0, right: 100, width: 100, height: 30, x: 0, y: 20, toJSON: () => ({}) } as DOMRect : this.id === "box" ? { top: 0, bottom: 100, left: 0, right: 100, width: 100, height: 100, x: 0, y: 0, toJSON: () => ({}) } as DOMRect : original.call(this); };
      box.scrollTop = 7;
      view.rerender(<I18nProvider catalog={catalog2}><CascadingMenu orientation="vertical" items={long} label="Main" onSelect={vi.fn()} currentId="/s" /></I18nProvider>);
      expect(box.scrollTop).toBe(7);                                       // already visible: untouched
    } finally { proto.getBoundingClientRect = original; box.remove(); }
  });

  it("every entry stays, in order, and a disabled entry never selects", () => {
    const { onSelect } = mount({ currentId: "/s" });
    fireEvent.click(screen.getByRole("menuitem", { name: "Accounting" }));
    const names = screen.getAllByRole("menuitem").map((b) => b.textContent ?? "");
    expect(names.map((n) => n.replace("Soon", "").trim())).toEqual(["Home", "Accounting", "Journal", "Reports", "Company", "Profile", "Settings", "Sales"]);
    fireEvent.click(screen.getByRole("menuitem", { name: "Sales Soon" }));
    expect(onSelect).not.toHaveBeenCalled();
  });

  for (const [locale, forward, backward] of [["en", "ArrowRight", "ArrowLeft"], ["ar", "ArrowLeft", "ArrowRight"]] as const) {
    it(`keyboard (${locale}): the arrow facing the content opens a group and enters it, the opposite arrow closes it, Up/Down walk every visible item`, () => {
      mount({}, locale);
      const acc = screen.getByRole("menuitem", { name: "Accounting" });
      acc.focus();
      fireEvent.keyDown(acc, { key: forward });
      expect(acc).toHaveAttribute("aria-expanded", "true");
      act(() => { vi.advanceTimersByTime(50); });
      expect(screen.getByRole("menuitem", { name: "Journal" })).toHaveFocus();
      const reports = screen.getByRole("menuitem", { name: "Reports" });
      fireEvent.keyDown(screen.getByRole("menuitem", { name: "Journal" }), { key: "ArrowDown" });
      expect(reports).toHaveFocus();
      fireEvent.keyDown(reports, { key: "ArrowDown" });                      // leaves the group and continues with the next group button
      expect(screen.getByRole("menuitem", { name: "Company" })).toHaveFocus();
      fireEvent.keyDown(screen.getByRole("menuitem", { name: "Company" }), { key: "ArrowUp" });
      expect(reports).toHaveFocus();
      fireEvent.keyDown(reports, { key: backward });                          // inside a group: close it, focus its button
      expect(acc).toHaveAttribute("aria-expanded", "false");
      expect(acc).toHaveFocus();
    });
  }

  it("Escape inside a group closes it and focuses its button; at the top level it is left to the host and closes nothing", () => {
    mount({ currentId: "/p" });
    const profile = screen.getByRole("menuitem", { name: "Profile" });
    profile.focus();
    expect(fireEvent.keyDown(profile, { key: "Escape" })).toBe(false);        // handled (default prevented)
    expect(screen.getByRole("menuitem", { name: "Company" })).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByRole("menuitem", { name: "Company" })).toHaveFocus();
    fireEvent.click(screen.getByRole("menuitem", { name: "Accounting" }));
    expect(fireEvent.keyDown(screen.getByRole("menuitem", { name: "Home" }), { key: "Escape" })).toBe(true);
    expect(screen.getByRole("menuitem", { name: "Accounting" })).toHaveAttribute("aria-expanded", "true");
  });

  it("clicking elsewhere leaves the open groups as they are", () => {
    mount({ currentId: "/p" });
    fireEvent.pointerDown(document.body);
    expect(screen.getByRole("menuitem", { name: "Profile" })).toBeInTheDocument();
  });
});

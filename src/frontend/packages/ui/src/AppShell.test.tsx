import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { AppShell, CascadingMenu, I18nProvider } from "./index";

const catalog = {
  ar: { "nav.menu": "القائمة", "nav.close_menu": "إغلاق القائمة" },
  en: { "nav.menu": "Menu", "nav.close_menu": "Close menu" },
};

let narrow = false;
const listeners = new Set<() => void>();
function mockMatchMedia() {
  window.matchMedia = ((query: string) => ({
    matches: narrow, media: query, onchange: null,
    addEventListener: (_: string, cb: () => void) => listeners.add(cb),
    removeEventListener: (_: string, cb: () => void) => listeners.delete(cb),
    addListener: () => undefined, removeListener: () => undefined, dispatchEvent: () => false,
  })) as unknown as typeof window.matchMedia;
}
const resize = (to: boolean) => act(() => { narrow = to; listeners.forEach((cb) => cb()); });

function Shell({ onNavigate = () => undefined }: { onNavigate?: () => void }) {
  return (
    <AppShell
      brand={<span>Brand</span>}
      nav={<nav aria-label="Main navigation"><ul role="menubar"><li role="none"><button role="menuitem" onClick={onNavigate}>Accounts</button></li><li role="none"><button role="menuitem" aria-haspopup="menu" aria-expanded="false">Group</button></li></ul></nav>}
      header={<div><button>Logout</button></div>}
    >
      <main id="content" tabIndex={-1}><button>Page action</button></main>
    </AppShell>
  );
}
const setup = (locale: "ar" | "en" = "en", onNavigate?: () => void) => {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog}><Shell onNavigate={onNavigate} /></I18nProvider>);
};

beforeEach(() => { narrow = false; listeners.clear(); mockMatchMedia(); });
afterEach(() => { localStorage.clear(); document.body.style.overflow = ""; });

describe("AppShell wide layout (desktop and Tauri)", () => {
  it("renders the unchanged shell: sidebar first, no menu button, no backdrop, no dialog semantics", () => {
    const { container } = setup();
    expect(container.firstElementChild!.firstElementChild).toBe(screen.getByTestId("sidebar"));
    expect(container.firstElementChild).toHaveClass("app-shell");
    expect(container.firstElementChild).not.toHaveClass("app-shell-narrow");
    expect(screen.queryByTestId("drawer-toggle")).toBeNull();
    expect(screen.queryByTestId("drawer-backdrop")).toBeNull();
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("role");
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
  });
});

describe("AppShell narrow layout (navigation drawer)", () => {
  beforeEach(() => { narrow = true; });

  it("starts closed: the menu button is collapsed and the drawer is inert (unreachable by keyboard and screen readers)", () => {
    setup();
    const btn = screen.getByRole("button", { name: "Menu" });
    expect(btn).toHaveAttribute("aria-expanded", "false");
    expect(btn).toHaveAttribute("aria-controls", screen.getByTestId("sidebar").id);
    expect(screen.getByTestId("sidebar")).toHaveAttribute("inert");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("opens as a named modal dialog, moves focus inside, makes the page inert, and keeps header and content in the DOM", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByTestId("drawer-toggle"));
    const dialog = screen.getByRole("dialog", { name: "Menu" });
    expect(dialog).toHaveAttribute("aria-modal", "true");
    expect(dialog).not.toHaveAttribute("inert");
    expect(screen.getByTestId("drawer-close")).toHaveFocus();
    expect(screen.getByTestId("drawer-toggle")).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("main", { hidden: true }).closest(".app-main")).toHaveAttribute("inert");
    expect(screen.getByTestId("drawer-backdrop")).toBeInTheDocument();
    expect(document.body.style.overflow).toBe("hidden");
  });

  it("closes with Escape and returns focus to the menu button", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByTestId("drawer-toggle"));
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByTestId("drawer-toggle")).toHaveFocus();
    expect(screen.getByTestId("sidebar")).toHaveAttribute("inert");
    expect(document.body.style.overflow).toBe("");
  });

  it("closes with the close button and with the backdrop, returning focus to the menu button", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByTestId("drawer-toggle"));
    await user.click(screen.getByTestId("drawer-close"));
    expect(screen.getByTestId("drawer-toggle")).toHaveFocus();
    await user.click(screen.getByTestId("drawer-toggle"));
    await user.click(screen.getByTestId("drawer-backdrop"));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByTestId("drawer-toggle")).toHaveFocus();
  });

  it("closes after choosing a destination, but not when only expanding a submenu", async () => {
    const user = userEvent.setup();
    const go = vi.fn();
    setup("en", go);
    await user.click(screen.getByTestId("drawer-toggle"));
    await user.click(screen.getByRole("menuitem", { name: "Group" }));
    expect(screen.getByRole("dialog")).toBeInTheDocument();
    await user.click(screen.getByRole("menuitem", { name: "Accounts" }));
    expect(go).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("traps Tab and Shift+Tab inside the open drawer", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByTestId("drawer-toggle"));
    const close = screen.getByTestId("drawer-close");
    expect(close).toHaveFocus();
    await user.tab({ shift: true });
    expect(screen.getByRole("menuitem", { name: "Group" })).toHaveFocus(); // wrapped to the last control
    await user.tab();
    expect(close).toHaveFocus();                                           // and back to the first
  });

  it("slides by the document direction: Arabic and English both render the same markup and the direction attribute drives the CSS", async () => {
    const user = userEvent.setup();
    setup("ar");
    expect(document.documentElement).toHaveAttribute("dir", "rtl");
    await user.click(screen.getByRole("button", { name: "القائمة" }));
    expect(screen.getByRole("dialog", { name: "القائمة" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "إغلاق القائمة" })).toBeInTheDocument();
  });

  it("closes and removes the button when the window grows past the breakpoint (rotation, resize)", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByTestId("drawer-toggle"));
    resize(false);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.queryByTestId("drawer-toggle")).toBeNull();
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
    expect(document.body.style.overflow).toBe("");
  });
});

describe("AppShell narrow layout with the REAL shared CascadingMenu", () => {
  beforeEach(() => { narrow = true; });
  const items = [{ id: "home", label: "Home" }, { id: "grp", label: "Group", children: [{ id: "a", label: "Leaf A" }, { id: "b", label: "Leaf B" }] }];
  function RealShell({ onSelect = () => undefined, currentId }: { onSelect?: (id: string) => void; currentId?: string }) {
    return (
      <AppShell brand={<span>Brand</span>} nav={<CascadingMenu items={items} label="Main navigation" orientation="vertical" currentId={currentId} onSelect={(i) => onSelect(i.id)} />} header={<div><button>Logout</button></div>}>
        <main id="content" tabIndex={-1}><button>Page action</button></main>
      </AppShell>
    );
  }
  const renderReal = (onSelect?: (id: string) => void) => { localStorage.setItem("hasm.locale", "en"); return render(<I18nProvider catalog={catalog}><RealShell onSelect={onSelect} /></I18nProvider>); };

  it("Escape closes an open submenu first; a second Escape closes the drawer and returns focus to the menu button", async () => {
    const user = userEvent.setup();
    renderReal();
    const toggle = screen.getByRole("button", { name: "Menu" });
    await user.click(toggle);
    const group = screen.getByRole("menuitem", { name: "Group" });
    await user.click(group);
    expect(group).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("menuitem", { name: "Leaf A" })).toBeVisible();
    screen.getByRole("menuitem", { name: "Leaf A" }).focus();
    await user.keyboard("{Escape}");
    expect(group).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByRole("dialog", { name: "Menu" })).toBeInTheDocument();           // the drawer is still open
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(toggle).toHaveFocus();
  });

  it("with no submenu open, a single Escape closes the drawer; choosing a leaf in a submenu closes it too", async () => {
    const user = userEvent.setup();
    const onSelect = vi.fn();
    renderReal(onSelect);
    const toggle = screen.getByRole("button", { name: "Menu" });
    await user.click(toggle);
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    await user.click(toggle);
    await user.click(screen.getByRole("menuitem", { name: "Group" }));
    await user.click(screen.getByRole("menuitem", { name: "Leaf B" }));
    expect(onSelect).toHaveBeenCalledWith("b");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("a group that stays open for the current route (accordion) does not hold the drawer: Escape on a top-level item closes it", async () => {
    const user = userEvent.setup();
    localStorage.setItem("hasm.locale", "en");
    render(<I18nProvider catalog={catalog}><RealShell currentId="a" /></I18nProvider>);
    const toggle = screen.getByRole("button", { name: "Menu" });
    await user.click(toggle);
    expect(screen.getByRole("menuitem", { name: "Group" })).toHaveAttribute("aria-expanded", "true");
    screen.getByRole("menuitem", { name: "Home" }).focus();
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(toggle).toHaveFocus();
  });
});

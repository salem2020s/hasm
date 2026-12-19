import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import {
  I18nProvider, PREFERENCE_KEYS, PreferenceStoreProvider, ViewMenu, WorkspaceLayoutProvider, clearWorkspacePreferences, createMemoryPreferenceStore, readDisplay, useDisplayPreferences,
  type PreferenceStore,
} from "./index";

const root = document.documentElement;
afterEach(() => { root.removeAttribute("data-text-size"); root.removeAttribute("data-density"); });

function Probe() {
  const d = useDisplayPreferences();
  return <><span data-testid="c">{d.choice.textSize}/{d.choice.density}</span><button onClick={() => d.setTextSize("large")}>L</button><button onClick={() => d.setDensity("comfortable")}>C</button><button onClick={d.reset}>R</button></>;
}
const wrap = (store: PreferenceStore, node = <Probe />) => <PreferenceStoreProvider store={store}>{node}</PreferenceStoreProvider>;

describe("readDisplay (the store is untrusted input)", () => {
  it("accepts known values and falls back field by field", () => {
    expect(readDisplay({ textSize: "xlarge", density: "comfortable" })).toEqual({ textSize: "xlarge", density: "comfortable" });
    expect(readDisplay({ textSize: "huge", density: "comfortable" })).toEqual({ textSize: "default", density: "comfortable" });
    for (const bad of [undefined, null, 5, "x", [], { textSize: 3, density: {} }]) expect(readDisplay(bad)).toEqual({ textSize: "default", density: "compact" });
  });
});

describe("useDisplayPreferences", () => {
  it("applies nothing by default and the stored choice at mount", () => {
    const { unmount } = render(wrap(createMemoryPreferenceStore()));
    expect(root.hasAttribute("data-text-size")).toBe(false);
    expect(root.hasAttribute("data-density")).toBe(false);
    unmount();
    render(wrap(createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspaceDisplay]: { textSize: "large", density: "comfortable" } })));
    expect(root.getAttribute("data-text-size")).toBe("large");
    expect(root.getAttribute("data-density")).toBe("comfortable");
  });

  it("persists a change, removes the key at the defaults, and ignores a corrupt stored value", async () => {
    const store = createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspaceDisplay]: { textSize: "weird", density: 7 } });
    render(wrap(store));
    expect(screen.getByTestId("c")).toHaveTextContent("default/compact");
    await userEvent.click(screen.getByText("L"));
    await userEvent.click(screen.getByText("C"));
    expect(store.snapshot()[PREFERENCE_KEYS.workspaceDisplay]).toEqual({ textSize: "large", density: "comfortable" });
    expect(root.getAttribute("data-text-size")).toBe("large");
    await userEvent.click(screen.getByText("R"));
    expect(store.snapshot()[PREFERENCE_KEYS.workspaceDisplay]).toBeUndefined();
    expect(root.hasAttribute("data-text-size")).toBe(false);
  });

  it("removes the attributes when unmounted (sign-out) so the next user starts at the defaults", () => {
    const { unmount } = render(wrap(createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspaceDisplay]: { textSize: "xlarge", density: "comfortable" } })));
    expect(root.getAttribute("data-text-size")).toBe("xlarge");
    unmount();
    expect(root.hasAttribute("data-text-size")).toBe(false);
    expect(root.hasAttribute("data-density")).toBe(false);
  });

  it("re-reads when the store reports outside changes (another user's cache wiped, server values loaded) and never keeps the previous user's choice", () => {
    const mem = createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspaceDisplay]: { textSize: "xlarge", density: "comfortable" } });
    let fire = () => undefined as void;
    const store: PreferenceStore = { ...mem, subscribe: (l) => { fire = l; return () => undefined; } };
    render(wrap(store));
    expect(root.getAttribute("data-text-size")).toBe("xlarge");
    clearWorkspacePreferences(store); // what the store does when a different user is attached
    act(() => fire());
    expect(screen.getByTestId("c")).toHaveTextContent("default/compact");
    expect(root.hasAttribute("data-text-size")).toBe(false);
    mem.set(PREFERENCE_KEYS.workspaceDisplay, { textSize: "large", density: "compact" }); // the new user's server value arrives
    act(() => fire());
    expect(root.getAttribute("data-text-size")).toBe("large");
  });

  it("works without a store (memory only) and survives a throwing store", async () => {
    const throwing: PreferenceStore = { get: () => { throw new Error("x"); }, set: () => { throw new Error("x"); }, remove: () => { throw new Error("x"); } };
    render(wrap(throwing));
    await userEvent.click(screen.getByText("L"));
    expect(root.getAttribute("data-text-size")).toBe("large");
  });
});

describe("View menu display group", () => {
  const catalog = { en: { "view.menu": "View", "display.text_size": "Text size", "display.text.default": "Default", "display.text.large": "Large", "display.text.xlarge": "XL", "display.density": "Density", "display.density.compact": "Compact", "display.density.comfortable": "Comfortable", "view.focus": "Focus", "view.reset": "Reset" }, ar: { "view.menu": "عرض" } };
  function Menu() { const d = useDisplayPreferences(); return <ViewMenu display={d} />; }
  it("offers radio groups, marks the current choice and applies a keyboard selection", async () => {
    const store = createMemoryPreferenceStore();
    render(<I18nProvider catalog={catalog} defaultLocale="en"><WorkspaceLayoutProvider preferences={store}><PreferenceStoreProvider store={store}><Menu /></PreferenceStoreProvider></WorkspaceLayoutProvider></I18nProvider>);
    await userEvent.click(screen.getByTestId("view-menu-button"));
    expect(screen.getByTestId("view-menu-text-default")).toHaveAttribute("aria-checked", "true");
    expect(screen.getByTestId("view-menu-density-compact")).toHaveAttribute("aria-checked", "true");
    await waitFor(() => expect(screen.getByTestId("view-menu-focus")).toHaveFocus()); // the menu focuses its first entry
    await userEvent.keyboard("{ArrowDown}{ArrowDown}{Enter}");
    expect(screen.getByTestId("view-menu-text-large")).toHaveAttribute("aria-checked", "true");
    expect(screen.getByTestId("view-menu-text-default")).toHaveAttribute("aria-checked", "false");
    expect(root.getAttribute("data-text-size")).toBe("large");
    expect(store.snapshot()[PREFERENCE_KEYS.workspaceDisplay]).toEqual({ textSize: "large", density: "compact" });
  });
});

describe("tokens.css", () => {
  const css = readFileSync(resolve(process.cwd(), "src/tokens.css"), "utf8");
  const block = (sel: string) => css.match(new RegExp(sel.replace(/[[\]"().:]/g, "\\$&") + "\\s*\\{([^}]*)\\}"))?.[1] ?? "";
  const px = (b: string, name: string) => { const m = b.match(new RegExp(`--${name}:\\s*([\\d.]+)rem`)); return m ? parseFloat(m[1]!) * 16 : NaN; };
  const steps = ["text-2xs", "text-xs", "text-sm", "text-ui", "text-md", "text-heading", "text-lg", "text-xl", "text-2xl"];

  it("keeps the approved compact scale at the default", () => {
    const d = block(":root");
    expect(["text-xs", "text-sm", "text-ui", "text-md", "text-heading", "text-lg", "text-xl", "text-2xl"].map((n) => px(d, n))).toEqual([12, 13, 14, 15, 16, 17, 20, 24]);
    expect(px(d, "control-height")).toBe(38);
  });
  it("large and extra large raise every step by 1px and 2px and never exceed the next role (order kept)", () => {
    const d = block(":root");
    for (const [attr, delta] of [["large", 1], ["xlarge", 2]] as const) {
      const b = block(`:root[data-text-size="${attr}"]`);
      for (const s of steps) expect(px(b, s) - px(d, s)).toBeCloseTo(delta, 1);
      const vals = steps.map((s) => px(b, s));
      expect(vals).toEqual([...vals].sort((a, c) => a - c)); // the order of the roles is kept (already ascending)
      expect(px(b, "text-xs")).toBeLessThan(px(b, "text-ui"));
    }
  });
  it("pins the default computed values of the literals that were replaced by tokens (pixel-identical)", () => {
    const d = block(":root");
    expect(px(d, "text-2xs")).toBeCloseTo(11.2, 5);
    expect(px(d, "text-key")).toBeCloseTo(17.6, 5);
    expect(px(d, "text-2xl")).toBe(24);
    expect(px(d, "text-heading")).toBe(16);
    expect(px(d, "control-height-lg")).toBe(40);
    const app = readFileSync(resolve(process.cwd(), "../../apps/web/src/app.css"), "utf8");
    expect(app).toMatch(/\.calc-key \{[^}]*font-size: var\(--text-key\)/);
    expect(app).toMatch(/\.fav-heading \{[^}]*font-size: 0\.8em/);
  });
  it("QA-013/QA-006: Arabic small and body steps are one pixel larger than the English ones at every text size; the English default is untouched", () => {
    const small = ["text-2xs", "text-xs", "text-sm", "text-ui"];
    for (const [en, ar] of [[":root", ":root:lang(ar)"], [':root[data-text-size="large"]', ':root:lang(ar)[data-text-size="large"]'], [':root[data-text-size="xlarge"]', ':root:lang(ar)[data-text-size="xlarge"]']] as const) {
      const e = block(en), a = block(ar);
      for (const s of small) expect(px(a, s) - px(e, s), `${ar} ${s}`).toBeCloseTo(1, 1);
      expect(a, `${ar} must not override text-md (the body step keeps the shared metric; pinned geometry)`).not.toMatch(/--text-md\s*:/);
      const vals = [...small].map((s) => px(a, s));
      expect(vals).toEqual([...vals].sort((x, y) => x - y));
    }
  });
  it("comfortable density only makes controls and rows taller", () => {
    const b = block(':root[data-density="comfortable"]');
    expect(px(b, "control-height")).toBeGreaterThan(38);
    expect(px(b, "table-pad-y")).toBeGreaterThan(8);
  });
});

describe("German layout rule (D-426, inert until de is bundled)", () => {
  const css = readFileSync(resolve(process.cwd(), "src/tokens.css"), "utf8");
  it("hyphenates by dictionary under lang=de only, never by mid-word breaking", () => {
    const rule = css.match(/:root:lang\(de\)\s*\{([^}]*)\}/)?.[1] ?? "";
    expect(rule).toMatch(/hyphens:\s*auto/);
    expect(rule).toMatch(/word-break:\s*normal/);
    expect(rule).toMatch(/overflow-wrap:\s*normal/);
    expect(css).not.toMatch(/:lang\(en\)[^{]*\{[^}]*hyphens/);
  });
  it("does not activate for the effective language while de is unbundled", async () => {
    const { resolveEffectiveLanguage } = await import("./languageRegistry");
    expect(resolveEffectiveLanguage("de", ["ar", "en", "de"]).effective).toBe("en");
  });
});


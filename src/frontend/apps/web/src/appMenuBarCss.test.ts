import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/**
 * R5-1b review F1: the header MenuBar once reused `.menu-bar`, the class of the sidebar's top-level list (CascadingMenu), and its `align-items: center` shrank and centred every
 * sidebar entry. jsdom has no layout, so this pins the structure: the two components use different classes, and no rule keyed to the sidebar class carries the header bar's declarations.
 * The measured geometry (sidebar entries as wide as the list) is asserted in the browser by e2e/go-menu.spec.ts.
 */
const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, "app.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
const ui = (f: string) => readFileSync(join(here, "../../../packages/ui/src", f), "utf8");

describe("header menu bar and sidebar list use different classes", () => {
  it("MenuBar and CascadingMenu name different top-level classes", () => {
    const bar = /className="([^"]+)"/.exec(ui("MenuBar.tsx"))![1]!;
    const side = /topLevel \? "([^"]+)" : "menu-list"/.exec(ui("CascadingMenu.tsx"))![1]!;
    expect(bar).toBe("app-menu-bar");
    expect(side).toBe("menu-bar");
    expect(bar).not.toBe(side);
  });

  it("no rule on the sidebar's .menu-bar sets align-items, and every .app-menu-bar rule is scoped to the app class only", () => {
    const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ sel: m[1]!.trim(), body: m[2]! }));
    for (const r of rules.filter((x) => /(^|[\s,>])\.menu-bar(?![\w-])/.test(x.sel))) expect(r.body, r.sel).not.toMatch(/align-items/);
    for (const r of rules.filter((x) => x.sel.includes("app-menu-bar"))) expect(r.sel, r.sel).not.toMatch(/(^|[\s,>])\.menu-bar(?![\w-])/);
  });
});

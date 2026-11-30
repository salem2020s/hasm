import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/**
 * QA-09 / QA-10 / QA-11 stylesheet contract. jsdom has no layout engine, so the measured behaviour (no tiny scrollbars, sidebar scrolling, checkbox size) is asserted
 * in the browser by e2e/forms-menu.spec.ts; this test pins the STRUCTURE of the rules that produce it, so a later edit cannot quietly bring the problems back.
 */
const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, "app.css"), "utf8");
const tokens = readFileSync(join(here, "../../../packages/ui/src/tokens.css"), "utf8");
const MARK = "/* ---- Mobile web slice 3";
const base = css.slice(0, css.indexOf(MARK));
/** The declaration block of the first rule whose selector list is exactly `selector` (outside comments). */
function rule(source: string, selector: string): string {
  const stripped = source.replace(/\/\*[\s\S]*?\*\//g, "");
  const at = stripped.split("\n").findIndex((l) => l.startsWith(`${selector} {`));
  if (at < 0) throw new Error(`rule not found: ${selector}`);
  const rest = stripped.split("\n").slice(at).join("\n");
  return rest.slice(rest.indexOf("{") + 1, rest.indexOf("}"));
}

describe("QA-09 tokens", () => {
  it("defines the form text roles and the checkbox size once, in the token file", () => {
    expect(tokens).toMatch(/--text-label:\s*var\(--text-ui\)/);
    expect(tokens).toMatch(/--text-help:\s*var\(--text-sm\)/);
    expect(tokens).toMatch(/--check-size:\s*1\.125rem/);
  });
  it("the changed form rules use the tokens, not literals", () => {
    expect(rule(base, ".hint")).toContain("var(--text-help)");
    expect(rule(base, ".field-error")).toContain("var(--text-help)");
    expect(rule(base, ".field label")).toContain("var(--text-label)");
    expect(rule(base, 'input[type="checkbox"], input[type="radio"]')).toContain("var(--check-size)");
  });
});

describe("QA-11 forms", () => {
  it("fieldset: no default border/margin/padding and no content-based min-width (the source of the small scrollbars); a legend makes it a quiet titled group", () => {
    const f = rule(base, "fieldset");
    expect(f).toMatch(/min-width:\s*0/);
    expect(f).toMatch(/border:\s*0/);
    expect(f).toMatch(/margin:\s*0/);
    expect(f).toMatch(/padding:\s*0/);
    expect(rule(base, "fieldset:has(> legend)")).toMatch(/border:\s*1px solid var\(--color-border\)/);
  });

  it("checkboxes and radios are never stretched by the text-control rule and share one size", () => {
    expect(base).toContain('.field input:where(:not([type="checkbox"]):not([type="radio"])), .field select {');
    const c = rule(base, 'input[type="checkbox"], input[type="radio"]');
    expect(c).toMatch(/width:\s*var\(--check-size\)/);
    expect(c).toMatch(/height:\s*var\(--check-size\)/);
  });

  it("a checkbox label keeps its text directly beside the control (inline flex, small gap), not across the row", () => {
    const l = rule(base, 'label:has(> input[type="checkbox"]), label:has(> input[type="radio"])');
    expect(l).toMatch(/display:\s*inline-flex/);
    expect(l).toMatch(/align-items:\s*center/);
    expect(l).toMatch(/gap:\s*var\(--space-2\)/);
    expect(rule(base, "label.check, label.checkbox")).toMatch(/display:\s*inline-flex/);
  });

  it("disabled controls look and behave the same everywhere", () => {
    expect(rule(base, "input:disabled, select:disabled, textarea:disabled")).toContain("cursor: not-allowed");
    expect(rule(base, "label:has(> input:disabled)")).toContain("var(--color-text-muted)");
    expect(base).toContain(".field input[readonly], .field input:disabled, .field select:disabled");
  });

  it("form action rows align their buttons on one line", () => {
    expect(rule(base, ".actions")).toMatch(/align-items:\s*center/);
  });

  it("tab strip: nothing hangs outside it (a negative margin inside an overflow:auto strip is a 1px vertical overflow = a tiny scrollbar)", () => {
    expect(rule(base, ".tabs")).toMatch(/overflow-x:\s*auto/);
    expect(rule(base, ".tabs")).toMatch(/box-shadow:\s*inset/);
    expect(rule(base, ".tabs")).not.toMatch(/border-block-end/);
    expect(rule(base, ".tab")).not.toMatch(/margin-block-end:\s*-/);
  });

  it("never hides overflow globally to mask the problem", () => {
    const stripped = css.replace(/\/\*[\s\S]*?\*\//g, "");
    expect(stripped).not.toMatch(/(^|\n)\s*(\*|html|body|\.content|\.app-main|\.card|\.field|fieldset)\s*(,[^{]*)?\{[^}]*overflow(-[xy])?:\s*hidden/);
  });
});

describe("QA-10 sidebar menu", () => {
  it("the menu scrolls inside its own container (brand and page header stay put); it can shrink below its content", () => {
    const m = rule(base, ".cascading-menu-vertical");
    expect(m).toMatch(/overflow-y:\s*auto/);
    expect(m).toMatch(/min-height:\s*0/);
    expect(m).toMatch(/flex:\s*1 1 auto/);
    expect(rule(base, ".app-sidebar")).toMatch(/height:\s*100vh/);
  });

  it("groups expand inline: no absolutely positioned flyout inside the scrolling menu", () => {
    const l = rule(base, ".cascading-menu-vertical .menu-list");
    expect(l).toMatch(/position:\s*static/);
    expect(l).toMatch(/margin-inline-start/);
    expect(l).not.toMatch(/(^|[\s;])(left|right)\s*:/);
    expect(base).not.toContain(".cascading-menu-vertical .menu-bar > .menu-entry > .menu-list { top: 0");
  });

  it("the open caret turns by a logical-safe rotation and the RTL mirror still applies to the closed state", () => {
    expect(base).toContain('.menu-item[aria-expanded="true"] .menu-caret .icon { transform: rotate(90deg); }');
    expect(base).toContain(':root[dir="rtl"] .menu-caret .icon { transform: scaleX(-1); }');
  });
});

describe("placement", () => {
  it("every new base rule sits before the mobile slice-3 marker (which only holds media-query blocks)", () => {
    expect(css.indexOf("fieldset { min-width: 0")).toBeGreaterThan(0);
    expect(css.indexOf("fieldset { min-width: 0")).toBeLessThan(css.indexOf(MARK));
    expect(css.indexOf(".cascading-menu-vertical { padding")).toBeLessThan(css.indexOf(MARK));
  });
});

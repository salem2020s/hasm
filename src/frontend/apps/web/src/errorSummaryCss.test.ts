import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/** R4-3: the error-summary links keep a 44px touch target on coarse pointers (REGRESSION-SPEC Accessibility); the measured height is asserted in the browser by e2e-qa/errorTargets.spec.ts. */
const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8");
const MARK = "/* ---- Mobile web slice 3";

describe("error summary stylesheet contract", () => {
  it("has a coarse-pointer rule giving the link a block-size of 2.75rem, as a block display (all: unset made it inline), before the slice 3 marker", () => {
    const m = /@media \(pointer: coarse\) and \(hover: none\) \{ \.error-summary-link \{([^}]*)\} \}/.exec(css);
    expect(m).not.toBeNull();
    expect(m![1]).toMatch(/display: inline-flex/);
    expect(m![1]).toMatch(/min-block-size: 2\.75rem/);
    expect(css.indexOf(m![0])).toBeLessThan(css.indexOf(MARK));
  });
  it("uses logical properties only and keeps a visible focus ring on the link and on the focused summary", () => {
    const block = css.slice(css.indexOf(".error-summary {"), css.indexOf(".chip {"));
    expect(block).not.toMatch(/(^|[\s;{])(left|right|margin-left|margin-right|padding-left|padding-right)\s*:/);
    expect(block).toMatch(/\.error-summary-link:focus-visible \{ outline: 3px/);
    expect(block).toMatch(/\.error-summary:focus-visible \{ outline: 3px/);
  });
});

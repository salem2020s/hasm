import { render } from "@testing-library/react";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { Combobox, FIELD_SIZE_ROLES, I18nProvider, fieldSizeAttrs, type FieldSize } from "./index";

const tokens = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "tokens.css"), "utf8");
const ROLES = Object.keys(FIELD_SIZE_ROLES) as FieldSize[];

describe("field size role resolver (R4-1)", () => {
  it("has the six approved roles with the design min / preferred / max (rem)", () => {
    expect(ROLES).toEqual(["XS", "S", "M", "L", "XL", "Fluid"]);
    const triple = (r: FieldSize) => [FIELD_SIZE_ROLES[r].minRem, FIELD_SIZE_ROLES[r].prefRem, FIELD_SIZE_ROLES[r].maxRem];
    expect(triple("XS")).toEqual([4.5, 6, 8]);
    expect(triple("S")).toEqual([9, 10.5, 13]);
    expect(triple("M")).toEqual([12, 16, 22]);
    expect(triple("L")).toEqual([16, 23, 30]);
    expect(triple("XL")).toEqual([20, 32, 42]);
    expect(triple("Fluid")).toEqual([16, 16, 64]);
  });
  it("keeps min <= preferred <= max and tokens.css in step with the table", () => {
    for (const r of ROLES) {
      const { id, minRem, prefRem, maxRem } = FIELD_SIZE_ROLES[r];
      expect(minRem).toBeLessThanOrEqual(prefRem);
      expect(prefRem).toBeLessThanOrEqual(maxRem);
      for (const [k, v] of [["min", minRem], ["pref", prefRem], ["max", maxRem]] as const) expect(tokens).toContain(`--field-${id}-${k}: ${v}rem;`);
    }
  });
  it("resolves a role to one attribute on the wrapper and no role to none (layout unchanged)", () => {
    expect(fieldSizeAttrs("S")).toEqual({ "data-field-size": "s" });
    expect(fieldSizeAttrs("Fluid")).toEqual({ "data-field-size": "fluid" });
    expect(fieldSizeAttrs(undefined)).toBeUndefined();
  });
  it("is used by a stand-alone picker wrapper, with no maxlength or other value limit", () => {
    const { container } = render(<I18nProvider catalog={{ ar: {}, en: {} }}><Combobox id="c" label="C" options={[]} value="" onChange={() => undefined} size="XL" /></I18nProvider>);
    expect(container.querySelector(".combobox")!.getAttribute("data-field-size")).toBe("xl");
    expect(container.querySelector("input")!.hasAttribute("maxlength")).toBe(false);
  });
});

import { describe, expect, it } from "vitest";
import { isolateDigitRange } from "./format";

describe("F-112 digit range isolation", () => {
  it("isolates a Latin and an Arabic-Indic range, and leaves other text alone", () => {
    expect(isolateDigitRange("لاتينية (0-9)")).toBe("لاتينية (\u20660-9\u2069)");
    expect(isolateDigitRange("Latin (0-9)")).toBe("Latin (\u20660-9\u2069)");
    expect(isolateDigitRange("هندية عربية (\u0660-\u0669)")).toBe("هندية عربية (\u2066\u0660-\u0669\u2069)");
    expect(isolateDigitRange("No range")).toBe("No range");
  });
});

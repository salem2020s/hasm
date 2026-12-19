import { describe, expect, it } from "vitest";
import { buildMatchBody, isMatchAmountText, matchAmountFromTyped } from "../../../packages/api-client/src/lw/matchBody";
import { parseAmount } from "./amountInput";

/**
 * WP-C2-1 / CLEARANCE-C2 section 12 item 4: the typed texts go through the shared normaliser `parseAmount` FIRST and the request builder re-checks its canonical output.
 * Rejected typed texts (no request) and accepted ones (the body carries the canonical text, never the typed text).
 */
const S = "11111111-2222-3333-4444-555555555555";
const J = "22222222-2222-3333-4444-555555555555";
const sendable = (typed: string): string | null => {
  const p = parseAmount(typed);
  return p.ok && isMatchAmountText(p.value) ? p.value : null;
};

describe("typed Match amount: parseAmount then the grammar guard", () => {
  it("rejects the section 12 list", () => {
    for (const typed of ["", "0", "0.00", "-5", "+5", "1e2", "1,00.5", "5.", "0.12345", "1 0", "10000000000000000"]) expect(sendable(typed), JSON.stringify(typed)).toBeNull();
  });
  it("the shared normaliser still reads \".5\" as the exact 0.5 (shared policy QA-03 unchanged) ...", () => {
    expect(sendable(".5")).toBe("0.5");
  });
  it("... but the Match field refuses it (lead decision 2026-12-17: the approved clearance is binding)", () => {
    const fromTyped = (typed: string) => matchAmountFromTyped(typed, (t) => { const p = parseAmount(t); return p.ok ? p.value : null; });
    for (const typed of [".5", "-.5", " .5", "\u066B5", ",5"]) expect(fromTyped(typed), JSON.stringify(typed)).toBeNull();
    expect(fromTyped("0.5")).toBe("0.5");
    expect(fromTyped("\u0660\u066B\u0665\u0660")).toBe("0.50");
  });
  it("accepts grouped and Arabic-Indic input, sending the canonical Latin text", () => {
    expect(sendable("1,000.5")).toBe("1000.5");
    expect(sendable("٠٫٥٠")).toBe("0.50");
    expect(buildMatchBody(S, J, sendable("1,000.5")!)).toContain('"amount":1000.5}');
    expect(buildMatchBody(S, J, sendable("٠٫٥٠")!)).toContain('"amount":0.50}');
    expect(sendable("250.00")).toBe("250.00");
    expect(sendable("0.1234")).toBe("0.1234");
  });
});

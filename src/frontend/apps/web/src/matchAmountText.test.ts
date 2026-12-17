import { describe, expect, it } from "vitest";
import { buildMatchBody, isMatchAmountText } from "../../../packages/api-client/src/lw/matchBody";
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
  it("DEVIATION from the section 12 list: the shared normaliser reads \".5\" as the exact canonical 0.5, which passes the grammar", () => {
    expect(sendable(".5")).toBe("0.5");   // clearance lists `.5` as rejected; parseAmount (shared policy QA-03) accepts it, the value is exact, so it is recorded and not changed here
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

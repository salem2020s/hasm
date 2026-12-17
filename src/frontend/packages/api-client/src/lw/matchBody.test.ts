import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { MatchBodyError, buildMatchBody, defaultMatchAmount, isMatchAmountText } from "./matchBody";

const S = "11111111-2222-3333-4444-555555555555";
const J = "AAAAAAAA-bbbb-CCCC-dddd-eeeeeeeeeeee";

describe("buildMatchBody (raw body string, amount an unquoted JSON number)", () => {
  it("builds the exact raw body for the decimal classics and four decimals, no rounding", () => {
    for (const a of ["0.1", "0.2", "0.1234", "250.00", "1200.00", "0", "0.0001"].filter(isMatchAmountText)) {
      expect(buildMatchBody(S, J, a)).toBe(`{"statementLineId":"${S}","journalLineId":"${J}","amount":${a}}`);
    }
    const body = buildMatchBody(S, J, "0.3");
    expect(body).toContain('"amount":0.3}');
    expect(body).not.toContain("0.30000000000000004");
    expect(body).not.toContain('"amount":"');
    // the body is valid JSON whose amount is a number token (parsed only to prove the shape)
    expect(typeof (JSON.parse(buildMatchBody(S, J, "250.00")) as { amount: unknown }).amount).toBe("number");
    expect(buildMatchBody(S, J, "999999999999999.9999")).toContain('"amount":999999999999999.9999}');
  });

  it("refuses malformed ids and every non-grammar amount text before building anything", () => {
    for (const id of ["", "x", `${S}0`, `${S}"`, "11111111-2222-3333-4444-55555555555g"]) {
      expect(() => buildMatchBody(id, J, "1")).toThrow(MatchBodyError);
      expect(() => buildMatchBody(S, id, "1")).toThrow(MatchBodyError);
    }
    const bad = ["", "0", "0.00", "00", "-5", "+5", "1e2", "1,00.5", ".5", "5.", "0.12345", "1 0", "10000000000000000", "1234567890123456", "007", "1.", "1,5", " 1", "1 ", "0x10", "٠٫٥٠", "1\n"];
    for (const a of bad) {
      expect(isMatchAmountText(a), JSON.stringify(a)).toBe(false);
      expect(() => buildMatchBody(S, J, a), JSON.stringify(a)).toThrow(MatchBodyError);
    }
    expect(() => buildMatchBody(S, J, "1,5")).toThrow(expect.objectContaining({ reason: "amount" }));
    expect(() => buildMatchBody("x", J, "1")).toThrow(expect.objectContaining({ reason: "statement_line_id" }));
    expect(() => buildMatchBody(S, "x", "1")).toThrow(expect.objectContaining({ reason: "journal_line_id" }));
  });

  it("accepts the grammar edge cases", () => {
    for (const a of ["1", "0.5", "10", "100.25", "999999999999999", "0.0001", "1.1000"]) expect(isMatchAmountText(a), a).toBe(true);
  });

  it("contains no floating point parsing (source check)", () => {
    const src = readFileSync(new URL("./matchBody.ts", import.meta.url), "utf8").split("\n").filter((l) => !/^\s*(\*|\/\*|\/\/)/.test(l)).join("\n");
    expect(src).not.toMatch(/Number\s*\(|parseFloat|parseInt|Math\.|\bBigInt\b|JSON\.stringify|unary/);
  });
});

describe("defaultMatchAmount (section 12 fixtures, in the served scale and its trimmed twin)", () => {
  const cases: Array<[string, string, string, string]> = [
    ["money in, exact", "1200.00", "1200.00", "1200.00"],
    ["money in, exact trimmed", "1200", "1200", "1200"],
    ["money out, exact", "-250.00", "-250.00", "250.00"],
    ["money out, exact trimmed", "-250", "-250", "250"],
    ["money out, different scale", "-250.00", "-250.0000", "250.00"],
    ["money out, different scale (twin)", "-250", "-250.0000", "250"],
    ["money out, one decimal", "-250.0", "-250", "250.0"],
    ["dangling mark", "-250.", "-250", ""],
    ["partial", "-250.00", "-100.0000", ""],
    ["partial trimmed", "-250", "-100", ""],
    ["opposite signs", "250.00", "-250.00", ""],
    ["opposite signs trimmed", "-250", "250", ""],
    ["decimal classic 0.1", "0.1", "0.1", "0.1"],
    ["decimal classic 0.2", "0.2", "0.2", "0.2"],
    ["four decimals", "0.1234", "0.1234", "0.1234"],
    ["zero amount line", "0.00", "0", ""],
    ["a statement text that fails the grammar", "1e2", "1e2", ""],
    ["empty text", "", "", ""],
  ];
  for (const [name, statement, ledger, expected] of cases) {
    it(`${name}: ${statement} / ${ledger} -> "${expected}"`, () => {
      expect(defaultMatchAmount(statement, ledger)).toBe(expected);
      if (expected !== "") expect(buildMatchBody(S, J, defaultMatchAmount(statement, ledger))).toContain(`"amount":${expected}}`);
    });
  }

  it("a negative remainder never reaches a request body (F2c)", () => {
    for (const [s, l] of [["-250.00", "-250.00"], ["-1", "-1"], ["-0.1", "-0.1"]] as const) {
      const body = buildMatchBody(S, J, defaultMatchAmount(s, l));
      expect(JSON.parse(body).amount).toBeGreaterThan(0);
      expect(body.slice(body.indexOf('"amount"'))).not.toContain("-");
    }
  });
});

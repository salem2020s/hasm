import { describe, expect, it } from "vitest";
import { MAX_DIGITS, add, div, mul, neg, parseDec, sub, toText, type Dec } from "./decimal";
import { HISTORY_MAX, calcReducer, copyText, currentText, initialCalc, insertText, type CalcAction, type CalcState } from "./calcState";

const D = parseDec;
const run = (actions: CalcAction[], s: CalcState = initialCalc()) => actions.reduce(calcReducer, s);
const typeNum = (text: string): CalcAction[] => [...text].map((c): CalcAction => (c === "." ? { type: "point" } : c === "-" ? { type: "negate" } : { type: "digit", d: c }));
const calc = (a: string, op: "+" | "-" | "*" | "/", b: string, s = initialCalc()) => run([...typeNum(a), { type: "op", op }, ...typeNum(b), { type: "equals" }], s);

// A tiny seeded generator keeps the property-style checks deterministic (no Math.random, so a failure is reproducible).
function rng(seed: number) { let x = seed >>> 0; return () => { x = (Math.imul(x, 1664525) + 1013904223) >>> 0; return x / 2 ** 32; }; }
function randomDec(r: () => number): Dec {
  const int = BigInt(Math.floor(r() * 1e9)), fracDigits = Math.floor(r() * 9);
  const frac = Array.from({ length: fracDigits }, () => Math.floor(r() * 10)).join("");
  return D(`${r() < 0.4 ? "-" : ""}${int}${frac ? `.${frac}` : ""}`);
}
const eq = (a: Dec, b: Dec) => toText(a) === toText(b);

describe("calculator engine (slice 5): property-style identities on exact decimals", () => {
  it("add and sub are exact inverses; add and mul commute; zero and one are identities (300 seeded cases)", () => {
    const r = rng(7);
    for (let i = 0; i < 300; i++) {
      const a = randomDec(r), b = randomDec(r), zero = D("0"), one = D("1");
      expect(eq(sub(add(a, b), b), a)).toBe(true);
      expect(eq(add(a, b), add(b, a))).toBe(true);
      expect(eq(add(a, zero), a)).toBe(true);
      expect(eq(mul(a, one), a)).toBe(true);
      expect(eq(mul(a, b), mul(b, a))).toBe(true);
      expect(eq(sub(a, a), zero)).toBe(true);
      expect(eq(neg(neg(a)), a)).toBe(true);
    }
  });
  it("mul distributes over add exactly, and (a*b)/b returns a (b nonzero; the product fits the guard here)", () => {
    const r = rng(11);
    for (let i = 0; i < 200; i++) {
      const a = randomDec(r), b = randomDec(r), c = randomDec(r);
      expect(eq(mul(a, add(b, c)), add(mul(a, b), mul(a, c)))).toBe(true);
      if (b.n !== 0n) expect(eq(div(mul(a, b), b), a)).toBe(true);
    }
  });
  it("the classic cases: 0.1 + 0.2, 0.3 - 0.1, 0.1 * 3, 1.1 * 1.1 and 4.35 * 100 are exact decimals, never binary floating point", () => {
    expect(currentText(calc("0.1", "+", "0.2"))).toBe("0.3");
    expect(currentText(calc("0.3", "-", "0.1"))).toBe("0.2");
    expect(currentText(calc("0.1", "*", "3"))).toBe("0.3");
    expect(currentText(calc("1.1", "*", "1.1"))).toBe("1.21");
    expect(currentText(calc("4.35", "*", "100"))).toBe("435");   // 434.99999999999994 in binary floating point
  });
  it("large values stay exact; the overflow guard refuses instead of wrapping", () => {
    expect(copyText(calc("99999999999999999999999999999", "+", "1"))).toBe("100000000000000000000000000000");
    expect(copyText(calc("123456789012345678901234567890", "*", "987654321098765432109876543210"))).toBe(String(123456789012345678901234567890n * 987654321098765432109876543210n));
    let s = calc("999999999999999999999999999999", "*", "999999999999999999999999999999");   // 60 digits: allowed
    expect(s.error).toBeNull();
    for (let i = 0; i < 4 && !s.error; i++) s = run([{ type: "op", op: "*" }, ...typeNum("999999999999999999999999999999"), { type: "equals" }], s);
    expect(s.error).toBe("overflow");
    expect(copyText(s)).toBeNull();
    expect(MAX_DIGITS).toBe(80);
  });
  it("division rounding policy: 20 fraction digits, half away from zero, both signs; division by zero is an error", () => {
    expect(copyText(calc("2", "/", "3", initialCalc(10)))).toBe("0.6666666667");
    expect(toText(calc("2", "/", "3").acc!)).toBe("0.66666666666666666667");
    expect(toText(calc("-2", "/", "3").acc!)).toBe("-0.66666666666666666667");
    expect(copyText(calc("1", "/", "8", initialCalc(2)))).toBe("0.13");     // 0.125 shown to 2 digits: half away from zero
    expect(copyText(calc("-1", "/", "8", initialCalc(2)))).toBe("-0.13");
    expect(calc("1", "/", "0").error).toBe("div0");
  });
  it("negative numbers: leading minus, subtraction below zero, sign change of a result, never negative zero", () => {
    expect(copyText(calc("-5", "+", "2"))).toBe("-3");
    expect(copyText(calc("2", "-", "5"))).toBe("-3");
    expect(copyText(run([...typeNum("-0"), { type: "equals" }]))).toBe("0");
    expect(currentText(run([{ type: "negate" }], calc("2", "+", "3")))).toBe("-5");
  });
});

describe("percent, repeated equals, history and insertion value (slice 5)", () => {
  it("percent is the shown value divided by 100, exactly", () => {
    expect(currentText(run([...typeNum("250"), { type: "percent" }]))).toBe("2.5");
    expect(currentText(run([...typeNum("0.5"), { type: "percent" }]))).toBe("0.005");
    expect(currentText(run([...typeNum("-50"), { type: "percent" }]))).toBe("-0.5");
    expect(currentText(run([{ type: "percent" }], calc("40", "+", "10")))).toBe("0.5");   // after a result: replaces it with a new number
    expect(currentText(run([...typeNum("200"), { type: "op", op: "*" }, ...typeNum("15"), { type: "percent" }, { type: "equals" }]))).toBe("30");   // as an operand: only the operand
    expect(currentText(run([{ type: "percent" }]))).toBe("0");   // nothing to percent
  });
  it("percent is exact where binary floating point is not (0.07 % is 0.0007, 1.1 % is 0.011, 19.99 % chains)", () => {
    expect(currentText(run([...typeNum("0.07"), { type: "percent" }]))).toBe("0.0007");        // 0.07 / 100 = 0.0007000000000000001 in binary floating point
    expect(currentText(run([...typeNum("1.1"), { type: "percent" }]))).toBe("0.011");          // 0.011000000000000001
    expect(currentText(run([...typeNum("19.99"), { type: "percent" }]))).toBe("0.1999");
    expect(currentText(run([{ type: "percent" }, { type: "percent" }], run([...typeNum("19.99"), { type: "percent" }])))).toBe("0.00001999");   // chained
    expect(currentText(run([{ type: "percent" }], calc("0.1", "+", "0.2")))).toBe("0.003");
    expect(currentText(run([...typeNum("4.35"), { type: "percent" }, { type: "op", op: "*" }, ...typeNum("100"), { type: "equals" }]))).toBe("4.35");
  });
  it("package semantics: with an operator pending and nothing typed, percent applies to the running value (200 x % = is 400)", () => {
    expect(currentText(run([...typeNum("200"), { type: "op", op: "*" }, { type: "percent" }, { type: "equals" }]))).toBe("400");
    expect(currentText(run([...typeNum("50"), { type: "op", op: "+" }, ...typeNum("10"), { type: "percent" }, { type: "equals" }]))).toBe("50.1");
  });
  it("a very small percent keeps every digit (leading zeros are not typed digits); only a value that cannot be held exactly is an overflow", () => {
    const small = run([{ type: "set", text: `1.${"1".repeat(28)}` }, { type: "percent" }]);
    expect(small.error).toBeNull();
    expect(small.entry).toBe(`0.01${"1".repeat(28)}`);                                            // exact, not dropped, no misleading message
    expect(copyText(small)).toBe(`0.01${"1".repeat(28)}`);
    const tiny = calc("0.11111111111111111111", "*", "0.11111111111111111111");                 // scale 40
    expect(tiny.error).toBeNull();
    expect(run([{ type: "percent" }], tiny).error).toBe("overflow");                             // scale 42 cannot be held exactly
  });
  it("repeated equals repeats the last operation on the result (2 + 3 = = = is 11, 100 / 4 = = is 6.25)", () => {
    expect(currentText(run([{ type: "equals" }, { type: "equals" }], calc("2", "+", "3")))).toBe("11");
    expect(currentText(run([{ type: "equals" }], calc("100", "/", "4")))).toBe("6.25");
    expect(currentText(run([{ type: "equals" }], calc("10", "-", "20")))).toBe("-30");
  });
  it("repeated equals ends when a new number is typed: a plain number repeats nothing", () => {
    let s = run([{ type: "equals" }], calc("2", "*", "3"));
    expect(currentText(s)).toBe("18");
    s = run([...typeNum("7"), { type: "equals" }], s);
    expect(currentText(s)).toBe("7");
    expect(currentText(run([{ type: "equals" }], s))).toBe("7");
  });
  it("history and repeated equals show the exact operands and result, not the display-rounded ones", () => {
    const s = calc("1", "/", "3", initialCalc(4));
    expect(currentText(s)).toBe("0.3333");
    expect(s.history[0]).toEqual({ expr: "1 ÷ 3", result: "0.33333333333333333333" });
    const t = run([{ type: "equals" }], s);
    expect(t.history[0]!.expr).toBe("0.33333333333333333333 ÷ 3");
    expect(t.history[0]!.result).toBe("0.11111111111111111111");
  });
  it("history keeps finished calculations, newest first, at most 20; it survives C and is emptied only by Clear history", () => {
    let s = initialCalc();
    for (let i = 1; i <= HISTORY_MAX + 5; i++) s = calc(String(i), "+", "1", run([{ type: "clear" }], s));
    expect(s.history).toHaveLength(HISTORY_MAX);
    expect(s.history[0]).toEqual({ expr: `${HISTORY_MAX + 5} + 1`, result: String(HISTORY_MAX + 6) });
    expect(run([{ type: "clear" }], s).history).toHaveLength(HISTORY_MAX);
    expect(run([{ type: "clear_history" }], s).history).toEqual([]);
    expect(calc("1", "/", "0").history).toEqual([]);   // an error is not a calculation
  });
  it("insertText is the EXACT result (not display-rounded) and null while an operation is pending, on error or for an incomplete number", () => {
    const third = calc("2", "/", "3", initialCalc(2));
    expect(currentText(third)).toBe("0.67");
    expect(insertText(third)).toBe("0.66666666666666666667");
    expect(copyText(third)).toBe("0.67");
    expect(insertText(run([...typeNum("5"), { type: "op", op: "+" }, ...typeNum("3")]))).toBeNull();
    expect(insertText(calc("1", "/", "0"))).toBeNull();
    expect(insertText(run([{ type: "point" }]))).toBe("0");   // "0." is a complete number
    expect(insertText(run([{ type: "negate" }]))).toBeNull(); // a lone minus is not
    expect(insertText(run([...typeNum("12.50")]))).toBe("12.5");
    expect(insertText(initialCalc())).toBeNull();
  });
});

import { describe, expect, it } from "vitest";
import { DecimalError, add, div, mul, neg, parseDec, round, sub, toDisplayText, toText } from "./decimal";
import { calcReducer, copyText, currentText, initialCalc, type CalcAction, type CalcState } from "./calcState";

const D = parseDec;
const run = (actions: CalcAction[], s: CalcState = initialCalc()) => actions.reduce(calcReducer, s);
const typeNum = (text: string): CalcAction[] => [...text].map((c): CalcAction => (c === "." ? { type: "point" } : c === "-" ? { type: "negate" } : { type: "digit", d: c }));

describe("exact decimal arithmetic (BigInt, no floating point)", () => {
  it("0.1 + 0.2 is exactly 0.3 and 0.3 - 0.1 is exactly 0.2", () => {
    expect(toText(add(D("0.1"), D("0.2")))).toBe("0.3");
    expect(toText(sub(D("0.3"), D("0.1")))).toBe("0.2");
    expect(0.1 + 0.2).not.toBe(0.3); // the reason this module exists
  });
  it("large values stay exact beyond Number.MAX_SAFE_INTEGER", () => {
    expect(toText(add(D("9007199254740993"), D("1")))).toBe("9007199254740994");
    expect(toText(mul(D("123456789012345678901234567890"), D("987654321")))).toBe("121932631124828532112482853211126352690");
    expect(toText(mul(D("1.1"), D("1.1")))).toBe("1.21");
  });
  it("normalises: no trailing zeros, no negative zero, no exponent", () => {
    expect(toText(D("1.500"))).toBe("1.5");
    expect(toText(sub(D("0.5"), D("0.5")))).toBe("0");
    expect(toText(neg(D("0")))).toBe("0");
    expect(toText(D("0.0000001"))).toBe("0.0000001");
    expect(toText(D("-.5"))).toBe("-0.5");
  });
  it("rounds half away from zero (positive and negative)", () => {
    expect(toDisplayText(D("2.5"), 0)).toBe("3");
    expect(toDisplayText(D("-2.5"), 0)).toBe("-3");
    expect(toDisplayText(D("1.005"), 2)).toBe("1.01");
    expect(toDisplayText(D("-1.005"), 2)).toBe("-1.01");
    expect(toDisplayText(D("1.004"), 2)).toBe("1");
    expect(toDisplayText(D("0.4"), 0)).toBe("0");
    expect(toDisplayText(D("-0.4"), 0)).toBe("0");
    expect(toText(round(D("0.12345"), 3))).toBe("0.123");
  });
  it("repeating decimals use the defined precision (20 digits, half away) and the display precision rounds", () => {
    const third = div(D("1"), D("3"));
    expect(toText(third)).toBe("0.33333333333333333333");
    expect(toText(div(D("2"), D("3")))).toBe("0.66666666666666666667");
    expect(toDisplayText(third, 4)).toBe("0.3333");
    expect(toDisplayText(div(D("2"), D("3")), 4)).toBe("0.6667");
    expect(toText(div(D("-1"), D("3")))).toBe("-0.33333333333333333333");
    expect(toText(div(D("1"), D("-8")))).toBe("-0.125");
    expect(toText(div(D("10"), D("4")))).toBe("2.5");
    expect(toText(div(D("0.3"), D("0.1")))).toBe("3");
  });
  it("division by zero is an error, never Infinity or NaN", () => {
    expect(() => div(D("1"), D("0"))).toThrow(DecimalError);
    expect(() => div(D("1"), D("0.000"))).toThrow(DecimalError);
    expect(toText(div(D("0"), D("5")))).toBe("0");
  });
  it("refuses numbers beyond the size limit instead of wrapping", () => {
    let big = D("9".repeat(30));
    expect(() => { for (let i = 0; i < 5; i++) big = mul(big, big); }).toThrow(DecimalError);
  });
  it("rejects malformed text", () => {
    for (const bad of ["", ".", "-", "1e5", "1,5", "abc", "1.2.3"]) expect(() => D(bad)).toThrow();
  });
});

describe("calculator state machine", () => {
  it("0.1 + 0.2 = shows 0.3", () => {
    const s = run([...typeNum("0.1"), { type: "op", op: "+" }, ...typeNum("0.2"), { type: "equals" }]);
    expect(currentText(s)).toBe("0.3");
    expect(copyText(s)).toBe("0.3");
  });
  it("chains operations left to right and applies the display precision to the shown result only", () => {
    let s = run([...typeNum("1"), { type: "op", op: "/" }, ...typeNum("3"), { type: "equals" }], initialCalc(4));
    expect(currentText(s)).toBe("0.3333");
    s = run([{ type: "op", op: "*" }, ...typeNum("3"), { type: "equals" }], s);
    expect(currentText(s)).toBe("1"); // the exact 20-digit quotient times 3 is 0.99999999999999999999, shown to 4 digits as 1
    expect(toText(s.acc!)).toBe("0.99999999999999999999"); // exact internally; only the display rounds
  });
  it("division by zero shows an error, copy is disabled and the next digit starts over", () => {
    let s = run([...typeNum("5"), { type: "op", op: "/" }, ...typeNum("0"), { type: "equals" }]);
    expect(s.error).toBe("div0");
    expect(copyText(s)).toBeNull();
    s = run([{ type: "digit", d: "7" }], s);
    expect(s.error).toBeNull();
    expect(currentText(s)).toBe("7");
  });
  it("a digit after = starts a new number; an operator after = continues from the result", () => {
    let s = run([...typeNum("2"), { type: "op", op: "+" }, ...typeNum("3"), { type: "equals" }]);
    expect(run([...typeNum("9")], s).acc).toBeNull();
    s = run([{ type: "op", op: "*" }, ...typeNum("4"), { type: "equals" }], s);
    expect(currentText(s)).toBe("20");
  });
  it("negate, backspace, leading zeros and a single decimal point", () => {
    expect(currentText(run([{ type: "digit", d: "0" }, { type: "digit", d: "0" }, { type: "digit", d: "5" }]))).toBe("5");
    expect(currentText(run([...typeNum("1.2"), { type: "point" }, { type: "digit", d: "3" }]))).toBe("1.23");
    expect(currentText(run([...typeNum("12"), { type: "negate" }]))).toBe("-12");
    expect(currentText(run([...typeNum("12"), { type: "backspace" }]))).toBe("1");
    expect(currentText(run([{ type: "point" }, { type: "digit", d: "5" }]))).toBe("0.5");
    expect(copyText(run([...typeNum("-3"), { type: "op", op: "-" }, ...typeNum("4"), { type: "equals" }]))).toBe("-7");
  });
  it("limits typed digits and ignores malformed pasted text", () => {
    const s = run(Array.from({ length: 40 }, (): CalcAction => ({ type: "digit", d: "9" })));
    expect(currentText(s).length).toBe(30);
    expect(currentText(run([{ type: "set", text: "12abc" }]))).toBe("0");
    expect(currentText(run([{ type: "set", text: "12.5" }]))).toBe("12.5");
  });
  it("precision is clamped to 0..10", () => {
    expect(run([{ type: "precision", value: 99 }]).precision).toBe(10);
    expect(run([{ type: "precision", value: -3 }]).precision).toBe(0);
  });
});

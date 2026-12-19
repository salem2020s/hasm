import { I18nProvider } from "@hasm/ui";
import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { AmountInput } from "./AmountInput";
import { catalog } from "./messages";

vi.mock("./useDisplayFormat", () => ({ useDisplayFormat: () => ({ format: { dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null }, settings: null }) }));

function Harness({ onValue }: { onValue: (v: string | null, e?: string) => void }) {
  const [v, setV] = useState("");
  return <I18nProvider catalog={catalog}><AmountInput aria-label="amount" value={v} minFraction={2}
    onAmountChange={(x, e) => { onValue(x, e); if (x !== null) setV(x); }} /></I18nProvider>;
}
const input = () => screen.getByLabelText("amount") as HTMLInputElement;

describe("AmountInput (QA-021)", () => {
  it("emits the canonical exact decimal string for Latin and pasted Arabic-Indic input and formats on blur", () => {
    const seen: (string | null)[] = [];
    render(<Harness onValue={(v) => seen.push(v)} />);
    fireEvent.change(input(), { target: { value: "١٬٢٣٤٫٥" } });
    expect(seen.at(-1)).toBe("1234.5");
    fireEvent.blur(input());
    expect(input().value).toBe("1,234.50");
    fireEvent.change(input(), { target: { value: "0.1" } });
    expect(seen.at(-1)).toBe("0.1");
    expect(input()).toHaveAttribute("dir", "ltr");
  });

  it("refuses over-precise, negative and ambiguous text with a code and never rounds", () => {
    const seen: [string | null, string | undefined][] = [];
    render(<Harness onValue={(v, e) => seen.push([v, e])} />);
    fireEvent.change(input(), { target: { value: "1.23456" } });
    expect(seen.at(-1)).toEqual([null, "too_precise"]);
    fireEvent.change(input(), { target: { value: "-5" } });
    expect(seen.at(-1)).toEqual([null, "negative"]);
    fireEvent.change(input(), { target: { value: "1,23" } });
    expect(seen.at(-1)).toEqual([null, "grouping"]);
  });

  it("keeps a huge value exact (no float)", () => {
    const seen: (string | null)[] = [];
    render(<Harness onValue={(v) => seen.push(v)} />);
    fireEvent.change(input(), { target: { value: "999,999,999,999,999.9999" } });
    expect(seen.at(-1)).toBe("999999999999999.9999");
  });
});

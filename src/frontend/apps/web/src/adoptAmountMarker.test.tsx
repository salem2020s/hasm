import { I18nProvider } from "@hasm/ui";
import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { AmountInput, keepAmount } from "./AmountInput";
import { catalog } from "./messages";

vi.mock("./useDisplayFormat", () => ({ useDisplayFormat: () => ({ format: { dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null }, settings: null }) }));

let state = "";
function Harness() {
  const [v, setV] = useState("");
  state = v;
  return <I18nProvider catalog={catalog}><AmountInput aria-label="amount" value={v} maxFraction={2} onAmountChange={(x) => setV(keepAmount(x))} /></I18nProvider>;
}

describe("UI-19 adoption: refused amount entry on a one-text-per-field screen", () => {
  it("keeps what the user typed on screen, stores a never-valid marker, and the exact string once the text is valid", () => {
    render(<Harness />);
    const input = screen.getByLabelText("amount") as HTMLInputElement;
    fireEvent.change(input, { target: { value: "12.345" } });
    expect(input.value).toBe("12.345");               // not rewritten while typing
    expect(state).toBe("?");                           // the screen's own validation sees an invalid amount
    fireEvent.change(input, { target: { value: "1,234.5" } });
    expect(state).toBe("1234.5");                      // exact canonical string, no float
  });
});

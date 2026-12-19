import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { FilterDateInput } from "./FilterDateInput";

function ResetHost() {
  const [v, setV] = useState("");
  const [k, setK] = useState(0);
  return <><FilterDateInput aria-label="d" value={v} resetKey={k} onCommit={setV} /><button onClick={() => { setV(""); setK((n) => n + 1); }}>clear</button></>;
}

function Host({ onState }: { onState: (v: string) => void }) {
  const [v, setV] = useState("");
  return <><FilterDateInput aria-label="d" value={v} onCommit={(x) => { onState(x); setV(x); }} /><button onClick={() => setV("")}>reset</button><button onClick={() => setV("2026-02-03")}>load</button></>;
}

describe("FilterDateInput (date filter state never holds a partial date)", () => {
  it("a partial typed text does not reach the screen state and stays visible", () => {
    const onState = vi.fn();
    render(<Host onState={onState} />);
    const el = screen.getByLabelText("d") as HTMLInputElement;
    fireEvent.change(el, { target: { value: "2" } });
    fireEvent.change(el, { target: { value: "2026-1" } });
    fireEvent.change(el, { target: { value: "2026-13-40" } });   // complete shape, impossible date
    expect(onState).not.toHaveBeenCalled();
    expect(el.value).toBe("2026-13-40");
  });
  it("a complete valid ISO date is committed once; going partial again clears the filter to empty; clearing the text commits nothing more", () => {
    const onState = vi.fn();
    render(<Host onState={onState} />);
    const el = screen.getByLabelText("d") as HTMLInputElement;
    fireEvent.change(el, { target: { value: "2026-12-31" } });
    expect(onState.mock.calls).toEqual([["2026-12-31"]]);
    fireEvent.change(el, { target: { value: "2026-12-" } });
    expect(onState.mock.calls).toEqual([["2026-12-31"], [""]]);
    expect(el.value).toBe("2026-12-");
    fireEvent.change(el, { target: { value: "" } });
    expect(onState).toHaveBeenCalledTimes(2);
  });
  it("clearing a committed date commits the empty string", () => {
    const onState = vi.fn();
    render(<Host onState={onState} />);
    const el = screen.getByLabelText("d") as HTMLInputElement;
    fireEvent.change(el, { target: { value: "2026-12-31" } });
    fireEvent.change(el, { target: { value: "" } });
    expect(onState.mock.calls).toEqual([["2026-12-31"], [""]]);
  });
  it("a change from outside replaces the shown text", () => {
    render(<Host onState={() => {}} />);
    const el = screen.getByLabelText("d") as HTMLInputElement;
    fireEvent.click(screen.getByText("load"));
    expect(el.value).toBe("2026-02-03");
    fireEvent.click(screen.getByText("reset"));
    expect(el.value).toBe("");
  });
  it("Clear filters replaces a partial draft even though the committed value was already empty", () => {
    render(<ResetHost />);
    const el = screen.getByLabelText("d") as HTMLInputElement;
    fireEvent.change(el, { target: { value: "2026-0" } });
    expect(el.value).toBe("2026-0");
    fireEvent.click(screen.getByText("clear"));
    expect(el.value).toBe("");
  });
});

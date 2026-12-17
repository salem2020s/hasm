import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { monthEndOf, monthStartOf, snapshotWithDate, useFollowCompanyToday } from "./useCompanyToday";

describe("month helpers from the company date", () => {
  it("monthStartOf and monthEndOf (leap year, 30-day, 31-day, year end)", () => {
    expect(monthStartOf("2026-12-17")).toBe("2026-12-01");
    expect(monthEndOf("2026-12-17")).toBe("2026-12-31");
    expect(monthEndOf("2028-02-10")).toBe("2028-02-29");
    expect(monthEndOf("2027-02-10")).toBe("2027-02-28");
    expect(monthEndOf("2026-04-30")).toBe("2026-04-30");
    expect(monthEndOf("2027-01-01")).toBe("2027-01-31");
  });
});

describe("snapshotWithDate", () => {
  it("moves only the date key of a JSON snapshot and keeps the key order; a snapshot already holding it is returned as is", () => {
    const base = JSON.stringify({ kind: "receipt", date: "2026-12-17", note: "" });
    expect(snapshotWithDate(base, "date", "2026-12-18")).toBe(JSON.stringify({ kind: "receipt", date: "2026-12-18", note: "" }));
    expect(snapshotWithDate(base, "date", "2026-12-17")).toBe(base);
  });
});

describe("useDateDefault / useFollowCompanyToday", () => {
  function Probe({ today, touchedInitially = false }: { today: string; touchedInitially?: boolean }) {
    const [v, setV] = useState("seed");
    const [touched, setTouched] = useState(touchedInitially);
    useFollowCompanyToday(today, touched, setV);
    return <div><span data-testid="v">{v}</span><button type="button" onClick={() => setTouched(true)}>touch</button></div>;
  }
  it("applies the company date while untouched and again when it changes", () => {
    const { rerender } = render(<Probe today="2026-12-17" />);
    expect(screen.getByTestId("v")).toHaveTextContent("2026-12-17");
    rerender(<Probe today="2026-12-18" />);
    expect(screen.getByTestId("v")).toHaveTextContent("2026-12-18");
  });
  it("stops following once touched, and never applies when touched from the start", () => {
    const { rerender } = render(<Probe today="2026-12-17" />);
    fireEvent.click(screen.getByText("touch"));
    rerender(<Probe today="2026-12-18" />);
    expect(screen.getByTestId("v")).toHaveTextContent("2026-12-17");
    const second = render(<Probe today="2026-12-19" touchedInitially />);
    expect(second.getAllByTestId("v").at(-1)).toHaveTextContent("seed");
  });
});

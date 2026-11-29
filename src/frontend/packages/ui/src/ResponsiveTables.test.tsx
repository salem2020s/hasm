import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { ResponsiveTables, enhanceTables } from "./index";

function Table({ rows = 2, dir }: { rows?: number; dir?: "rtl" | "ltr" }) {
  return (
    <div dir={dir}>
      <div className="table-wrap" data-testid="wrap">
        <table className="data-table data-table--cards">
          <caption className="visually-hidden">{dir === "rtl" ? "الحسابات" : "Accounts"}</caption>
          <thead><tr><th scope="col">{dir === "rtl" ? "الرمز" : "Code"}</th><th scope="col" data-priority="low">{dir === "rtl" ? "الفرع" : "Branch"}</th><th scope="col">Actions</th></tr></thead>
          <tbody>
            {rows === 0 && <tr><td colSpan={3}>None</td></tr>}
            {Array.from({ length: rows }, (_, i) => <tr key={i}><td>C{i}</td><td>B{i}</td><td><button type="button">Edit</button></td></tr>)}
          </tbody>
        </table>
      </div>
    </div>
  );
}

describe("ResponsiveTables (mobile web slice 4)", () => {
  it.each([["en", "ltr", "Accounts", "Code"], ["ar", "rtl", "الحسابات", "الرمز"]] as const)("%s: scroll wrapper is a named, keyboard-focusable region and cells carry their header", async (_l, dir, caption, head) => {
    const { container } = render(<><ResponsiveTables /><Table dir={dir} /></>);
    const wrap = screen.getByTestId("wrap");
    await waitFor(() => expect(wrap.getAttribute("tabindex")).toBe("0"));
    expect(wrap.getAttribute("role")).toBe("region");
    expect(screen.getByRole("region", { name: caption })).toBe(wrap);
    const cells = container.querySelectorAll("tbody td");
    expect(cells[0]!.getAttribute("data-label")).toBe(head);
    expect(cells[2]!.getAttribute("data-label")).toBe("Actions");
    // the low-priority marker is propagated to every cell of that column and to no other
    expect(cells[1]!.getAttribute("data-priority")).toBe("low");
    expect(cells[0]!.hasAttribute("data-priority")).toBe(false);
  });

  it("can be reached with Tab before the first row control", async () => {
    render(<><ResponsiveTables /><Table /></>);
    const wrap = screen.getByTestId("wrap");
    await waitFor(() => expect(wrap.getAttribute("tabindex")).toBe("0"));
    await userEvent.tab();
    expect(document.activeElement).toBe(wrap);
    await userEvent.tab();
    expect(document.activeElement).toBe(screen.getAllByRole("button", { name: "Edit" })[0]);
  });

  it("labels rows added later (re-render) and leaves a spanning empty-state row unlabeled", async () => {
    const { container, rerender } = render(<><ResponsiveTables /><Table rows={0} /></>);
    const wrap = screen.getByTestId("wrap");
    await waitFor(() => expect(wrap.getAttribute("tabindex")).toBe("0"));
    expect(container.querySelector("tbody td")!.hasAttribute("data-label")).toBe(false);
    rerender(<><ResponsiveTables /><Table rows={3} /></>);
    await waitFor(() => expect(container.querySelectorAll("tbody td[data-label]").length).toBe(9));
  });

  it("is idempotent and changes no text content", () => {
    const { container } = render(<Table />);
    const before = container.textContent;
    enhanceTables(container); const html = container.innerHTML;
    enhanceTables(container);
    expect(container.innerHTML).toBe(html);
    expect(container.textContent).toBe(before);
  });

  it("flags a wrapper wider than its box as scrollable and clears the flag", () => {
    const { container } = render(<Table />);
    const wrap = screen.getByTestId("wrap");
    Object.defineProperty(wrap, "scrollWidth", { configurable: true, value: 900 });
    Object.defineProperty(wrap, "clientWidth", { configurable: true, value: 300 });
    enhanceTables(container);
    expect(wrap.dataset.scrollable).toBe("true");
    Object.defineProperty(wrap, "scrollWidth", { configurable: true, value: 300 });
    enhanceTables(container);
    expect(wrap.dataset.scrollable).toBeUndefined();
  });
});

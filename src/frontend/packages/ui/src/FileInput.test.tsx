import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { FileInput } from "./FileInput";

const file = (name: string) => new File(["x"], name, { type: "text/csv" });

describe("FileInput (catalogue-labelled file control)", () => {
  it("keeps the native input (label, accept, aria) and draws the translated button and empty state", () => {
    render(<><label htmlFor="f">Statement</label><FileInput id="f" accept=".csv" aria-describedby="h" chooseLabel="اختيار ملف" noFileLabel="لم يُختر ملف" onFile={() => {}} /></>);
    const input = screen.getByLabelText("Statement");
    expect(input).toHaveAttribute("type", "file");
    expect(input).toHaveAttribute("accept", ".csv");
    expect(input).toHaveAttribute("aria-describedby", "h");
    expect(screen.getByText("اختيار ملف")).toBeInTheDocument();
    expect(screen.getByText("لم يُختر ملف")).toBeInTheDocument();
  });
  it("shows the chosen file name instead of the empty text and reports the file", () => {
    const onFile = vi.fn();
    render(<FileInput id="f" aria-label="f" chooseLabel="Choose file" noFileLabel="No file chosen" onFile={onFile} />);
    fireEvent.change(screen.getByLabelText("f"), { target: { files: [file("jan.csv")] } });
    expect(onFile).toHaveBeenCalledWith(expect.objectContaining({ name: "jan.csv" }));
    expect(screen.getByText("jan.csv")).toBeInTheDocument();
    expect(screen.queryByText("No file chosen")).toBeNull();
  });
  it("a changed resetKey clears the selection in place: same element, focus kept, nothing chosen again", () => {
    const { rerender } = render(<FileInput id="f" aria-label="f" chooseLabel="Choose file" noFileLabel="No file chosen" resetKey={0} onFile={() => {}} />);
    fireEvent.change(screen.getByLabelText("f"), { target: { files: [file("a.txt")] } });
    expect(screen.getByText("a.txt")).toBeInTheDocument();
    const input = screen.getByLabelText("f") as HTMLInputElement;
    input.focus();
    rerender(<FileInput id="f" aria-label="f" chooseLabel="Choose file" noFileLabel="No file chosen" resetKey={1} onFile={() => {}} />);
    expect(screen.getByLabelText("f")).toBe(input);
    expect(document.activeElement).toBe(input);
    expect(screen.queryByText("a.txt")).toBeNull();
    expect(screen.getByText("No file chosen")).toBeInTheDocument();
  });
});

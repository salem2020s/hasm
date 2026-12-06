import { act, fireEvent, render, screen } from "@testing-library/react";
import { useRef } from "react";
import { describe, expect, it } from "vitest";
import { HorizontalScrollRail } from "./HorizontalScrollRail";

function Fixture({ direction }: { direction: "ltr" | "rtl" }) {
  const viewport = useRef<HTMLDivElement>(null);
  const content = useRef<HTMLDivElement>(null);
  return (
    <>
      <div ref={viewport} tabIndex={0} dir={direction} data-testid="viewport">
        <div ref={content}><input aria-label="Draft description" defaultValue="Keep this draft" /></div>
      </div>
      <HorizontalScrollRail viewport={viewport} content={content} label="Scroll columns" direction={direction} />
    </>
  );
}

describe("horizontal scroll rail", () => {
  for (const direction of ["ltr", "rtl"] as const) {
    it(`synchronizes both sides and reaches the logical endpoints in ${direction}`, () => {
      render(<Fixture direction={direction} />);
      const viewport = screen.getByTestId("viewport");
      Object.defineProperties(viewport, { clientWidth: { value: 300 }, scrollWidth: { value: 900 } });
      fireEvent.resize(window);
      const rail = screen.getByRole("region", { name: "Scroll columns" });
      expect(rail).toHaveAttribute("dir", direction);
      const sign = direction === "rtl" ? -1 : 1;
      viewport.scrollLeft = sign * 230;
      fireEvent.scroll(viewport);
      expect(rail.scrollLeft).toBe(sign * 230);
      rail.scrollLeft = sign * 180;
      fireEvent.scroll(rail);
      expect(viewport.scrollLeft).toBe(sign * 180);
      fireEvent.keyDown(rail, { key: "Home" });
      expect(viewport.scrollLeft).toBe(0);
      fireEvent.keyDown(rail, { key: direction === "rtl" ? "ArrowLeft" : "ArrowRight" });
      expect(viewport.scrollLeft).toBe(sign * 30);
      fireEvent.keyDown(rail, { key: "End" });
      expect(viewport.scrollLeft).toBe(sign * 600);
      expect(rail.scrollLeft).toBe(sign * 600);
    });
  }

  it("only exposes one proxy while there is overflow and returns focus to the same viewport when it fits", () => {
    render(<Fixture direction="ltr" />);
    const viewport = screen.getByTestId("viewport");
    const draft = screen.getByRole("textbox", { name: "Draft description" });
    let contentWidth = 900;
    Object.defineProperties(viewport, { clientWidth: { value: 300 }, scrollWidth: { get: () => contentWidth } });
    expect(screen.queryByRole("region", { name: "Scroll columns" })).toBeNull();
    fireEvent.resize(window);
    const rail = screen.getByRole("region", { name: "Scroll columns" });
    act(() => rail.focus());
    contentWidth = 300;
    fireEvent.resize(window);
    expect(rail).not.toBeVisible();
    expect(viewport).toHaveFocus();
    expect(screen.getByRole("textbox", { name: "Draft description" })).toBe(draft);
    expect(draft).toHaveValue("Keep this draft");
  });
});

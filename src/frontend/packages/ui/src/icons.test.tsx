import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { SettingsIcon } from "./icons";

describe("SettingsIcon (QA-041)", () => {
  it("is a toothed gear outline with a centre hole, decorative, not radial sun rays", () => {
    const { container } = render(<SettingsIcon />);
    const svg = container.querySelector("svg")!;
    expect(svg.getAttribute("aria-hidden")).toBe("true");
    const gear = svg.querySelector('path[data-icon="gear"]')!;
    expect((gear.getAttribute("d") ?? "").match(/L/g)!.length).toBeGreaterThanOrEqual(24);   // 8 teeth x 4 corners
    expect(svg.querySelector("circle")).not.toBeNull();
    expect(svg.querySelectorAll("path").length).toBe(1);
  });
});

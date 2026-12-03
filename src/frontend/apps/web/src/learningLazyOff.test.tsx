import { createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Harness } from "./fixtures/learningKit";

/** UI slice 6a lazy loading, one scenario per file (each test file has its own module registry, so a chunk loaded by one scenario never hides the next). All four choices off: nothing is requested or subscribed. */
const loads = vi.hoisted(() => ({ lessons: 0, tours: 0 }));
vi.mock("./learning/LearningPanel", async (orig) => { loads.lessons++; return await orig<object>(); });
vi.mock("./learning/tours", async (orig) => { loads.tours++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("lazy loading (slice 6a)", () => {
  it("no lesson chunk, no tour chunk and no field-help listener until the user asks", async () => {
    const add = vi.spyOn(document, "addEventListener");
    render(<Harness store={createMemoryPreferenceStore()} />);
    await new Promise((r) => setTimeout(r, 50));
    expect(loads.lessons).toBe(0);
    expect(loads.tours).toBe(0);
    expect(add.mock.calls.filter((a) => a[0] === "focusin")).toHaveLength(0);
    expect(screen.getByTestId("assist-off")).toBeInTheDocument();
  });
});

import { createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Harness, seed } from "./fixtures/learningKit";

/** UI slice 6a lazy loading, one scenario per file (each test file has its own module registry, so a chunk loaded by one scenario never hides the next). Learning Mode only: the lesson chunk, never the tour chunk. */
const loads = vi.hoisted(() => ({ lessons: 0, tours: 0 }));
vi.mock("./learning/LearningPanel", async (orig) => { loads.lessons++; return await orig<object>(); });
vi.mock("./learning/tours", async (orig) => { loads.tours++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("lazy loading (slice 6a)", () => {
  it("Learning Mode requests the lesson chunk and nothing else", async () => {
    render(<Harness store={createMemoryPreferenceStore(seed({ mode: true }))} />);
    await screen.findByTestId("learning-panel");
    expect(loads.lessons).toBeGreaterThan(0);
    expect(loads.tours).toBe(0);
  });
});

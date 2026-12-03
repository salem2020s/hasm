import { createMemoryPreferenceStore } from "@hasm/ui";
import { render, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Harness, seed } from "./fixtures/learningKit";

/** UI slice 6a lazy loading, one scenario per file (each test file has its own module registry, so a chunk loaded by one scenario never hides the next). First-visit suggestions only: the tour chunk, never the lesson chunk. */
const loads = vi.hoisted(() => ({ lessons: 0, tours: 0 }));
vi.mock("./learning/LearningPanel", async (orig) => { loads.lessons++; return await orig<object>(); });
vi.mock("./learning/tours", async (orig) => { loads.tours++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("lazy loading (slice 6a)", () => {
  it("First-visit suggestions request the tour chunk and no lesson", async () => {
    render(<Harness store={createMemoryPreferenceStore(seed({ firstVisit: true }))} />);
    await waitFor(() => expect(loads.tours).toBeGreaterThan(0));
    expect(loads.lessons).toBe(0);
  });
});

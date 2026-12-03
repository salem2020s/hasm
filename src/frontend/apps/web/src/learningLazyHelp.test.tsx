import { createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { Harness } from "./fixtures/learningKit";

/** UI slice 6a lazy loading, one scenario per file (each test file has its own module registry, so a chunk loaded by one scenario never hides the next). The Help menu is an explicit request: the tour chunk only when it is opened. */
const loads = vi.hoisted(() => ({ lessons: 0, tours: 0 }));
vi.mock("./learning/LearningPanel", async (orig) => { loads.lessons++; return await orig<object>(); });
vi.mock("./learning/tours", async (orig) => { loads.tours++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("lazy loading (slice 6a)", () => {
  it("opening the Help menu requests the tour chunk (and never a lesson)", async () => {
    render(<Harness store={createMemoryPreferenceStore()} />);
    expect(loads.tours).toBe(0);
    await userEvent.click(screen.getByTestId("help-menu-button"));
    await waitFor(() => expect(loads.tours).toBeGreaterThan(0));
    expect(loads.lessons).toBe(0);
  });
});

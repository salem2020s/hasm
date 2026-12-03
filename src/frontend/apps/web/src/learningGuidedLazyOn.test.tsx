import { createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Harness, seed } from "./fixtures/learningKit";

/** UI slice 7a-1 lazy loading: the procedure engine chunk is requested when Interactive guided assistance is on. One scenario per file. */
const loads = vi.hoisted(() => ({ engine: 0 }));
vi.mock("./learning/assistant/GuidedHost", async (orig) => { loads.engine++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("engine chunk (slice 7a-1)", () => {
  it("is requested when guided assistance is on", async () => {
    render(<Harness store={createMemoryPreferenceStore(seed({ guided: true }))} />);
    await screen.findByTestId("assist-guided-engine", undefined, { timeout: 3000 });
    expect(loads.engine).toBeGreaterThan(0);
  });
});

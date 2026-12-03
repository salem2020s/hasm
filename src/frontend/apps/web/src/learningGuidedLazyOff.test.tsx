import { createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Harness, seed } from "./fixtures/learningKit";

/** UI slice 7a-1: with guided assistance OFF (even with every other choice on) the engine chunk is never requested. One scenario per file. */
const loads = vi.hoisted(() => ({ engine: 0 }));
vi.mock("./learning/assistant/GuidedHost", async (orig) => { loads.engine++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("engine chunk (slice 7a-1)", () => {
  it("is never requested while guided assistance is off", async () => {
    render(<Harness store={createMemoryPreferenceStore(seed({ mode: true, fieldHelp: true, firstVisit: true }))} />);
    await screen.findByTestId("learning-panel");
    await new Promise((r) => setTimeout(r, 50));
    expect(loads.engine).toBe(0);
    expect(screen.queryByTestId("assist-guided-engine")).toBeNull();
  });
});

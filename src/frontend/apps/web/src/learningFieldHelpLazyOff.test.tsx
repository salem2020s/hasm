import { createMemoryPreferenceStore } from "@hasm/ui";
import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Harness, seed } from "./fixtures/learningKit";

/** UI slice 7b lazy loading: with Field-level help OFF (every other choice on) the field-help content is never requested, and no assistant guidance content is requested without guided assistance. One scenario per file. */
const loads = vi.hoisted(() => ({ help: 0, guide: 0 }));
vi.mock("./learning/fieldHelp", async (orig) => { loads.help++; return await orig<object>(); });
vi.mock("./learning/assistant/GuidedHost", async (orig) => { loads.guide++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("field help and guide content (slice 7b)", () => {
  it("neither the field-help bundle nor the guided chunk is requested while their choices are off", async () => {
    render(<Harness store={createMemoryPreferenceStore(seed({ mode: true, firstVisit: true }))} />);
    await screen.findByTestId("learning-panel");
    fireEvent.focusIn(screen.getByLabelText("date"));
    await new Promise((r) => setTimeout(r, 50));
    expect(loads.help).toBe(0);
    expect(loads.guide).toBe(0);
    expect(screen.queryByTestId("assist-field-help")).toBeNull();
    expect(screen.queryByTestId("guide")).toBeNull();
  });
});

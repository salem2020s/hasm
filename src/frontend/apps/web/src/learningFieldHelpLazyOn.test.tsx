import { createMemoryPreferenceStore } from "@hasm/ui";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { Harness, seed } from "./fixtures/learningKit";

/** UI slice 7b lazy loading: the field-help bundle is requested only when Field-level help is on AND a field is focused. One scenario per file. */
const loads = vi.hoisted(() => ({ help: 0 }));
vi.mock("./learning/fieldHelp", async (orig) => { loads.help++; return await orig<object>(); });
vi.mock("./auth", () => ({ useAuth: () => ({ can: () => true, canAny: () => true, user: { id: "u1", displayName: "Amal" } }) }));
window.location.hash = "#/accounting/journal";

describe("field help content (slice 7b)", () => {
  it("is not requested until a field is focused, then loaded once", async () => {
    render(<Harness store={createMemoryPreferenceStore(seed({ fieldHelp: true }))} />);
    await screen.findByTestId("assist-field-help");
    await new Promise((r) => setTimeout(r, 50));
    expect(loads.help).toBe(0);
    fireEvent.focusIn(screen.getByLabelText("date"));
    await waitFor(() => expect(screen.getByTestId("assist-field-state")).toHaveTextContent("The entry date decides the fiscal period"));
    expect(loads.help).toBe(1);
  });
});

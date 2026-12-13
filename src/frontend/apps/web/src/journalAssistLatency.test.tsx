import type { JournalEntry } from "@hasm/api-client";
import { fireEvent, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { A, header, jline, journalClient, mountApp, openExisting, openPanel } from "./fixtures/journalKit";
import { assistantBus } from "./learning/assistant/events";

/** UI slice 7b: typing latency with a 100-line journal is not regressed by publishing or by a running guide (fixed work per keystroke; nothing scales with the number of lines). */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; assistantBus.clear(); });

const hundred = (): JournalEntry => {
  const lines = Array.from({ length: 100 }, (_, i) => jline({ id: `l${i}`, lineNo: i + 1, accountId: i % 2 ? "a2" : "a1", debit: i % 2 ? "0.0000" : "10.0000", credit: i % 2 ? "10.0000" : "0.0000", baseDebit: i % 2 ? "0.0000" : "10.0000", baseCredit: i % 2 ? "10.0000" : "0.0000" }));
  return { entry: header({ revision: 3 }), balanced: true, baseDebitTotal: "500.0000", baseCreditTotal: "500.0000", requiredApprovals: 1, lines, approvals: [], events: [] };
};

/** 12 keystrokes (growing text through the field's own change handler) in the debit field of line 50; returns the elapsed milliseconds. */
function typeInLine50(): number {
  const field = screen.getAllByLabelText(A("jrn.debit"))[48] as HTMLInputElement;
  const t0 = performance.now();
  let v = "";
  for (let i = 0; i < 12; i++) { v += String(i % 10); fireEvent.change(field, { target: { value: v } }); }
  return performance.now() - t0;
}

describe("100-line journal", () => {
  it("builds no event while typing without a subscriber, and a running guide adds no per-line work", async () => {
    const real = assistantBus.publish.bind(assistantBus);
    let built = 0;
    vi.spyOn(assistantBus, "publish").mockImplementation((build, scope) => real(() => { built++; return build(); }, scope));
    mountApp(journalClient({}, { existing: hundred() }), { guided: true });
    await openExisting();
    expect(screen.getAllByLabelText(A("jrn.debit"))).toHaveLength(100);
    const off = [typeInLine50(), typeInLine50(), typeInLine50()].sort((a, b) => a - b)[1]!;    // median of three: guide not started, nobody subscribed
    expect(built).toBe(0);                                                                      // typing amounts constructs nothing (events are committed on leaving the field)
    // Load the lazy host before exercising guide controls; latency is measured only while typing.
    await import("./learning/assistant/GuidedHost");
    await openPanel();
    await userEvent.click(await screen.findByTestId("guide-primary"));
    for (let i = 0; i < 3; i++) await userEvent.click(screen.getByTestId("guide-skip"));        // now at the amount step: subscribed and highlighting
    expect(assistantBus.subscriberCount).toBe(1);
    const before = built;
    const on = [typeInLine50(), typeInLine50(), typeInLine50()].sort((a, b) => a - b)[1]!;
    // typing in an amount field publishes at most the (rare) balance verdict change, never one event per keystroke
    expect(built - before).toBeLessThanOrEqual(2);
    // timing sanity (jsdom is noisy, so the bound is generous): the guide never makes a keystroke more than ~1.5x slower, plus a fixed allowance
    expect(on).toBeLessThan(off * 1.5 + 250);
    vi.restoreAllMocks();
  }, 60000);
});

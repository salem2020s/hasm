import { fireEvent, screen } from "@testing-library/react";
import { beforeEach, describe, it } from "vitest";
import { journalClient, mountApp, openNew } from "./fixtures/journalKit";
import { expectFollowsZone, expectKeepsTyped, slowSettings, withLateClock } from "./lateZone.testkit";

/**
 * Q-L41 (A7-M1, D-278): the default journal ENTRY DATE is the company business date (the date picks the fiscal period and the rate). Only the DEFAULT changes: the field stays visible,
 * required and editable, and the server validates the entry date exactly as before (a date outside every fiscal period, or in a closed period, is refused by the posting rules).
 */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const read = () => document.getElementById("jrn-date") as HTMLInputElement;
const type = (el: HTMLInputElement, v: string) => fireEvent.change(el, { target: { value: v } });
const open = async (s: ReturnType<typeof slowSettings>) => { mountApp(journalClient({ getSettings: s.fn })); await screen.findByTestId("company-name"); await openNew(); };

describe("journal entry date default", () => {
  it("follows the company zone while untouched (UTC date first, company date when the zone arrives late)", async () => {
    await withLateClock(async () => { const s = slowSettings(); await open(s); await expectFollowsZone(read, s); });
  });
  it("never overwrites a date the user typed", async () => {
    await withLateClock(async () => { const s = slowSettings(); await open(s); await expectKeepsTyped(read, type, s); });
  });
});

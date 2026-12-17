import { fireEvent, screen } from "@testing-library/react";
import { beforeEach, describe, it } from "vitest";
import { fillDescription, journalClient, mountApp, openExisting, openNew, savedEntry } from "./fixtures/journalKit";
import { BEFORE_MIDNIGHT, expectFollowsZone, expectKeepsTyped, expectLoadedKept, expectNoMidnightFlip, slowSettings, withLateClock } from "./lateZone.testkit";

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
  it("does not flip to the next day when company midnight passes while the form is open (no zone change)", async () => {
    await withLateClock(async () => { const s = slowSettings(); await open(s); await expectNoMidnightFlip(read, s, () => fillDescription("after midnight")); }, BEFORE_MIDNIGHT);
  });
  it("never overwrites the date of a loaded entry when the zone arrives", async () => {
    await withLateClock(async () => {
      const s = slowSettings(); const e = savedEntry(1);
      mountApp(journalClient({ getSettings: s.fn }, { existing: e })); await screen.findByTestId("company-name"); await openExisting();
      await expectLoadedKept(read, e.entry.entryDate, s);
    });
  });
});

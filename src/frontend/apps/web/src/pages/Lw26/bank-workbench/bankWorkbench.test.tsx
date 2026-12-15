import { fireEvent, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { recwbAr, recwbEn } from "../../../messages.lwb1.recwb";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, pickEntity, renderLw16, sameKeys } from "../../Lw16/kit/testKit";
import { DifferencePage, FlagsPage, UnmatchedLinesPage } from "./BankWorkbenchPages";

const ACC = "22222222-2222-2222-2222-222222222222";
const run = () => fireEvent.click(screen.getByRole("button", { name: /run/i }));

describe("LW-M26 bank reconciliation workbench (read only)", () => {
  it("unmatched lines: nothing is read until an account id is given; the account goes into the path", async () => {
    const transport = fakeTransportWithLookup(() => ({ items: [{ id: "l1", date: "2026-03-01", amount: 125.5, currency: "USD", reference: "WIRE-77" }], total: 1, limit: 200, offset: 0 }), fakeLookup({ bankAccount: [{ id: ACC, label: "Main account" }] }));
    renderLw16(<UnmatchedLinesPage transport={transport} />);
    expect(transport.getJson).not.toHaveBeenCalled();
    await pickEntity(recwbEn["lwb1.rwb.bankAccountId"], "Main account");
    run();
    expect(await screen.findByText("WIRE-77")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toContain(`/accounts/${ACC}/statement-lines/unmatched`);
  });

  it("difference: one row per currency, never a combined total, and the matched state is a label", async () => {
    const transport = fakeTransportWithLookup(() => ({ items: [
      { currency: "USD", unmatchedStatementNet: 10, unmatchedLedgerNet: 4, unmatchedStatementLines: 1, unmatchedLedgerLines: 1, difference: 6, isFullyMatched: false },
      { currency: "EUR", unmatchedStatementNet: 0, unmatchedLedgerNet: 0, unmatchedStatementLines: 0, unmatchedLedgerLines: 0, difference: 0, isFullyMatched: true },
    ] }), fakeLookup({ bankAccount: [{ id: ACC, label: "Main account" }] }));
    renderLw16(<DifferencePage transport={transport} />);
    await pickEntity(recwbEn["lwb1.rwb.bankAccountId"], "Main account");
    run();
    expect(await screen.findByText(recwbEn["lwb1.rwb.df.open"])).toBeInTheDocument();
    expect(screen.getByText(recwbEn["lwb1.rwb.df.matched"])).toBeInTheDocument();
    expect(screen.getAllByRole("row").length).toBe(3);   // header plus one per currency
    expect(transport.getJson.mock.calls[0][0]).toContain(`/accounts/${ACC}/difference`);
  });

  it("flags: opens on load asking for open flags only, and a 403 shows the forbidden state", async () => {
    const transport = fakeTransport(() => ({ items: [{ id: "f1", matchId: "m1", sessionId: "s1", journalLineId: "j1", isOpen: true, recordedBy: "u", recordedAtUtc: "2026-03-02T00:00:00Z", reviewedBy: null, reviewedAtUtc: null, reviewNote: null }], total: 1 }));
    renderLw16(<FlagsPage transport={transport} />);
    expect(await screen.findByText("f1")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toContain("/api/v1/company/bank-reconciliation/flags");
    expect(screen.getByText(recwbEn["lwb1.rwb.fl.open"])).toBeInTheDocument();
    renderLw16(<FlagsPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    expect(await screen.findByTestId("bank-flags-forbidden")).toBeInTheDocument();
  });

  it("Arabic RTL and catalog parity", async () => {
    renderLw16(<FlagsPage transport={fakeTransport(() => ({ items: [], total: 0 }))} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect((await screen.findAllByText(recwbAr["lwb1.rwb.fl.title"])).length).toBeGreaterThan(0);
    expect(sameKeys(recwbAr, recwbEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

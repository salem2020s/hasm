import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { bankAr, bankEn } from "../../../messages.lwb1.bank";
import { reportsEn } from "../../../messages.lwb1.reports";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, pickEntity, renderLw16, sameKeys } from "../kit/testKit";
import { BankReconciliationReportPage } from "./BankReconciliationReportPage";

const body = { bankAccountId: "a1", sessionId: null, sessionState: null, sessionIsOpen: null, matchesIncluded: false, openFlags: [], currencies: [{ currency: "USD", unmatchedStatementNet: "50.00", unmatchedLedgerNet: "20.00", difference: "30.00", unmatchedStatementLines: 1, unmatchedLedgerLines: 1, isFullyMatched: false, statementLines: [{ id: "s1", date: "2026-03-01", amount: "50.00", reference: "STM-9" }], ledgerLines: [{ id: "l1", date: "2026-03-02", remainingAmount: "20.00", reference: "JV-3" }] }] };

const lookup = () => fakeLookup({ bankAccount: [{ id: "a1", label: "Main account" }] });

async function run() {
  await pickEntity(bankEn["lwb1.bank.bankAccountId"], "Main account");
  await userEvent.click(screen.getByRole("button", { name: "Run report" }));
}

describe("LW-M16 bank reconciliation report", () => {
  it("always states that matches are not listed, then shows the per-currency difference and both line lists", async () => {
    const transport = fakeTransportWithLookup(() => body, lookup());
    renderLw16(<BankReconciliationReportPage transport={transport} />);
    expect(screen.getByText(bankEn["lwb1.bank.matches_not_listed"])).toBeInTheDocument();
    await run();
    expect(await screen.findByText("30.00")).toBeInTheDocument();
    expect(screen.getByText("STM-9")).toBeInTheDocument();
    expect(screen.getByText("JV-3")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toBe("/api/v1/company/bank-reconciliation/accounts/a1/report");
    expect(screen.queryByRole("button", { name: /close|decide|match/i })).toBeNull();
  });

  it("renders the gated state for 501 reconciliation_not_enabled", async () => {
    renderLw16(<BankReconciliationReportPage transport={fakeTransportWithLookup(() => apiError(501, "reconciliation_not_enabled"), lookup())} />);
    await run();
    expect(await screen.findByText(reportsEn["lwb1.gated.reconciliation_not_enabled"])).toBeInTheDocument();
  });

  it("404 bank_account_not_found shows an error with retry and no data", async () => {
    renderLw16(<BankReconciliationReportPage transport={fakeTransportWithLookup(() => apiError(404, "bank_account_not_found"), lookup())} />);
    await run();
    expect(await screen.findByTestId("error-retry")).toBeInTheDocument();
    expect(screen.queryByText("STM-9")).toBeNull();
  });

  it("Arabic RTL and catalog parity", () => {
    renderLw16(<BankReconciliationReportPage transport={fakeTransport(() => body)} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getAllByText(bankAr["lwb1.bank.title"]).length).toBeGreaterThan(0);
    expect(sameKeys(bankAr, bankEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

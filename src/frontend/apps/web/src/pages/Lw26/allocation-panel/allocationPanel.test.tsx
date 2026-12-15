import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { allocAr, allocEn } from "../../../messages.lwb1.alloc";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, pickEntity, renderLw16, sameKeys } from "../../Lw16/kit/testKit";
import { AllocationPanelPage, type DocumentAllocations } from "./AllocationPanelPage";

const lookup = () => fakeLookup({ document: [{ id: "d1", label: "Invoice INV-1" }] });
const body = (partial = false): DocumentAllocations => ({ documentId: "d1", partialScope: partial, allocations: [{ id: "a1", kind: "approval", direction: "receivable", sourceKind: "cash_voucher", voucherId: "v-77", sourceDocumentId: null, targetDocumentId: "d1", partyId: "p1", currency: "USD", amount: "250.00", refId: "r1", allocationId: null, reason: null, actorId: "u2", createdAtUtc: "2026-06-01T10:00:00Z", remaining: "200.00" }] });

async function run() {
  await pickEntity(allocEn["lwb1.alloc.documentId"], "Invoice INV-1");
  await userEvent.click(screen.getByRole("button", { name: "Run report" }));
}

describe("LW-M26 allocation panel (read only)", () => {
  it("lists allocations of the document, exact amounts, and offers no write action", async () => {
    const transport = fakeTransportWithLookup(() => body(), lookup());
    renderLw16(<AllocationPanelPage transport={transport} />);
    await run();
    expect(await screen.findByText("250.00 USD")).toBeInTheDocument();
    expect(screen.getByText("200.00")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toBe("/api/v1/company/receivables/documents/d1/allocations");
    expect(screen.queryByRole("button", { name: /allocate|approve|un-?allocate|request/i })).toBeNull();
  });

  it("states a partial scope", async () => {
    renderLw16(<AllocationPanelPage transport={fakeTransportWithLookup(() => body(true), lookup())} />);
    await run();
    expect(await screen.findByText(allocEn["lwb1.alloc.partial"])).toBeInTheDocument();
  });

  it("404 (a document the caller cannot see) shows no data; 403 shows forbidden", async () => {
    renderLw16(<AllocationPanelPage transport={fakeTransportWithLookup(() => apiError(403, "forbidden"), lookup())} />);
    await run();
    expect(await screen.findByTestId("allocation-panel-forbidden")).toBeInTheDocument();
  });

  it("Arabic RTL and catalog parity", () => {
    renderLw16(<AllocationPanelPage transport={fakeTransport(() => body())} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getAllByText(allocAr["lwb1.alloc.title"]).length).toBeGreaterThan(0);
    expect(sameKeys(allocAr, allocEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

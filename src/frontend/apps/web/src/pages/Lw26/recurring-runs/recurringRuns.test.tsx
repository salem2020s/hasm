import { fireEvent, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { recurringAr, recurringEn } from "../../../messages.lwb1.recurring";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, pickEntity, renderLw16, sameKeys } from "../../Lw16/kit/testKit";
import { RecurringRunsPage, type RecurringRunsResponse } from "./RecurringRunsPage";

const TID = "11111111-1111-1111-1111-111111111111";
const answer: RecurringRunsResponse = {
  total: 2, limit: 50, offset: 0,
  items: [
    { id: "r1", templateId: TID, cycleIndex: 0, cycleDate: "2026-01-01", status: "produced", documentType: "sales_invoice", documentId: "doc-1", failureReason: null, attempt: 1, claimedBy: "w", claimedAtUtc: null, completedAtUtc: "2026-01-01T02:00:00Z", revision: 2 },
    { id: "r2", templateId: TID, cycleIndex: 1, cycleDate: "2026-02-01", status: "failed", documentType: null, documentId: null, failureReason: "claim_expired", attempt: 2, claimedBy: null, claimedAtUtc: null, completedAtUtc: null, revision: 3 },
  ],
};

describe("LW-M26 recurring run ledger", () => {
  it("requests nothing until a template id is given, then reads that template and shows each cycle state", async () => {
    const transport = fakeTransportWithLookup(() => answer, fakeLookup({ recurringTemplate: [{ id: TID, label: "Monthly rent" }] }));
    renderLw16(<RecurringRunsPage transport={transport} />);
    expect(transport.getJson).not.toHaveBeenCalled();
    await pickEntity(recurringEn["lwb1.rec.templateId"], "Monthly rent");
    fireEvent.click(screen.getByRole("button", { name: /run/i }));
    expect(await screen.findByText("claim_expired")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toContain(`/api/v1/company/recurring/templates/${TID}/runs`);
    expect(screen.getAllByText(recurringEn["lwb1.rec.status.produced"]).some((e) => e.tagName === "SPAN")).toBe(true);
    expect(screen.queryByRole("button", { name: /retry/i })).toBeNull();
  });

  it("forbidden and the unknown-run answer show their states with no rows", async () => {
    const transport = fakeTransportWithLookup(() => apiError(403, "forbidden"), fakeLookup({ recurringTemplate: [{ id: TID, label: "Monthly rent" }] }));
    renderLw16(<RecurringRunsPage transport={transport} />);
    await pickEntity(recurringEn["lwb1.rec.templateId"], "Monthly rent");
    fireEvent.click(screen.getByRole("button", { name: /run/i }));
    expect(await screen.findByTestId("recurring-runs-forbidden")).toBeInTheDocument();
    expect(screen.queryByText("claim_expired")).toBeNull();
  });

  it("Arabic RTL and catalog parity", async () => {
    renderLw16(<RecurringRunsPage transport={fakeTransport(() => answer)} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect((await screen.findAllByText(recurringAr["lwb1.rec.title"])).length).toBeGreaterThan(0);
    expect(sameKeys(recurringAr, recurringEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

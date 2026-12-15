import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { flowAr, flowEn } from "../../../messages.lwb1.flow";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, pickEntity, renderLw16, sameKeys } from "../kit/testKit";
import { DocumentFlowPage, type FlowResponse } from "./DocumentFlowPage";

const answer: FlowResponse = {
  rootId: "r1", maxDepth: 4, maxNodes: 300, truncated: true, hiddenNodes: 1,
  nodes: [
    { hidden: false, depth: 0, id: "r1", docType: "purchase_order", officialNumber: "PO-1", status: "approved", documentDate: "2026-06-01", partyId: "p1" },
    { hidden: true, depth: 1 },
  ],
  edges: [{ hidden: false, kind: "fulfils", fromId: "r1", fromLineNo: 1, toId: "d2", toLineNo: 1, quantity: "5.000" }, { hidden: true, visibleId: "r1" }],
};

describe("LW-M16 document flow", () => {
  it("puts the id in the path, sends depth, shows hidden nodes and edges without any detail and flags truncation", async () => {
    const transport = fakeTransportWithLookup(() => answer, fakeLookup({ document: [{ id: "r1", label: "Root order" }] }));
    renderLw16(<DocumentFlowPage transport={transport} />);
    await pickEntity(flowEn["lwb1.flow.id"], "Root order");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(await screen.findByText("PO-1")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toBe("/api/v1/company/commercial-documents/r1/flow?depth=4");
    expect(screen.getAllByText(flowEn["lwb1.flow.hidden"]).length).toBe(2);
    expect(screen.getByText(flowEn["lwb1.flow.truncated"])).toBeInTheDocument();
    expect(screen.getByText("5.000")).toBeInTheDocument();
  });

  it("a root the caller may not view answers 404 and shows no document", async () => {
    const transport = fakeTransportWithLookup(() => apiError(404, "commercial_document_not_found"), fakeLookup({ document: [{ id: "zzz", label: "Gone order" }] }));
    renderLw16(<DocumentFlowPage transport={transport} />);
    await pickEntity(flowEn["lwb1.flow.id"], "Gone order");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(await screen.findByTestId("error-retry")).toBeInTheDocument();
    expect(screen.queryByText("PO-1")).toBeNull();
  });

  it("does not request without the required id; Arabic RTL; catalog parity", () => {
    const transport = fakeTransport(() => answer);
    renderLw16(<DocumentFlowPage transport={transport} />, "ar");
    expect(transport.getJson).not.toHaveBeenCalled();
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getAllByText(flowAr["lwb1.flow.title"]).length).toBeGreaterThan(0);
    expect(sameKeys(flowAr, flowEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

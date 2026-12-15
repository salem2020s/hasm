import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { designsAr, designsEn } from "../../../messages.lwb1.designs";
import { apiError, fakeTransport, renderLw16, sameKeys } from "../../Lw16/kit/testKit";
import { ReportDesignsPage, type ReportDesignsResponse } from "./ReportDesignsPage";

const answer: ReportDesignsResponse = {
  designs: [
    { id: "d1", nameAr: "تقرير", nameEn: "My report", baseDefinitionId: "trial-balance", visibility: "company", disabled: false, currentVersion: 2, revision: 4, ownerUserId: "u1" },
    { id: "d2", nameAr: null, nameEn: "Old", baseDefinitionId: "daily", visibility: "private", disabled: true, currentVersion: 1, revision: 2, ownerUserId: "u1" },
  ],
};

describe("LW-M26 report designs list", () => {
  it("reads the list on open with no query and shows state and visibility, never a body", async () => {
    const transport = fakeTransport(() => answer);
    renderLw16(<ReportDesignsPage transport={transport} />);
    expect(await screen.findByText("My report")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toBe("/api/v1/company/report-designer/designs");
    expect(screen.getByText(designsEn["lwb1.dsg.enabled"])).toBeInTheDocument();
    expect(screen.getByText(designsEn["lwb1.dsg.disabled"])).toBeInTheDocument();
    expect(screen.getByText(designsEn["lwb1.dsg.visibility.private"])).toBeInTheDocument();
  });

  it("the 501 not-enabled answer shows the gated state and 403 the forbidden state", async () => {
    renderLw16(<ReportDesignsPage transport={fakeTransport(() => apiError(501, "report_designer_not_enabled"))} />);
    expect(await screen.findByTestId("report-designs-gated")).toBeInTheDocument();
  });

  it("forbidden shows no rows", async () => {
    renderLw16(<ReportDesignsPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    expect(await screen.findByTestId("report-designs-forbidden")).toBeInTheDocument();
    expect(screen.queryByText("My report")).toBeNull();
  });

  it("Arabic RTL and catalog parity", async () => {
    renderLw16(<ReportDesignsPage transport={fakeTransport(() => answer)} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect((await screen.findAllByText(designsAr["lwb1.dsg.title"])).length).toBeGreaterThan(0);
    expect(sameKeys(designsAr, designsEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

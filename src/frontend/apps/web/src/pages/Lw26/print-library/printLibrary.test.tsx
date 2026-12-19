import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { printlibAr, printlibEn } from "../../../messages.lwb1.printlib";
import { apiError, fakeTransport, renderLw16, sameKeys } from "../../Lw16/kit/testKit";
import { PrintLibraryPage, type PrintTemplatesResponse } from "./PrintLibraryPage";

const answer: PrintTemplatesResponse = {
  items: [
    { id: "t1", code: "INV-A4", documentType: "commercial_document", paper: "a4", nameAr: "فاتورة", nameEn: "Invoice", isActive: true, revision: 3, latestVersion: 2 },
    { id: "t2", code: "OLD", documentType: "cash_voucher", paper: "thermal", nameAr: null, nameEn: "Old voucher", isActive: false, revision: 5, latestVersion: null },
  ],
};

describe("LW-M26 print template library", () => {
  it("reads the list on open, shows state, paper and versions, and never shows a template body", async () => {
    const transport = fakeTransport(() => answer);
    renderLw16(<PrintLibraryPage transport={transport} />);
    expect(await screen.findByText("INV-A4")).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toBe("/api/v1/company/print/templates");
    expect(screen.getByText(printlibEn["lwb1.plib.active"])).toBeInTheDocument();
    expect(screen.getByText(printlibEn["lwb1.plib.retired"])).toBeInTheDocument();
    expect(screen.getAllByText(printlibEn["lwb1.plib.type.commercial_document"]).some((e) => e.tagName === "TD")).toBe(true);   // the filter option has the same text
    expect(screen.getByText(printlibEn["lwb1.plib.paper.thermal"])).toBeInTheDocument();
    expect(screen.queryByText(/"nodes"/)).toBeNull();
  });

  it("a caller holding none of the four permissions gets the forbidden state and no rows", async () => {
    const transport = fakeTransport(() => apiError(403, "forbidden"));
    renderLw16(<PrintLibraryPage transport={transport} />);
    expect(await screen.findByTestId("print-library-forbidden")).toBeInTheDocument();
    expect(screen.queryByText("INV-A4")).toBeNull();
  });

  it("Arabic RTL and catalog parity", async () => {
    const transport = fakeTransport(() => answer);
    renderLw16(<PrintLibraryPage transport={transport} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect((await screen.findAllByText(printlibAr["lwb1.plib.title"])).length).toBeGreaterThan(0);
    expect(sameKeys(printlibAr, printlibEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

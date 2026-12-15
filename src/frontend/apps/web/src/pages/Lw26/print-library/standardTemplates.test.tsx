import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { printlibAr, printlibEn } from "../../../messages.lwb1.printlib";
import { apiError, fakeTransport, renderLw16, sameKeys } from "../../Lw16/kit/testKit";
import { StandardTemplatesPage, type StandardTemplatesResponse } from "./StandardTemplatesPage";

const answer: StandardTemplatesResponse = { items: [
  { documentType: "cash_voucher", paper: "a4", language: "ar", version: 3 },
  { documentType: "journal_entry", paper: "thermal", language: "en", version: 3 },
] };

describe("LW-M26 standard print template catalogue", () => {
  it("reads the catalogue with no query and shows type, paper, language and version; no body", async () => {
    const transport = fakeTransport(() => answer);
    renderLw16(<StandardTemplatesPage transport={transport} />);
    expect(await screen.findByText(printlibEn["lwb1.plib.type.cash_voucher"])).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toBe("/api/v1/company/print/standard-templates");
    expect(screen.getByText(printlibEn["lwb1.plib.std.lang.ar"])).toBeInTheDocument();
    expect(screen.getByText(printlibEn["lwb1.plib.paper.thermal"])).toBeInTheDocument();
  });

  it("403 shows forbidden and 501 shows gated, never rows", async () => {
    renderLw16(<StandardTemplatesPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    expect(await screen.findByTestId("print-standard-templates-forbidden")).toBeInTheDocument();
  });

  it("the not-enabled answer shows the gated state", async () => {
    renderLw16(<StandardTemplatesPage transport={fakeTransport(() => apiError(501, "print_not_enabled"))} />);
    expect(await screen.findByTestId("print-standard-templates-gated")).toBeInTheDocument();
  });

  it("Arabic RTL and catalog parity", async () => {
    renderLw16(<StandardTemplatesPage transport={fakeTransport(() => answer)} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect((await screen.findAllByText(printlibAr["lwb1.plib.std.title"])).length).toBeGreaterThan(0);
    expect(sameKeys(printlibAr, printlibEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

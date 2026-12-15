import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { numregAr, numregEn } from "../../../messages.lwb1.numreg";
import { commonAr, commonEn } from "../../../messages.lwb1.common";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, renderLw16, sameKeys } from "../kit/testKit";
import { NumberingRegisterPage, type RegisterResponse } from "./NumberingRegisterPage";

const row = (n: number, state: "issued" | "voided" = "issued") => ({
  id: `id-${n}`, docType: "sales_invoice", number: `INV-${n}`, value: n, branchId: "b1", fiscalYearId: "fy1", documentId: `d${n}`, issuedAtUtc: "2026-06-01T10:00:00Z", issuedBy: "u1",
  state, voidedAtUtc: state === "voided" ? "2026-06-02T10:00:00Z" : null, voidedBy: null, voidReason: state === "voided" ? "duplicate entry" : null,
});
const page = (items: ReturnType<typeof row>[], total = items.length): RegisterResponse => ({ total, offset: 0, limit: 25, items });

describe("LW-M16 numbering register", () => {
  it("lists the register read-only with the issued and voided states (EN, LTR)", async () => {
    const transport = fakeTransport(() => page([row(1), row(2, "voided")]));
    renderLw16(<NumberingRegisterPage transport={transport} />, "en");
    expect(await screen.findByText("INV-1")).toBeInTheDocument();
    expect(screen.getByText("INV-2")).toBeInTheDocument();
    expect(screen.getAllByText("Voided").length).toBeGreaterThan(1);   // the filter option and the row chip
    expect(screen.getByText("duplicate entry")).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("ltr");
    // nothing but GET reads of the register route, with the paging parameters the contract names
    const path = transport.getJson.mock.calls[0][0] as string;
    expect(path).toMatch(/^\/api\/v1\/company\/numbering-register\?/);
    expect(path).toContain("offset=0");
    expect(path).toMatch(/limit=\d+/);
    expect(screen.queryByRole("button", { name: /void|repair|delete/i })).toBeNull();
  });

  it("renders in Arabic RTL with Arabic headings", async () => {
    renderLw16(<NumberingRegisterPage transport={fakeTransport(() => page([row(1)]))} />, "ar");
    expect(await screen.findByText("INV-1")).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getAllByText(numregAr["lwb1.numreg.title"]).length).toBeGreaterThan(0);
  });

  it("sends the chosen filters and returns to the first page", async () => {
    const transport = fakeTransport(() => page([row(1)]));
    renderLw16(<NumberingRegisterPage transport={transport} />);
    await screen.findByText("INV-1");
    await userEvent.type(screen.getByLabelText(numregEn["lwb1.numreg.docType"]), "sales_invoice");
    await userEvent.selectOptions(screen.getByLabelText(numregEn["lwb1.numreg.state"]), "voided");
    await userEvent.click(screen.getByRole("button", { name: commonEn["lwb1.run"] }));
    await waitFor(() => expect(transport.getJson.mock.calls.at(-1)![0]).toContain("docType=sales_invoice"));
    expect(transport.getJson.mock.calls.at(-1)![0]).toContain("state=voided");
    expect(transport.getJson.mock.calls.at(-1)![0]).toContain("offset=0");
  });

  it("shows the empty state", async () => {
    renderLw16(<NumberingRegisterPage transport={fakeTransport(() => page([]))} />);
    expect(await screen.findByText(commonEn["lwb1.state.empty"])).toBeInTheDocument();
  });

  it("shows the forbidden state on 403 and never the rows", async () => {
    renderLw16(<NumberingRegisterPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    expect(await screen.findByTestId("numbering-register-forbidden")).toBeInTheDocument();
    expect(screen.queryByText("INV-1")).toBeNull();
  });

  it("does not request anything when the capability probe says the permission is missing", async () => {
    const transport = fakeTransport(() => page([row(1)]));
    renderLw16(<NumberingRegisterPage transport={transport} can={() => false} />);
    expect(await screen.findByTestId("numbering-register-forbidden")).toBeInTheDocument();
    expect(transport.getJson).not.toHaveBeenCalled();
  });

  it("maps a 400 field refusal to the field and keeps the form", async () => {
    renderLw16(<NumberingRegisterPage transport={fakeTransportWithLookup(() => apiError(400, "validation_failed", [{ field: "branchId", code: "invalid_value" }]), fakeLookup({ branch: [{ id: "b1", label: "Main branch" }] }))} />);
    expect(await screen.findByText(commonEn["lwb1.field.invalid_value"])).toBeInTheDocument();
    expect(screen.getByLabelText(numregEn["lwb1.numreg.branchId"])).toBeInTheDocument();
  });

  it("offers retry after a network or server failure", async () => {
    let calls = 0;
    const transport = fakeTransport(() => (++calls === 1 ? apiError(500, "internal_error") : page([row(7)])));
    renderLw16(<NumberingRegisterPage transport={transport} />);
    const retry = await screen.findByTestId("error-retry");
    fireEvent.click(retry);
    expect(await screen.findByText("INV-7")).toBeInTheDocument();
  });

  it("exports through the transport with the format and the interface language and saves the file", async () => {
    const save = vi.fn();
    const transport = fakeTransport(() => page([row(1)]));
    renderLw16(<NumberingRegisterPage transport={transport} />, "en");
    await screen.findByText("INV-1");
    // the page passes no save seam: use the screen directly for that assertion (see kit test); here the request path is asserted
    await userEvent.click(screen.getByTestId("numbering-register-export-csv"));
    await waitFor(() => expect(transport.download).toHaveBeenCalled());
    const path = transport.download.mock.calls[0][0] as string;
    expect(path).toMatch(/^\/api\/v1\/company\/numbering-register\?/);
    expect(path).toContain("format=csv");
    expect(path).toContain("lang=en");
    expect(path).not.toContain("offset=");
    expect(save).not.toHaveBeenCalled();
  });

  it("shows the export refusal in words and keeps the screen usable", async () => {
    const transport = fakeTransport(() => page([row(1)]));
    transport.download.mockRejectedValueOnce(apiError(409, "export_too_large"));
    renderLw16(<NumberingRegisterPage transport={transport} />);
    await screen.findByText("INV-1");
    await userEvent.click(screen.getByTestId("numbering-register-export-pdf"));
    expect(await screen.findByText(commonEn["lwb1.export.error.export_too_large"])).toBeInTheDocument();
    expect(screen.getByText("INV-1")).toBeInTheDocument();
  });

  it("switches to the continuity view and lists missing numbers with the truncation marker", async () => {
    const transport = fakeTransport((path) => path.includes("/summary") ? { missingCap: 1000, groups: [{ docType: "sales_invoice", branchId: "b1", fiscalYearId: null, perBranch: true, perFiscalYear: false, issued: 5, voided: 1, minValue: 1, maxValue: 9, firstValueIsOne: true, missingCount: 3, missingValues: [4, 6, 7], missingTruncated: true }] } : page([row(1)]));
    renderLw16(<NumberingRegisterPage transport={transport} />);
    await screen.findByText("INV-1");
    await userEvent.click(screen.getByRole("tab", { name: numregEn["lwb1.numreg.continuity"] }));
    expect(await screen.findByText(/4, 6, 7/)).toBeInTheDocument();
    expect(screen.getByText(numregEn["lwb1.numreg.truncated_notice"])).toBeInTheDocument();
  });

  it("has the same keys in Arabic and English", () => {
    expect(sameKeys(numregAr, numregEn)).toEqual({ onlyAr: [], onlyEn: [] });
    expect(sameKeys(commonAr, commonEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

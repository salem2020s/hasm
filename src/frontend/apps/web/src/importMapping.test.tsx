import type { ImportBatch, ImportStatus } from "@hasm/api-client";
import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { duplicateColumns, sampleCells, unmappedRequired } from "./importMapping";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** R5-B7: mapping aids (requirement text, reading rule, opt-in sample, duplicate and missing warnings). Presentation only: the saved mapping payload is unchanged. */
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const L = (loc: "ar" | "en", k: string) => catalog[loc][k]!;
const ALL = [...ALL_PERMISSIONS, "company.imports.view", "company.imports.upload", "company.accounts.view", "company.accounts.create"];
const adapters = { adapters: [{ code: "chart-of-accounts", version: 1, nameAr: "دليل الحسابات", nameEn: "Chart of accounts", canUpload: true }], limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 200, formats: ["xlsx", "csv"], encodings: ["utf-8"] } };
const batch = (status: ImportStatus): ImportBatch => ({
  id: "b1", adapter: "chart-of-accounts", adapterVersion: 1, status, fileName: "accounts.csv", fileKind: "csv", fileSize: 120, fileSha256: "abcdef0123456789abcdef", keyId: "k1",
  options: { headers: ["Code", "Name"], headerRow: 1, encoding: "utf-8", delimiter: ",", sheet: 0 }, sheets: [], rowCount: 2, rowsHash: "r", planHash: null, revision: 3, createdBy: "u1",
  createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", submittedBy: null, submittedAtUtc: null, expiresAtUtc: "2026-02-01T00:00:00Z", terminalAtUtc: null,
  originalAvailable: true, rowsAvailable: true, purgeAfterUtc: null, mapping: null, plan: null, result: null,
}) as ImportBatch;
const row = (n: number, cells: (string | null)[]) => ({ rowNo: n, cells, status: 1, normalized: null, issues: [], resolution: null, operation: null, explanation: null, allowedResolutions: null });
const fields = [
  { key: "code", nameAr: "الرمز", nameEn: "Code", type: "code", required: true, maxLength: 20, isKey: true },
  { key: "name", nameAr: "الاسم", nameEn: "Name", type: "text", required: true, maxLength: 60, isKey: false },
  { key: "opening", nameAr: "الرصيد", nameEn: "Opening", type: "decimal", required: false, maxLength: 20, isKey: false },
];
const OPTS = { decimalSeparators: [".", ","], thousandsSeparators: ["", ","], dateFormats: ["yyyy-MM-dd"] };
const suggested = { fields: { code: { column: 0, default: null }, name: { column: 1, default: null } }, options: { decimalSeparator: ".", thousandsSeparator: ",", dateFormat: "yyyy-MM-dd" } };

function render(over: Record<string, unknown> = {}, locale?: "en") {
  if (locale) localStorage.setItem("hasm.locale", locale);
  const current = batch("staged");
  const client = signedIn({
    importAdapters: vi.fn().mockResolvedValue(adapters), listImports: vi.fn().mockResolvedValue({ imports: [current] }), getImport: vi.fn().mockResolvedValue(current),
    importEvents: vi.fn().mockResolvedValue({ events: [] }), importDecisions: vi.fn().mockResolvedValue({ decisions: [] }),
    getImportSettings: vi.fn().mockResolvedValue({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: true } }),
    importRows: vi.fn().mockResolvedValue({ headers: ["Code", "Name"], total: 3, offset: 0, rows: [row(2, ["1010", "=HYPERLINK(\"http://x\")"]), row(3, ["", "<b>Bank</b>"]), row(4, ["2020", "x".repeat(60)])] }),
    importFields: vi.fn().mockResolvedValue({ fields, options: OPTS }), suggestImportMapping: vi.fn().mockResolvedValue({ mapping: suggested }),
    listImportTemplates: vi.fn().mockResolvedValue({ templates: [] }), setImportMapping: vi.fn().mockResolvedValue(batch("mapped")),
    ...over,
  }, ALL);
  renderApp(client);
  return client;
}
const open = async () => { await go("#/company/imports"); await userEvent.click(await screen.findByRole("button", { name: L(localStorage.getItem("hasm.locale") === "en" ? "en" : "ar", "imp.open") })); await screen.findByTestId("imp-mapping"); };

describe("mapping helpers", () => {
  const f = fields as never;
  it("finds columns shared by two fields, and required fields with neither column nor default", () => {
    expect([...duplicateColumns({ code: "0", name: "0", opening: "1" }, f)]).toEqual([["0", ["code", "name"]]]);
    expect(duplicateColumns({ code: "0", name: "1" }, f).size).toBe(0);
    expect(unmappedRequired({ code: "0", name: "" }, { name: "  " }, f)).toEqual(["name"]);
    expect(unmappedRequired({ code: "0", name: "" }, { name: "X" }, f)).toEqual([]);
  });
  it("samples non-empty cells, truncated, and none for no column", () => {
    const rows = [{ cells: ["a", null] }, { cells: ["", "y"] }, { cells: ["z".repeat(50), "w"] }];
    expect(sampleCells(rows, "0")).toEqual(["a", `${"z".repeat(40)}…`]);
    expect(sampleCells(rows, "")).toEqual([]);
  });
});

describe("mapping aids (R5-B7)", () => {
  it("shows requirement and reading rule per field (AR) and keeps the sample off by default", async () => {
    const client = render();
    await open();
    expect(screen.getByTestId("imp-map-opening")).toHaveTextContent(L("ar", "imp.mapx.optional"));
    expect(screen.getByTestId("imp-map-opening")).toHaveTextContent("عدد عشري، الفاصل \u2068.\u2069");
    expect(screen.getByTestId("imp-map-code")).toHaveTextContent(L("ar", "imp.mapx.required"));
    const region = screen.getByRole("region", { name: L("ar", "imp.mapx.region") });     // the scrolling table is keyboard reachable and named
    expect(region).toHaveAttribute("tabindex", "0");
    expect(region).toContainElement(screen.getByTestId("imp-mapping"));
    expect(client.importRows).not.toHaveBeenCalled();                                  // no sample rows fetched until asked
    expect(screen.queryByTestId("imp-sample-code")).toBeNull();
  });

  it("opt-in sample shows cell text only (no markup, no formula), truncated, and saves nothing", async () => {
    const client = render({}, "en");
    await open();
    await userEvent.click(screen.getByTestId("imp-sample-toggle"));
    expect(await screen.findByTestId("imp-sample-code")).toHaveTextContent("1010, 2020");
    expect(screen.getByTestId("imp-sample-name")).toHaveTextContent("=HYPERLINK(\"http://x\")");
    expect(screen.getByTestId("imp-sample-name")).toHaveTextContent(`${"x".repeat(40)}…`);
    expect(document.querySelector("b")).toBeNull();
    expect(screen.getByTestId("imp-sample-opening")).toHaveTextContent(L("en", "imp.mapx.sample_none"));
    expect(client.importRows).toHaveBeenCalledWith("b1", { offset: 0, limit: 3 });
    expect(client.setImportMapping).not.toHaveBeenCalled();
    await userEvent.click(screen.getByTestId("imp-sample-toggle"));
    expect(screen.queryByTestId("imp-sample-code")).toBeNull();
  });

  it("a failed sample load is announced and mapping continues (EN)", async () => {
    render({ importRows: vi.fn().mockRejectedValue(new Error("boom")) }, "en");
    await open();
    await userEvent.click(screen.getByTestId("imp-sample-toggle"));
    expect(await screen.findByTestId("imp-sample-failed")).toHaveTextContent(L("en", "imp.mapx.sample_failed"));
    expect(screen.getByTestId("imp-map-save")).toBeEnabled();
  });

  it("flags a column used by two fields and required fields left unmapped; the save payload is unchanged (AR)", async () => {
    const client = render();
    await open();
    expect(screen.queryByTestId("imp-map-dup-summary")).toBeNull();
    await userEvent.selectOptions(screen.getByLabelText(`الاسم — ${L("ar", "imp.map_column")}`), "0");   // name now also reads column 0
    expect(screen.getByTestId("imp-map-dup-summary")).toBeInTheDocument();
    expect(screen.getByTestId("imp-dup-code")).toHaveTextContent("الاسم");
    const codeSel = screen.getByLabelText(`الرمز — ${L("ar", "imp.map_column")}`);
    expect(codeSel).toHaveAttribute("aria-invalid", "true");
    expect(codeSel.getAttribute("aria-describedby")).toContain("imp-dup-code");        // the warning text is tied to the control
    expect(codeSel.getAttribute("aria-describedby")).toContain("imp-req-code");        // and so is the requirement and reading rule
    expect(document.getElementById("imp-req-code")).toHaveTextContent(L("ar", "imp.mapx.required"));
    expect(codeSel.parentElement).toHaveClass("field-invalid");                         // shared invalid-field highlight, not colour alone (the text above says why)
    expect(screen.getByTestId("imp-map-dup-summary")).toHaveClass("banner-warning");   // shared warning banner
    await userEvent.selectOptions(screen.getByLabelText(`الاسم — ${L("ar", "imp.map_column")}`), "");
    expect(screen.queryByTestId("imp-map-dup-summary")).toBeNull();
    expect(screen.getByTestId("imp-map-missing")).toHaveTextContent("الاسم");
    expect(screen.getByTestId("imp-map-missing")).toHaveClass("banner-warning");
    await userEvent.click(screen.getByTestId("imp-map-save"));                                          // warnings never block or alter the save
    await waitFor(() => expect(client.setImportMapping).toHaveBeenCalledWith("b1", { fields: { code: { column: 0, default: null } }, options: suggested.options }, 3));
  });

  it("saves the mapping draft with its revision and closes to the same batch list", async () => {
    const client = render();
    await open();
    await userEvent.selectOptions(screen.getByTestId("imp-map-name").querySelector("select")!, "");
    await userEvent.click(screen.getByRole("button", { name: L("ar", "imp.stage.save_close") }));
    await waitFor(() => expect(client.setImportMapping).toHaveBeenCalledWith(
      "b1", { fields: { code: { column: 0, default: null } }, options: suggested.options }, 3,
    ));
    await waitFor(() => expect(screen.queryByTestId("imp-wizard")).toBeNull());
    expect(screen.getByTestId("imp-row-b1")).toBeInTheDocument();
  });

  it("both locales carry every new key", () => {
    const keys = Object.keys(catalog.en).filter((k) => k.startsWith("imp.mapx."));
    expect(keys.length).toBeGreaterThan(15);
    for (const k of keys) expect(catalog.ar[k], k).toBeTruthy();
  });
});

describe("mapping option sizing (RM-7c-4)", () => {
  it("keeps separator controls compact and date formats readable", async () => {
    render();
    await open();
    for (const [id, size] of Object.entries({ "imp-decimal": "s", "imp-thousands": "s", "imp-date": "m" })) {
      expect(document.getElementById(id)?.closest(".field"), id).toHaveAttribute("data-field-size", size);
    }
  });
});

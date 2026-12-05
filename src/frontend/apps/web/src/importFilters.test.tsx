import type { ImportBatch, ImportStatus } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { renderApp, signedIn } from "./test-utils";

/** R5-B3: adapter and status filters over the existing import list (same endpoint, server-side filtering and authorization; no new backend). */
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const PERMS = ["company.imports.view", "company.imports.upload"];
const adapters = {
  adapters: [
    { code: "chart-of-accounts", version: 1, nameAr: "دليل الحسابات", nameEn: "Chart of accounts", canUpload: true },
    { code: "parties", version: 1, nameAr: "الأطراف", nameEn: "Parties", canUpload: true },
  ],
  limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] },
};
const batch = (id: string, adapter: string, status: ImportStatus = "validated"): ImportBatch => ({
  id, adapter, adapterVersion: 1, status, fileName: `${id}.csv`, fileKind: "csv", fileSize: 1, fileSha256: "ab", keyId: "k", options: { headers: [], headerRow: 1, encoding: "utf-8", delimiter: ",", sheet: 0 },
  sheets: [], rowCount: 2, rowsHash: "r", planHash: null, revision: 1, createdBy: "u1", createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", submittedBy: null,
  submittedAtUtc: null, expiresAtUtc: "2026-02-01T00:00:00Z", terminalAtUtc: null, originalAvailable: true, rowsAvailable: true, purgeAfterUtc: null, mapping: null, plan: null, result: null,
} as ImportBatch);

function run(listImports: ReturnType<typeof vi.fn>, locale?: "en") {
  if (locale) localStorage.setItem("hasm.locale", locale);
  const client = signedIn({
    importAdapters: vi.fn().mockResolvedValue(adapters), listImports,
    getImportSettings: vi.fn().mockResolvedValue({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: true } }),
  }, PERMS);
  renderApp(client);
  return client;
}

describe("import list filters (R5-B3)", () => {
  it("the adapter filter asks the server for that adapter (AR), keeps the status filter, and clears both", async () => {
    const listImports = vi.fn().mockImplementation(async (q: { adapter?: string }) => ({ imports: q.adapter === "parties" ? [batch("p-1", "parties")] : [batch("c-1", "chart-of-accounts"), batch("p-1", "parties")] }));
    run(listImports);
    await go("#/company/imports");
    expect(await screen.findByTestId("imp-row-c-1")).toBeInTheDocument();
    expect(listImports).toHaveBeenLastCalledWith({ status: undefined, adapter: undefined, limit: 101 });
    await userEvent.selectOptions(screen.getByLabelText(catalog.ar["imp.col.adapter"]!), "parties");
    await waitFor(() => expect(screen.queryByTestId("imp-row-c-1")).toBeNull());
    expect(screen.getByTestId("imp-row-p-1")).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText(catalog.ar["imp.filter_status"]!), "validated");
    await waitFor(() => expect(listImports).toHaveBeenLastCalledWith({ status: "validated", adapter: "parties", limit: 101 }));
    await userEvent.click(screen.getByTestId("imp-filter-clear"));
    await waitFor(() => expect(listImports).toHaveBeenLastCalledWith({ status: undefined, adapter: undefined, limit: 101 }));
    expect(await screen.findByTestId("imp-row-c-1")).toBeInTheDocument();
    expect(screen.queryByTestId("imp-filter-clear")).toBeNull();
    expect(document.activeElement).toBe(screen.getByLabelText(catalog.ar["imp.filter_status"]!));   // the cleared button is gone: focus must not fall to the page body
  });

  it("English labels, and an empty filtered result says nothing matches instead of 'no imports' (EN)", async () => {
    const listImports = vi.fn().mockImplementation(async (q: { adapter?: string }) => ({ imports: q.adapter ? [] : [batch("c-1", "chart-of-accounts")] }));
    run(listImports, "en");
    await go("#/company/imports");
    await screen.findByTestId("imp-row-c-1");
    await userEvent.selectOptions(screen.getByLabelText("Kind"), "parties");
    expect(await screen.findByTestId("imp-none")).toHaveAttribute("role", "status");
    expect(screen.getByTestId("imp-none")).toHaveTextContent("No imports match the filters.");
    expect(within(screen.getByLabelText("Kind")).getByRole("option", { name: "Parties" })).toBeInTheDocument();
  });

  it("the unfiltered empty list keeps the original message and offers no clear button", async () => {
    run(vi.fn().mockResolvedValue({ imports: [] }));
    await go("#/company/imports");
    expect(await screen.findByTestId("imp-none")).toHaveTextContent(catalog.ar["imp.none"]!);
    expect(screen.queryByTestId("imp-filter-clear")).toBeNull();
  });

  it("a slow answer for an earlier filter never replaces the list of the current one", async () => {
    let releaseOld!: (v: unknown) => void;
    const listImports = vi.fn().mockImplementation((q: { adapter?: string }) => q.adapter === "parties"
      ? new Promise((r) => { releaseOld = r; })
      : Promise.resolve({ imports: [batch("c-1", "chart-of-accounts")] }));
    run(listImports);
    await go("#/company/imports");
    await screen.findByTestId("imp-row-c-1");
    await userEvent.selectOptions(screen.getByLabelText(catalog.ar["imp.col.adapter"]!), "parties");   // pending
    await userEvent.selectOptions(screen.getByLabelText(catalog.ar["imp.col.adapter"]!), "");           // back to all
    await waitFor(() => expect(listImports).toHaveBeenCalledTimes(3));
    releaseOld({ imports: [batch("p-old", "parties")] });
    await new Promise((r) => setTimeout(r, 20));
    expect(screen.queryByTestId("imp-row-p-old")).toBeNull();
    expect(screen.getByTestId("imp-row-c-1")).toBeInTheDocument();
  });

  it("tells the user when more than the page size exists, shows exactly 100, and says nothing at exactly 100", async () => {
    const many = (n: number) => Array.from({ length: n }, (_, i) => batch(`b-${i}`, "parties"));
    run(vi.fn().mockResolvedValue({ imports: many(101) }));
    await go("#/company/imports");
    expect(await screen.findByTestId("imp-limit-note")).toBeInTheDocument();
    expect(screen.getByTestId("imp-list").querySelectorAll("tbody tr")).toHaveLength(100);
  });

  it("no note when exactly 100 rows exist (nothing is hidden)", async () => {
    const listImports = vi.fn().mockResolvedValue({ imports: Array.from({ length: 100 }, (_, i) => batch(`b-${i}`, "parties")) });
    run(listImports);
    await go("#/company/imports");
    await screen.findByTestId("imp-row-b-0");
    expect(screen.queryByTestId("imp-limit-note")).toBeNull();
    expect(listImports).toHaveBeenLastCalledWith({ status: undefined, adapter: undefined, limit: 101 });
  });

  it("both locales carry every new key", () => {
    for (const k of ["imp.all_adapters", "imp.filter_clear", "imp.none_filtered", "imp.list_limit"]) {
      expect(catalog.ar[k]?.trim()).toBeTruthy();
      expect(catalog.en[k]?.trim()).toBeTruthy();
    }
  });
});

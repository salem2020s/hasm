import type { StatementMappingResponse, StatementMappingVersionInfo } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";
import { createLocalPreferenceStore, type PreferenceStore } from "@hasm/ui";
import { aligned, hideOptional, storedHidden } from "./viewTestKit";
import { chooseAccountItem } from "./accountMenu";

/** QA-22 / QA-23: classification screen usability (search, filters, tree, direct vs inherited, counts, sticky regions) and the version history table. Shared by Web and Tauri. */
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
let prefs: PreferenceStore;
beforeEach(() => { prefs = createLocalPreferenceStore(); });
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const v = (over: Partial<StatementMappingVersionInfo>): StatementMappingVersionInfo =>
  ({ id: "m3", versionNo: 3, createdAtUtc: "2026-02-01T10:00:00Z", createdBy: "11111111-2222-3333-4444-555555555555", source: "manual", note: null, entryCount: 12, contentHash: "h", ...over });
const current = v({});
const older = v({ id: "m2", versionNo: 2, source: "template", note: "first", entryCount: 7, createdAtUtc: "2026-01-05T08:30:00Z" });
const sections: StatementMappingResponse["sections"] = [
  { key: "current_assets", statement: "balance_sheet", types: ["asset"] }, { key: "non_current_assets", statement: "balance_sheet", types: ["asset"] },
  { key: "operating_revenue", statement: "profit_and_loss", types: ["revenue"] },
];
const acc = (id: string, code: string, type: string, over: Partial<StatementMappingResponse["accounts"][number]> = {}): StatementMappingResponse["accounts"][number] =>
  ({ id, code, nameAr: `ح ${code}`, nameEn: `Account ${code}`, parentId: null, type, nature: "debit", isGroup: false, templateKey: null, effectiveSection: null, ...over });
// 1 (root group asset, unclassified: legitimate) > 11 (group, direct current_assets) > 1101, 1102 (inherited) ; 1201 (direct non_current) under 1 ; 4 (root revenue group unclassified) > 4101 (postable unclassified)
const data = (): StatementMappingResponse => ({
  version: current, sections, entries: [{ accountId: "g11", section: "current_assets" }, { accountId: "c1201", section: "non_current_assets" }],
  accounts: [
    acc("g1", "1", "asset", { isGroup: true }), acc("g11", "11", "asset", { isGroup: true, parentId: "g1" }), acc("c1101", "1101", "asset", { parentId: "g11" }), acc("c1102", "1102", "asset", { parentId: "g11" }),
    acc("c1201", "1201", "asset", { parentId: "g1" }), acc("g4", "4", "revenue", { isGroup: true }), acc("c4101", "4101", "revenue", { parentId: "g4" }),
  ],
});
const perms = [...ALL_PERMISSIONS, "company.accounts.view", "company.statementmapping.view", "company.statementmapping.configure"];
const renderMap = (extra: Record<string, unknown> = {}, permissions = perms) => {
  const client = signedIn({
    getStatementMapping: vi.fn().mockResolvedValue(data()), listStatementMappingVersions: vi.fn().mockResolvedValue({ versions: [current, older] }),
    getStatementMappingSuggestion: vi.fn().mockResolvedValue({ entries: [{ accountId: "c4101", section: "operating_revenue" }] }),
    saveStatementMapping: vi.fn().mockResolvedValue({ version: { ...current, versionNo: 4 }, entries: [] }), ...extra,
  }, permissions);
  renderApp(client, prefs);
  return client;
};
const open = async () => { await go("#/accounting/statement-mapping"); await screen.findByTestId("sm-table"); };

describe("classification screen: counts, direct vs inherited, groups", () => {
  it("counts directly classified, inherited and unclassified POSTABLE accounts and labels every row's origin", async () => {
    renderMap();
    await open();
    expect(screen.getByTestId("sm-count-direct")).toHaveTextContent("2");           // 11 and 1201 have their own entry
    expect(screen.getByTestId("sm-count-inherited")).toHaveTextContent("2");        // 1101, 1102
    expect(screen.getByTestId("sm-count-unclassified")).toHaveTextContent("1");     // 4101 only
    expect(screen.getByTestId("sm-origin-11")).toHaveTextContent(A("sm.origin.direct"));
    expect(screen.getByTestId("sm-origin-1101")).toHaveTextContent(A("sm.origin.inherited"));
    expect(screen.getByTestId("sm-origin-4101")).toHaveTextContent(A("sm.origin.unclassified"));
    expect(screen.getByTestId("sm-row-1101")).toHaveAttribute("data-origin", "inherited");
  });

  it("does NOT present root groups that legitimately have no section as errors", async () => {
    renderMap();
    await open();
    for (const code of ["1", "4"]) {
      const row = screen.getByTestId(`sm-row-${code}`);
      expect(row).toHaveAttribute("data-origin", "group_none");
      expect(row).not.toHaveClass("row-warning");
      expect(within(row).queryByText(A("sm.unclassified"), { selector: "strong" })).not.toBeInTheDocument();
    }
    expect(screen.getByTestId("sm-row-4101")).toHaveClass("row-warning");
    expect(screen.getByTestId("sm-unclassified")).toHaveTextContent("1");           // the banner counts postable accounts only
  });

  it("updates the counts live and a direct choice on a child turns it from inherited to direct", async () => {
    renderMap();
    await open();
    await userEvent.selectOptions(screen.getByLabelText(`1101 — ${A("sm.section")}`), "non_current_assets");
    expect(screen.getByTestId("sm-count-direct")).toHaveTextContent("3");
    expect(screen.getByTestId("sm-count-inherited")).toHaveTextContent("1");
    await userEvent.selectOptions(screen.getByLabelText(`4101 — ${A("sm.section")}`), "operating_revenue");
    expect(screen.getByTestId("sm-count-unclassified")).toHaveTextContent("0");
    expect(screen.queryByTestId("sm-unclassified")).not.toBeInTheDocument();
  });
});

describe("classification screen: search, filter, hierarchy", () => {
  it("searches by code and by name (Arabic and English), keeping the ancestors of a match", async () => {
    renderMap();
    await open();
    await userEvent.type(screen.getByLabelText(A("sm.search")), "1102");
    expect(screen.getByTestId("sm-row-1102")).toBeInTheDocument();
    expect(screen.getByTestId("sm-row-11")).toBeInTheDocument();
    expect(screen.getByTestId("sm-row-1")).toBeInTheDocument();
    expect(screen.queryByTestId("sm-row-1101")).not.toBeInTheDocument();
    expect(screen.queryByTestId("sm-row-4101")).not.toBeInTheDocument();
    await userEvent.clear(screen.getByLabelText(A("sm.search")));
    await userEvent.type(screen.getByLabelText(A("sm.search")), "Account 4101");
    expect(screen.getByTestId("sm-row-4101")).toBeInTheDocument();
    expect(screen.queryByTestId("sm-row-1102")).not.toBeInTheDocument();
    await userEvent.clear(screen.getByLabelText(A("sm.search")));
    await userEvent.type(screen.getByLabelText(A("sm.search")), "zzz");
    expect(screen.getByText(A("sm.none_filtered"))).toBeInTheDocument();
  });

  it("filters to the unclassified POSTABLE accounts (groups appear only as their context)", async () => {
    renderMap();
    await open();
    await userEvent.click(screen.getByTestId("sm-only-unclassified"));
    expect(screen.getByTestId("sm-row-4101")).toBeInTheDocument();
    expect(screen.getByTestId("sm-row-4")).toBeInTheDocument();
    expect(screen.queryByTestId("sm-row-1101")).not.toBeInTheDocument();
    expect(screen.queryByTestId("sm-row-1201")).not.toBeInTheDocument();
  });

  it("collapses and expands a group with accessible controls and with the keyboard", async () => {
    renderMap();
    await open();
    const toggle = screen.getByRole("button", { name: `${A("sm.collapse")} 11` });
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    toggle.focus();
    await userEvent.keyboard("{Enter}");
    expect(screen.queryByTestId("sm-row-1101")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: `${A("sm.expand")} 11` })).toHaveAttribute("aria-expanded", "false");
    await userEvent.keyboard(" ");
    expect(screen.getByTestId("sm-row-1101")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: A("sm.collapse_all") }));
    expect(screen.queryByTestId("sm-row-11")).not.toBeInTheDocument();
    expect(screen.getByTestId("sm-row-1")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: A("sm.expand_all") }));
    expect(screen.getByTestId("sm-row-1102")).toBeInTheDocument();
  });

  it("keeps the header and the Save action in sticky regions and the scroll region keyboard reachable", async () => {
    renderMap();
    await open();
    const bar = screen.getByTestId("sm-sticky-bar");
    expect(bar).toHaveClass("sticky-bar");
    expect(within(bar).getByTestId("sm-save")).toBeInTheDocument();
    expect(within(bar).getByTestId("sm-counts")).toBeInTheDocument();
    const region = screen.getByTestId("sm-table").closest(".sticky-head") as HTMLElement;
    expect(region).toHaveClass("sticky-head");
    expect(region).toHaveAttribute("tabindex", "0");
    expect(within(region).getAllByRole("columnheader").length).toBe(6);
  });

  it("renders in English left-to-right with the same structure", async () => {
    renderMap();
    await open();
    await userEvent.click(screen.getByRole("button", { name: /English/ }));
    expect(await screen.findByLabelText(E("sm.search"))).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("ltr");
    expect(screen.getByTestId("sm-origin-1101")).toHaveTextContent(E("sm.origin.inherited"));
    expect(screen.getByRole("button", { name: `${E("sm.collapse")} 11` })).toHaveAttribute("aria-expanded", "true");
  });
});

describe("classification versions (QA-23)", () => {
  it("lists versions as a structured table with date-time, user, source, entry count, note, current indicator and view action", async () => {
    renderMap();
    await open();
    const table = screen.getByTestId("sm-versions");
    expect(within(table).getAllByRole("columnheader").map((h) => h.textContent)).toEqual([A("sm.h.version"), A("sm.h.created"), A("sm.h.user"), A("sm.h.source"), A("sm.h.entries"), A("sm.h.note"), A("sm.h.actions")]);
    const r3 = screen.getByTestId("sm-version-3");
    expect(within(r3).getByTestId("sm-current-badge")).toBeInTheDocument();
    expect(r3).toHaveTextContent(A("sm.source.manual"));
    expect(r3).toHaveTextContent("12");
    expect(r3).toHaveTextContent(/2026-02-01 \d\d:\d\d/);
    const r2 = screen.getByTestId("sm-version-2");
    expect(within(r2).queryByTestId("sm-current-badge")).not.toBeInTheDocument();
    expect(r2).toHaveTextContent(A("sm.source.template"));
    expect(r2).toHaveTextContent("first");
    expect(within(r2).getByRole("button", { name: A("sm.view") })).toBeInTheDocument();
  });

  const sourceOf = (client: { saveStatementMapping: unknown }, n: number) => (client.saveStatementMapping as { mock: { calls: unknown[][] } }).mock.calls[n]![3];

  it("saves the pure, unedited template proposal as 'template'", async () => {
    const client = renderMap({ getStatementMapping: vi.fn().mockResolvedValue({ ...data(), entries: [] }) });
    await open();
    await userEvent.click(screen.getByTestId("sm-template"));
    await userEvent.click(screen.getByTestId("sm-save"));
    await waitFor(() => expect(client.saveStatementMapping).toHaveBeenCalledTimes(1));
    expect(sourceOf(client, 0)).toBe("template");
  });

  it("saves as 'manual' when an existing manual entry lies outside the suggestion", async () => {
    const client = renderMap();   // the current version already has manual entries for 11 and 1201; the suggestion only covers 4101
    await open();
    await userEvent.click(screen.getByTestId("sm-template"));
    await userEvent.click(screen.getByTestId("sm-save"));
    await waitFor(() => expect(client.saveStatementMapping).toHaveBeenCalledTimes(1));
    expect(sourceOf(client, 0)).toBe("manual");
  });

  it("saves as 'manual' after an edit made before loading, and after an edit following the load (even if reverted)", async () => {
    const client = renderMap({ getStatementMapping: vi.fn().mockResolvedValue({ ...data(), entries: [] }) });
    await open();
    await userEvent.selectOptions(screen.getByLabelText(`1101 — ${A("sm.section")}`), "non_current_assets");
    await userEvent.click(screen.getByTestId("sm-template"));
    await userEvent.click(screen.getByTestId("sm-save"));
    await waitFor(() => expect(client.saveStatementMapping).toHaveBeenCalledTimes(1));
    expect(sourceOf(client, 0)).toBe("manual");
    await userEvent.click(await screen.findByTestId("sm-template"));
    await userEvent.selectOptions(screen.getByLabelText(`1101 — ${A("sm.section")}`), "current_assets");
    await userEvent.selectOptions(screen.getByLabelText(`1101 — ${A("sm.section")}`), "");
    await userEvent.click(screen.getByTestId("sm-save"));
    await waitFor(() => expect(client.saveStatementMapping).toHaveBeenCalledTimes(2));
    expect(sourceOf(client, 1)).toBe("template");   // reverted to exactly the suggestion: the rule is content equality
  });
});

describe("view preferences: filters and columns (W1-S4, D-295)", () => {
  it("hides only optional columns (type, origin); code, name, the editable section and the effective section stay; stored then cleared at sign-out", async () => {
    renderMap();
    await open();
    await hideOptional("sm-columns", ["code", "name", "section", "effective"], ["type", "origin"]);
    const table = screen.getByTestId("sm-table");
    for (const k of ["sm.type", "sm.origin"]) expect(within(table).queryByText(catalog.ar[k]!)).not.toBeInTheDocument();
    expect(within(table).getByText(catalog.ar["sm.section"]!)).toBeInTheDocument();
    expect(within(table).getByText(catalog.ar["sm.effective"]!)).toBeInTheDocument();   // the effective section stays visible so an inherited account never hides its real section
    expect(within(screen.getByTestId("sm-row-1101")).getAllByRole("combobox")).toHaveLength(1);   // the section select remains editable
    expect(screen.getByTestId("sm-count-unclassified")).toHaveTextContent("1");                   // counts and banners are unaffected
    aligned(table);
    expect(storedHidden(prefs, "classification")).toEqual(["type", "origin"]);
    await chooseAccountItem("nav-logout");
    await waitFor(() => expect(Object.keys(localStorage).filter((k) => k.startsWith("hasm.pref.v1.view."))).toEqual([]));
  });

  it("collapsed filters keep fields mounted and the unclassified filter still applies", async () => {
    renderMap();
    await open();
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    fireEvent.click(screen.getByTestId("sm-only-unclassified"));
    await waitFor(() => expect(screen.queryByTestId("sm-row-1101")).not.toBeInTheDocument());
    expect(screen.getByTestId("sm-row-4101")).toBeInTheDocument();
    expect(screen.getByTestId("report-filters-summary")).toBeInTheDocument();
  });
});

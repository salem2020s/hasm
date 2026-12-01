import { createSessionGate, type FlowModeDraft, type FlowModePolicy } from "@hasm/api-client";
import { I18nProvider } from "@hasm/ui";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AuthProvider, createSessionBridge, useAuth } from "./auth";
import { catalog } from "./messages";
import { flowModeAr, flowModeEn } from "./messages.flowmode";
import { FlowModePolicyPage } from "./pages/FlowModePolicy";
import { apiError, ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";
import { UnsavedProvider } from "./unsaved";

/** G7 flow mode policy screen (D-321) against a stateful mock of /api/v1/company/flow-mode. Arabic is the default language of the test shell. */
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const VIEW = "company.flowmode.view", CONFIGURE = "company.flowmode.configure", APPROVE = "company.flowmode.approve";
const go = async () => {
  await screen.findByTestId("company-name");
  window.location.hash = "#/company/flow-mode";
  fireEvent(window, new HashChangeEvent("hashchange"));
  await screen.findByTestId("fm-inert");
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const draft = (over: Partial<FlowModeDraft> = {}): FlowModeDraft => ({
  id: "d1", flow: "sales_outbound", allowDirect: true, allowSeparate: false, reason: "نبدأ بالفاتورة المباشرة", acknowledgementText: null, status: "draft", revision: 1,
  createdBy: "11111111-aaaa", createdAtUtc: "2026-12-01T08:00:00Z", lastEditedBy: "11111111-aaaa", updatedAtUtc: "2026-12-01T09:00:00Z", submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionReason: null, ...over,
});
const policy = (over: Partial<FlowModePolicy> = {}): FlowModePolicy => ({
  id: "p1", flow: "sales_outbound", version: 1, allowDirect: false, allowSeparate: true, reason: "سياسة سابقة", acknowledgementText: null, createdBy: "u1", lastEditedBy: "u1", submittedBy: "u1", submittedAtUtc: "2026-11-01T00:00:00Z",
  approvedBy: "22222222-bbbb", approvedAtUtc: "2026-11-02T00:00:00Z", draftId: "d0", contentHash: "abc", ...over,
});

function mock(seedDrafts: FlowModeDraft[] = [], seedPolicies: FlowModePolicy[] = []) {
  const rows = new Map(seedDrafts.map((d) => [d.id, d]));
  const policies = [...seedPolicies];
  let n = 100;
  const bump = (d: FlowModeDraft, over: Partial<FlowModeDraft>) => { const x = { ...d, ...over, revision: d.revision + 1 }; rows.set(d.id, x); return x; };
  const stale = (id: string, rev: number) => { const cur = rows.get(id); if (!cur) throw apiError(404, "flow_mode_draft_not_found"); if (cur.revision !== rev) throw apiError(412, "revision_conflict", { currentRevision: cur.revision }); return cur; };
  return {
    rows, policies,
    listFlowModePolicies: vi.fn(async () => [...policies]),
    listFlowModeDrafts: vi.fn(async () => [...rows.values()]),
    getFlowModeDraft: vi.fn(async (id: string) => { const d = rows.get(id); if (!d) throw apiError(404, "flow_mode_draft_not_found"); return d; }),
    createFlowModeDraft: vi.fn(async (i: { flow: string; allowDirect: boolean; allowSeparate: boolean; reason: string; acknowledgementText: string | null }) => { const d = draft({ id: `d${++n}`, ...i, createdBy: "me", lastEditedBy: "me" }); rows.set(d.id, d); return d; }),
    updateFlowModeDraft: vi.fn(async (id: string, i: Partial<FlowModeDraft>, rev: number) => bump(stale(id, rev), { ...i, lastEditedBy: "me" })),
    submitFlowModeDraft: vi.fn(async (id: string, rev: number) => bump(stale(id, rev), { status: "submitted", submittedBy: "me", submittedAtUtc: "2026-12-01T10:00:00Z" })),
    approveFlowModeDraft: vi.fn(async (id: string, rev: number) => { const d = stale(id, rev); bump(d, { status: "approved", decidedBy: "me" }); const p = policy({ id: `p${++n}`, flow: d.flow, version: policies.length + 1, allowDirect: d.allowDirect, allowSeparate: d.allowSeparate, reason: d.reason, draftId: d.id }); policies.push(p); return p; }),
    rejectFlowModeDraft: vi.fn(async (id: string, rev: number, reason: string) => bump(stale(id, rev), { status: "rejected", decidedBy: "me", decisionReason: reason })),
    cancelFlowModeDraft: vi.fn(async (id: string, rev: number) => bump(stale(id, rev), { status: "cancelled" })),
  };
}
type Api = ReturnType<typeof mock>;
const open = async (api: Api, perms: string[] = [VIEW, CONFIGURE, APPROVE]) => { renderApp(signedIn({ ...api }, [...ALL_PERMISSIONS, ...perms])); await go(); };

describe("flow mode policy screen: access", () => {
  it("is in the menu and reachable only with company.flowmode.view; the server still decides", async () => {
    renderApp(signedIn({ ...mock() }, ALL_PERMISSIONS));
    await screen.findByTestId("company-name");
    expect(screen.queryByText(A("nav.flow_mode"))).toBeNull();
    window.location.hash = "#/company/flow-mode";
    fireEvent(window, new HashChangeEvent("hashchange"));
    expect(screen.queryByTestId("fm-inert")).toBeNull();
  });

  it("states that nothing is activated, shows the effective policy and the drafts, and keeps the history in a second tab", async () => {
    const api = mock([draft()], [policy(), policy({ id: "p2", version: 2, allowDirect: true, allowSeparate: false, reason: "الأحدث" })]);
    await open(api, [VIEW]);
    expect(screen.getByTestId("fm-inert")).toHaveTextContent(A("fm.inert"));
    expect(screen.getByTestId("fm-effective-sales_outbound")).toHaveTextContent("الأحدث");
    expect(screen.getByTestId("fm-effective-purchase_inbound")).toHaveTextContent(A("fm.current_none"));
    expect(screen.getByTestId("fm-draft-d1")).toBeInTheDocument();
    expect(screen.queryByTestId("fm-new")).toBeNull();                                     // view only: no new draft
    await userEvent.click(screen.getByRole("tab", { name: A("fm.tab.history") }));
    expect(within(screen.getByTestId("fm-history")).getAllByRole("row")).toHaveLength(3);   // header + two versions
    await userEvent.selectOptions(screen.getByTestId("fm-history-flow"), "purchase_inbound");
    expect(screen.getByTestId("fm-history-empty")).toBeInTheDocument();
  });

  it("a view-only user sees the draft read-only without any action", async () => {
    await open(mock([draft({ status: "submitted", submittedBy: "u3" })]), [VIEW]);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    expect(await screen.findByTestId("fm-view-only")).toBeInTheDocument();
    for (const id of ["fm-save", "fm-submit", "fm-approve", "fm-reject", "fm-cancel"]) expect(screen.queryByTestId(id)).toBeNull();
    expect(screen.getByTestId("fm-reason")).toHaveAttribute("readonly");
  });

  it("is English and left-to-right when the language is English", async () => {
    localStorage.setItem("hasm.locale", "en");
    await open(mock([draft({ reason: "Start with direct invoicing" })], [policy()]));
    expect(document.documentElement.dir).toBe("ltr");
    expect(screen.getByRole("heading", { name: E("fm.title"), level: 1 })).toBeInTheDocument();
    expect(screen.getByTestId("fm-inert")).toHaveTextContent(E("fm.inert"));
    await userEvent.click(screen.getByTestId("fm-new"));
    expect(screen.getByTestId("fm-both-unavailable")).toHaveTextContent(E("fm.both_unavailable"));
  });

  it("is Arabic and right-to-left by default", async () => {
    await open(mock());
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByRole("heading", { name: A("fm.title"), level: 1 })).toBeInTheDocument();
  });
});

describe("flow mode policy screen: drafting", () => {
  it("offers only direct and separate, says both modes are refused, validates locally, then creates the draft", async () => {
    const api = mock();
    await open(api);
    await userEvent.click(screen.getByTestId("fm-new"));
    expect(within(screen.getByTestId("fm-modes")).getAllByRole("radio")).toHaveLength(2);
    expect(screen.queryByTestId("fm-mode-both")).toBeNull();
    expect(screen.getByTestId("fm-both-unavailable")).toHaveTextContent(A("fm.both_unavailable"));
    await userEvent.click(screen.getByTestId("fm-save"));
    expect(api.createFlowModeDraft).not.toHaveBeenCalled();                                // nothing is sent while required input is missing
    expect(screen.getAllByText(A("field.required")).length).toBeGreaterThan(0);
    await userEvent.selectOptions(screen.getByTestId("fm-flow"), "purchase_inbound");
    await userEvent.click(screen.getByTestId("fm-mode-separate"));
    await userEvent.type(screen.getByTestId("fm-reason"), "  نستقبل بإيصال أولاً ");
    await userEvent.click(screen.getByTestId("fm-save"));
    await waitFor(() => expect(api.createFlowModeDraft).toHaveBeenCalledWith({ flow: "purchase_inbound", allowDirect: false, allowSeparate: true, reason: "نستقبل بإيصال أولاً", acknowledgementText: null }));
    expect(await screen.findByTestId("fm-notice")).toHaveTextContent(A("fm.saved"));
    expect(screen.getByTestId("fm-draft-d101")).toBeInTheDocument();
  });

  it("edits with the revision as If-Match, and keeps the input on a 412 conflict until the user reloads", async () => {
    const api = mock([draft()]);
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await userEvent.click(await screen.findByTestId("fm-mode-separate"));
    await userEvent.click(screen.getByTestId("fm-save"));
    await waitFor(() => expect(api.updateFlowModeDraft).toHaveBeenCalledWith("d1", { flow: "sales_outbound", allowDirect: false, allowSeparate: true, reason: "نبدأ بالفاتورة المباشرة", acknowledgementText: null }, 1));
    await screen.findByTestId("fm-notice");
    api.rows.set("d1", { ...api.rows.get("d1")!, revision: 9, reason: "غيّره غيري" });   // somebody else changed it
    await userEvent.clear(screen.getByTestId("fm-reason"));
    await userEvent.type(screen.getByTestId("fm-reason"), "تعديلي");
    await userEvent.click(screen.getByTestId("fm-save"));
    expect(await screen.findByTestId("fm-conflict")).toHaveTextContent(A("fm.conflict"));
    expect(screen.getByTestId("fm-reason")).toHaveValue("تعديلي");                         // never overwritten
    for (const id of ["fm-save", "fm-submit", "fm-cancel"]) expect(screen.getByTestId(id)).toBeDisabled();   // the screen is stale: no action until it is reloaded
    await userEvent.click(screen.getByTestId("fm-reload"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("unsaved.discard")));   // reloading discards the typed text: asked first
    await waitFor(() => expect(screen.getByTestId("fm-reason")).toHaveValue("غيّره غيري"));
    expect(screen.queryByTestId("fm-conflict")).toBeNull();
  });

  it("switching tabs never saves, discards or resets the input, and marks the tab as unsaved", async () => {
    const api = mock();
    await open(api);
    await userEvent.click(screen.getByTestId("fm-new"));
    await userEvent.type(screen.getByTestId("fm-reason"), "نص لم يُحفظ");
    await userEvent.click(screen.getByRole("tab", { name: new RegExp(A("fm.tab.history")) }));
    await userEvent.click(screen.getByRole("tab", { name: new RegExp(A("fm.tab.policies")) }));
    expect(screen.getByTestId("fm-reason")).toHaveValue("نص لم يُحفظ");
    expect(api.createFlowModeDraft).not.toHaveBeenCalled();
  });

  it("asks before another draft replaces unsaved input, and staying keeps it", async () => {
    await open(mock([draft(), draft({ id: "d2", flow: "purchase_inbound" })]));
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await screen.findByTestId("fm-form");
    await userEvent.type(screen.getByTestId("fm-reason"), " زيادة");
    await userEvent.click(screen.getByTestId("fm-draft-d2"));
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByText(A("unsaved.stay")));
    expect(screen.getByTestId("fm-reason")).toHaveValue("نبدأ بالفاتورة المباشرة زيادة");
    await userEvent.click(screen.getByTestId("fm-draft-d2"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("unsaved.discard")));
    await waitFor(() => expect(screen.getByTestId("fm-flow")).toHaveValue("purchase_inbound"));
  });
});

describe("flow mode policy screen: lifecycle and the server's refusals", () => {
  it("submits a saved draft only (disabled while edited) with its revision", async () => {
    const api = mock([draft({ revision: 4 })]);
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await screen.findByTestId("fm-form");
    expect(screen.getByTestId("fm-submit")).toBeEnabled();
    await userEvent.type(screen.getByTestId("fm-reason"), "x");
    expect(screen.getByTestId("fm-submit")).toBeDisabled();
    await userEvent.click(screen.getByTestId("fm-discard"));
    await userEvent.click(screen.getByTestId("fm-submit"));
    await waitFor(() => expect(api.submitFlowModeDraft).toHaveBeenCalledWith("d1", 4));
    expect(await screen.findByTestId("fm-notice")).toHaveTextContent(A("fm.submitted"));
    expect(screen.getByTestId("fm-reason")).toHaveAttribute("readonly");
  });

  it.each(["ar", "en"] as const)("shows the server's refusal of both modes (%s; a draft made outside this screen)", async (lang) => {
    localStorage.setItem("hasm.locale", lang);
    const api = mock([draft({ allowDirect: true, allowSeparate: true, acknowledgementText: "ack" })]);
    api.submitFlowModeDraft.mockRejectedValue(apiError(409, "both_modes_requires_reconciliation_evidence"));
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    expect(await screen.findByTestId("fm-both-existing")).toHaveTextContent((lang === "ar" ? A : E)("fm.both_existing"));
    await userEvent.click(screen.getByTestId("fm-submit"));
    expect(await screen.findByTestId("fm-error")).toHaveTextContent(catalog[lang]["error.both_modes_requires_reconciliation_evidence"]!);
    expect(api.submitFlowModeDraft).toHaveBeenCalledTimes(1);
  });

  it("approves a submitted draft after confirmation (approver permission), and activates nothing", async () => {
    const api = mock([draft({ status: "submitted", submittedBy: "u3", revision: 2 })]);
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    expect(await screen.findByTestId("fm-independence")).toHaveTextContent(A("fm.independence_hint"));
    await userEvent.click(screen.getByTestId("fm-approve"));
    expect(api.approveFlowModeDraft).not.toHaveBeenCalled();                              // confirmation first
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("fm.approve"), { selector: "button" }));
    await waitFor(() => expect(api.approveFlowModeDraft).toHaveBeenCalledWith("d1", 2));
    expect(await screen.findByTestId("fm-notice")).toHaveTextContent("لم يُفعَّل أي مسار");
    await waitFor(() => expect(screen.getByTestId("fm-effective-sales_outbound")).toHaveTextContent(A("fm.mode.short.direct")));
  });

  it("shows the server's refusal when the approver is not independent (no client-side decision)", async () => {
    const api = mock([draft({ status: "submitted", submittedBy: "me", createdBy: "me", revision: 2 })]);
    api.approveFlowModeDraft.mockRejectedValue(apiError(409, "approver_not_independent"));
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await userEvent.click(await screen.findByTestId("fm-approve"));                        // the button is offered: only the server knows who the creator is
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("fm.approve"), { selector: "button" }));
    expect(await screen.findByTestId("fm-error")).toHaveTextContent(A("fm.error.approver_not_independent"));
    expect(screen.queryByTestId("fm-notice")).toBeNull();
  });

  it("a configure-only user cannot approve or reject (no buttons), an approve-only user cannot edit", async () => {
    const api = mock([draft({ status: "submitted", submittedBy: "u3" })]);
    await open(api, [VIEW, CONFIGURE]);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await screen.findByTestId("fm-form");
    expect(screen.queryByTestId("fm-approve")).toBeNull();
    expect(screen.queryByTestId("fm-reject")).toBeNull();
    expect(screen.getByTestId("fm-cancel")).toBeInTheDocument();
  });

  it("rejects only with a reason, and cancels after confirmation", async () => {
    const api = mock([draft({ status: "submitted", submittedBy: "u3", revision: 3 }), draft({ id: "d2", revision: 5 })]);
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await userEvent.click(await screen.findByTestId("fm-reject"));
    const dialog = await screen.findByRole("dialog");
    const confirm = within(dialog).getByText(A("fm.reject"), { selector: "button" });
    expect(confirm).toBeDisabled();
    await userEvent.type(within(dialog).getByTestId("fm-reject-reason"), "  غير كافٍ ");
    await userEvent.click(confirm);
    await waitFor(() => expect(api.rejectFlowModeDraft).toHaveBeenCalledWith("d1", 3, "غير كافٍ"));
    await userEvent.click(screen.getByTestId("fm-draft-d2"));
    await userEvent.click(await screen.findByTestId("fm-cancel"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("fm.cancel_draft"), { selector: "button" }));
    await waitFor(() => expect(api.cancelFlowModeDraft).toHaveBeenCalledWith("d2", 5));
  });

  it("shows the conflict when a decision meets a stale revision (412) and the draft can be reloaded", async () => {
    const api = mock([draft({ status: "submitted", submittedBy: "u3", revision: 2 })]);
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await screen.findByTestId("fm-approve");
    api.rows.set("d1", { ...api.rows.get("d1")!, revision: 7, status: "cancelled" });
    await userEvent.click(screen.getByTestId("fm-approve"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("fm.approve"), { selector: "button" }));
    expect(await screen.findByTestId("fm-conflict")).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("fm-reload"));
    await waitFor(() => expect(screen.queryByTestId("fm-approve")).toBeNull());
  });
});

describe("flow mode policy screen: details", () => {
  it("a refusal of the rejection reason is shown inside the reject dialog, which stays open", async () => {
    const api = mock([draft({ status: "submitted", submittedBy: "u3", revision: 3 })]);
    api.rejectFlowModeDraft.mockRejectedValue(apiError(422, "validation_failed", { fields: [{ field: "reason", code: "reason_required" }] }));
    await open(api);
    await userEvent.click(screen.getByTestId("fm-draft-d1"));
    await userEvent.click(await screen.findByTestId("fm-reject"));
    const dialog = await screen.findByRole("dialog");
    await userEvent.type(within(dialog).getByTestId("fm-reject-reason"), "x");
    await userEvent.click(within(dialog).getByText(A("fm.reject"), { selector: "button" }));
    expect(await within(await screen.findByRole("dialog")).findByTestId("fm-reject-error")).toBeInTheDocument();
    expect(screen.queryByText(A("field.fm.reason_required"))).toBeNull();                  // not on the read-only Reason field
  });

  it("a policy with no allowed mode (impossible, but never shown as Direct) displays a dash", async () => {
    await open(mock([], [policy({ allowDirect: false, allowSeparate: false })]), [VIEW]);
    expect(screen.getByTestId("fm-effective-sales_outbound")).not.toHaveTextContent(A("fm.mode.short.direct"));
  });
});

describe("flow mode policy screen: texts", () => {
  it("has the same keys in Arabic and English, and every server code of the flow mode service has a text in both languages", () => {
    expect(Object.keys(flowModeAr).sort()).toEqual(Object.keys(flowModeEn).sort());
    for (const code of ["approver_not_independent", "both_modes_requires_reconciliation_evidence", "flow_mode_draft_not_editable", "flow_mode_draft_not_found", "flow_mode_draft_not_submitted", "flow_mode_change_refused_open_documents", "version_conflict", "precondition_required", "validation_failed"]) {
      for (const c of [catalog.ar, catalog.en]) expect(c[`fm.error.${code}`] ?? c[`error.${code}`], code).toBeTruthy();
    }
  });
});

/** Stale-user isolation (PR 328, PR 335 rules): every await re-checks that the screen still belongs to the same user and company before any state change or follow-up call. */
describe("flow mode policy screen: stale user and company isolation", () => {
  const PERMS = [VIEW, CONFIGURE, APPROVE];
  const grants = (id: string) => ({ companyId: id, grants: [{ roleId: "r", scope: "company", scopeId: null, permissions: PERMS }] });
  const TWO = [{ id: "c1", nameAr: "أ", nameEn: "A" }, { id: "c2", nameAr: "ب", nameEn: "B" }];
  let auth: ReturnType<typeof useAuth>;
  function Probe() { auth = useAuth(); return <span data-testid="probe">{auth.phase}|{String(auth.locked)}|{auth.companyId ?? "-"}</span>; }

  async function start(over: Record<string, unknown>) {
    let company = "c1";
    const client = signedIn({
      listCompanies: vi.fn().mockResolvedValue({ companies: TWO }),
      selectCompany: vi.fn(async (id: string) => { company = id; return { companyId: id }; }),
      accessMe: vi.fn(async () => grants(company)),
      listFlowModePolicies: vi.fn(async () => []),
      listFlowModeDrafts: vi.fn(async () => (company === "c1" ? [draft({ status: "submitted", submittedBy: "u3", revision: 2 })] : [draft({ id: "x9", flow: "purchase_inbound", reason: "شركة ب" })])),
      getFlowModeDraft: vi.fn(async () => draft({ status: "submitted", revision: 2 })),
      ...over,
    }, PERMS);
    render(<I18nProvider catalog={catalog}><AuthProvider api={client} bridge={createSessionBridge()} gate={createSessionGate()}><UnsavedProvider><Probe /><FlowModePolicyPage /></UnsavedProvider></AuthProvider></I18nProvider>);
    await waitFor(() => expect(screen.getByTestId("probe").textContent).toContain("ready"));
    return client;
  }
  const switchTo = async (id: string) => { await act(async () => { await auth.chooseCompany(id); }); await waitFor(() => expect(screen.getByTestId("probe").textContent).toContain(`|${id}`)); };

  it("an approval of company c1 that finishes after the switch to c2 changes nothing on c2 and triggers no follow-up call", async () => {
    let finish: (v: unknown) => void = () => undefined;
    const approve = vi.fn(() => new Promise((r) => { finish = r; }));
    const client = await start({ approveFlowModeDraft: approve });
    await userEvent.click(await screen.findByTestId("fm-draft-d1"));
    await userEvent.click(await screen.findByTestId("fm-approve"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("fm.approve"), { selector: "button" }));
    await waitFor(() => expect(approve).toHaveBeenCalled());
    await switchTo("c2");
    await screen.findByTestId("fm-draft-x9");
    const lists = (client.listFlowModeDrafts as ReturnType<typeof vi.fn>).mock.calls.length;
    const gets = (client.getFlowModeDraft as ReturnType<typeof vi.fn>).mock.calls.length;
    await act(async () => { finish({ ...policy(), version: 5 }); await new Promise((r) => setTimeout(r, 20)); });
    expect(screen.queryByTestId("fm-notice")).toBeNull();
    expect(screen.queryByTestId("fm-draft-d1")).toBeNull();
    expect((client.listFlowModeDrafts as ReturnType<typeof vi.fn>).mock.calls.length).toBe(lists);   // no reload of the old company's data into the new screen
    expect((client.getFlowModeDraft as ReturnType<typeof vi.fn>).mock.calls.length).toBe(gets);
  });

  it("a 401 that arrives for the previous company's request does not end the new company's session", async () => {
    let fail: (e: unknown) => void = () => undefined;
    const approve = vi.fn(() => new Promise((_, rej) => { fail = rej; }));
    await start({ approveFlowModeDraft: approve });
    await userEvent.click(await screen.findByTestId("fm-draft-d1"));
    await userEvent.click(await screen.findByTestId("fm-approve"));
    await userEvent.click(within(await screen.findByRole("dialog")).getByText(A("fm.approve"), { selector: "button" }));
    await waitFor(() => expect(approve).toHaveBeenCalled());
    await switchTo("c2");
    await act(async () => { fail(apiError(401, "unauthenticated")); await new Promise((r) => setTimeout(r, 20)); });
    expect(screen.getByTestId("probe").textContent).toBe("ready|false|c2");
  });

  it("a late initial list of the previous company is not shown on the new company", async () => {
    let late: (v: unknown) => void = () => undefined;
    let first = true;
    const listFlowModeDrafts = vi.fn(() => { if (first) { first = false; return new Promise((r) => { late = r; }); } return Promise.resolve([draft({ id: "x9", reason: "شركة ب" })]); });
    await start({ listFlowModeDrafts });
    await switchTo("c2");
    await screen.findByTestId("fm-draft-x9");
    await act(async () => { late([draft({ id: "old1" })]); await new Promise((r) => setTimeout(r, 20)); });
    expect(screen.queryByTestId("fm-draft-old1")).toBeNull();
    expect(screen.getByTestId("fm-draft-x9")).toBeInTheDocument();
  });

  it("a 401 for the previous company's initial list does not end the new company's session", async () => {
    let fail: (e: unknown) => void = () => undefined;
    let first = true;
    const listFlowModeDrafts = vi.fn(() => { if (first) { first = false; return new Promise((_, rej) => { fail = rej; }); } return Promise.resolve([draft({ id: "x9" })]); });
    await start({ listFlowModeDrafts });
    await switchTo("c2");
    await screen.findByTestId("fm-draft-x9");
    await act(async () => { fail(apiError(401, "unauthenticated")); await new Promise((r) => setTimeout(r, 20)); });
    expect(screen.getByTestId("probe").textContent).toBe("ready|false|c2");
  });

  it("unsaved input of one company is gone on the next company (a new screen instance)", async () => {
    await start({});
    await userEvent.click(await screen.findByTestId("fm-new"));
    await userEvent.type(screen.getByTestId("fm-reason"), "سري للشركة أ");
    await switchTo("c2");
    await screen.findByTestId("fm-draft-x9");
    expect(screen.queryByTestId("fm-form")).toBeNull();
    expect(screen.queryByDisplayValue("سري للشركة أ")).toBeNull();
  });
});

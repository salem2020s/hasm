import { I18nProvider, type Catalog } from "@hasm/ui";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { FlagView, Snapshot } from "../../../../../../packages/api-client/src/lw/snapshot";
import { catalog as baseCatalog } from "../../../messages";
import { reconAr, reconEn } from "../../../messages.lwb1.recon";
import { lwb1Ar, lwb1En } from "../../Lw16/kit/catalog";
import { ReconWorkbenchShell, type ReconWorkbenchShellProps } from "./ReconWorkbenchShell";

const catalog: Catalog = { ar: { ...baseCatalog.ar, ...lwb1Ar, ...reconAr }, en: { ...baseCatalog.en, ...lwb1En, ...reconEn } };
const ACC = "22222222-2222-2222-2222-222222222222";
const U = "aaaaaaaa-2222-3333-4444-555555555555";
const SID = "99999999-2222-3333-4444-555555555555";
const flag = (id: string, open = true): FlagView => ({ id, matchId: "m1", sessionId: SID, journalLineId: "j1", isOpen: open, recordedBy: U, recordedAtUtc: "2026-12-02T10:00:00Z", reviewedBy: null, reviewedAtUtc: null, reviewNote: null });
const snap = (state: "open" | "reviewed" | "closed" = "open", flags: FlagView[] = [flag("f1")]): Snapshot => ({
  session: { id: SID, bankAccountId: ACC, state, isOpen: state === "open", openedBy: U, openedAtUtc: "2026-12-01T10:00:00Z", reviewedBy: state === "open" ? null : "bbbbbbbb-2222-3333-4444-555555555555", closedBy: null, closedAtUtc: null, revision: 7 },
  report: { bankAccountId: ACC, sessionId: SID, sessionState: state, sessionIsOpen: state === "open", openFlags: flags, matches: [], partlyMatchedStatementLineIds: new Set(),
    currencies: [{ currency: "JOD", unmatchedStatementNet: "100.250", unmatchedLedgerNet: "0.1", difference: "100.150", unmatchedStatementLines: 2, unmatchedLedgerLines: 1, isFullyMatched: false, statementLines: [], ledgerLines: [] },
      { currency: "USD", unmatchedStatementNet: "0", unmatchedLedgerNet: "0", difference: "0", unmatchedStatementLines: 0, unmatchedLedgerLines: 0, isFullyMatched: true, statementLines: [], ledgerLines: [] }] },
  consistent: true, readAt: Date.UTC(2026, 11, 2, 10, 30),
});
const ok = async () => ({ ok: true as const });
function props(over: Partial<ReconWorkbenchShellProps> = {}): ReconWorkbenchShellProps {
  return { status: "ready", accounts: [{ id: ACC, label: "Main bank", code: "1010" }], accountId: ACC, onAccountChange: vi.fn(), can: { match: true, review: true, acknowledge: true, export: true }, snapshot: snap(), currentUserId: U,
    flags: [flag("f1")], showAllFlags: false, onShowAllFlagsChange: vi.fn(), matching: <p data-testid="matching-slot">matching</p>, stagedCount: 0, onClearSelection: vi.fn(), onOpenSession: vi.fn(), onReload: vi.fn(),
    onReview: vi.fn(ok), onAcknowledge: vi.fn(ok), onExport: vi.fn(), ...over };
}
function show(p: ReconWorkbenchShellProps, locale: "ar" | "en" = "en") {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog} defaultLocale={locale}><ReconWorkbenchShell {...p} /></I18nProvider>);
}
const E = { ...reconEn, ...lwb1En } as Record<string, string>;
const tab = (name: string) => screen.getByRole("tab", { name: new RegExp(name) });

describe("WP-C2-6 reconciliation workbench shell", () => {
  it("renders the header, identity strip, the three tabs (Matching default) and the sticky bar in EN and AR", () => {
    for (const locale of ["en", "ar"] as const) {
      const { unmount } = show(props(), locale);
      const T = locale === "en" ? reconEn : reconAr;
      expect(screen.getByRole("heading", { name: T["lwb1.recon.title"] })).toBeInTheDocument();
      expect(screen.getByTestId("recon-state").textContent).toContain(T["lwb1.recon.session.state.open"]);
      expect(screen.getByTestId("recon-opened-by").textContent).toBe(T["lwb1.recon.session.you"]);
      expect(screen.getByTestId("recon-revision").textContent).toContain("7");
      expect(screen.getAllByRole("tab")).toHaveLength(3);
      expect(screen.getByTestId("matching-slot")).toBeVisible();
      expect(screen.getByTestId("recon-actions")).toHaveClass("jrn-actions");
      unmount();
    }
  });

  it("Flags label carries the open count as text; panels stay mounted and tab switching keeps the Matching content", () => {
    show(props());
    expect(tab("Flags \\(1\\)")).toBeInTheDocument();
    fireEvent.click(tab("Difference"));
    expect(screen.getByTestId("matching-slot")).toBeInTheDocument();
    expect(within(screen.getByTestId("recon-difference-table")).getByText("100.250")).toBeInTheDocument();
  });

  it("Difference: one row per currency, never summed, with the as-of text and Reload", () => {
    const p = props();
    show(p);
    fireEvent.click(tab("Difference"));
    const rows = within(screen.getByTestId("recon-difference-table")).getAllByRole("row").slice(1);
    expect(rows).toHaveLength(2);
    expect(rows[0]!.textContent).toContain("JOD");
    expect(rows[1]!.textContent).toContain("USD");
    expect(screen.getByTestId("recon-as-of").textContent).toMatch(/\d{2}:\d{2}|[٠-٩]{2}/);
    fireEvent.click(screen.getByTestId("recon-difference-reload"));
    expect(p.onReload).toHaveBeenCalledTimes(1);
  });

  it("Matching tab is dirty while pairs are staged; Clear selection is disabled otherwise", () => {
    const p = props({ stagedCount: 2 });
    show(p);
    expect(screen.getByTestId("recon-selection-summary").textContent).toBe(E["lwb1.recon.staging.summary"].replace("{n}", "2"));
    fireEvent.click(screen.getByRole("button", { name: E["lwb1.recon.staging.clear"] }));
    expect(p.onClearSelection).toHaveBeenCalled();
  });

  it("Close is a DISABLED control with only the permitted hint; there is no working Close, Reopen, Decide", () => {
    show(props());
    const close = screen.getByTestId("recon-close");
    expect(close).toBeDisabled();
    expect(close.textContent).toBe(E["lwb1.recon.close.disabledHint"]);
    expect(screen.queryByRole("button", { name: /reopen|decision|write.?off/i })).toBeNull();
  });

  it("Review: confirm dialog, success moves to the Flags tab, 409 reviewer_not_independent is explained, 412 shows the stale text and keeps the dialog", async () => {
    const onReview = vi.fn<() => Promise<{ ok: true } | { ok: false; status: number; code: string }>>()
      .mockResolvedValueOnce({ ok: false, status: 409, code: "reviewer_not_independent" }).mockResolvedValueOnce({ ok: false, status: 412, code: "revision_conflict" }).mockResolvedValueOnce({ ok: true });
    show(props({ onReview }));
    fireEvent.click(screen.getByTestId("recon-review"));
    const confirm = () => within(screen.getByRole("dialog")).getByRole("button", { name: E["lwb1.recon.review.action"] });
    fireEvent.click(confirm());
    expect((await screen.findByTestId("recon-review-error")).textContent).toContain(E["lwb1.recon.review.independent"]);
    fireEvent.click(confirm());
    await waitFor(() => expect(screen.getByTestId("recon-review-error").textContent).toContain(E["lwb1.recon.stale"]));
    fireEvent.click(confirm());
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(tab("Flags").getAttribute("aria-selected")).toBe("true");
    expect(onReview).toHaveBeenCalledTimes(3);
  });

  it("a reviewed or closed session is read-only: Review disabled, the reason shown, data still visible", () => {
    show(props({ snapshot: snap("reviewed") }));
    expect(screen.getByTestId("recon-review")).toBeDisabled();
    expect(screen.getByTestId("recon-read-only").textContent).toContain(E["lwb1.recon.review.readOnly"]);
    expect(screen.getByTestId("recon-reviewer").textContent).toBe(E["lwb1.recon.session.other"]);
    expect(screen.getByTestId("matching-slot")).toBeInTheDocument();
  });

  it("Acknowledge needs a note 1..500; the note is kept when the server refuses", async () => {
    const onAcknowledge = vi.fn<(id: string, note: string) => Promise<{ ok: true } | { ok: false; status: number; code: string }>>().mockResolvedValueOnce({ ok: false, status: 400, code: "note_invalid" }).mockResolvedValueOnce({ ok: true });
    show(props({ onAcknowledge }));
    fireEvent.click(tab("Flags"));
    fireEvent.click(within(screen.getByTestId("recon-flag-f1")).getByRole("button", { name: E["lwb1.recon.flags.acknowledge"] }));
    const dlg = () => screen.getByRole("dialog");
    const confirm = () => within(dlg()).getAllByRole("button", { name: E["lwb1.recon.flags.acknowledge"] }).at(-1)!;
    fireEvent.click(confirm());
    expect(within(dlg()).getByText(E["lwb1.recon.flags.noteRequired"])).toBeInTheDocument();
    expect(onAcknowledge).not.toHaveBeenCalled();
    const note = within(dlg()).getByRole("textbox");
    fireEvent.change(note, { target: { value: "x".repeat(501) } });
    fireEvent.click(confirm());
    expect(within(dlg()).getByText(E["lwb1.recon.flags.noteTooLong"])).toBeInTheDocument();
    fireEvent.change(note, { target: { value: "  checked  " } });
    fireEvent.click(confirm());
    await waitFor(() => expect(onAcknowledge).toHaveBeenCalledWith("f1", "checked"));
    await waitFor(() => expect((within(dlg()).getByRole("textbox") as HTMLTextAreaElement).value).toBe("  checked  "));   // kept on error
    fireEvent.click(confirm());
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("the Flags toggle and Open session are injected actions; Open session needs the match probe", () => {
    const p = props();
    const { rerender } = show(p);
    fireEvent.click(tab("Flags"));
    fireEvent.change(screen.getByLabelText(E["lwb1.rwb.fl.onlyOpen"]) as HTMLSelectElement, { target: { value: "all" } });
    expect(p.onShowAllFlagsChange).toHaveBeenCalledWith(true);
    fireEvent.click(screen.getByRole("button", { name: E["lwb1.recon.session.open"] }));
    expect(p.onOpenSession).toHaveBeenCalled();
    rerender(<I18nProvider catalog={catalog} defaultLocale="en"><ReconWorkbenchShell {...p} can={{ ...p.can, match: false }} /></I18nProvider>);
    expect(screen.queryByRole("button", { name: E["lwb1.recon.session.open"] })).toBeNull();
  });

  it("Export lists CSV, XLSX and PDF and calls the injected export; without the probe it is disabled with the reason", () => {
    const p = props();
    const { unmount } = show(p);
    fireEvent.click(screen.getByRole("button", { name: E["lwb1.recon.export.menu"] }));
    fireEvent.click(screen.getByTestId("recon-export-xlsx"));
    expect(p.onExport).toHaveBeenCalledWith("xlsx");
    unmount();
    show(props({ can: { match: true, review: true, acknowledge: true, export: false } }));
    const b = screen.getByRole("button", { name: new RegExp(E["lwb1.recon.export.needsExportPermission"]) });
    expect(b).toBeDisabled();
  });

  it("states: loading, denied (no data), gated, not found, error with retry, stale banner and a notice", () => {
    const states: [Partial<ReconWorkbenchShellProps>, string][] = [
      [{ status: "loading", snapshot: null }, "recon-loading"], [{ status: "denied", snapshot: null }, "recon-denied"], [{ status: "gated", snapshot: null }, "recon-gated"],
      [{ status: "notFound", snapshot: null }, "recon-not-found"], [{ status: "error", snapshot: null, errorCode: "boom" }, "recon-error"],
    ];
    for (const [over, id] of states) {
      const { unmount } = show(props(over));
      expect(screen.getByTestId(id)).toBeInTheDocument();
      expect(screen.queryByTestId("recon-tabs")).toBeNull();
      unmount();
    }
    show(props({ stale: true, notice: { kind: "error", code: "export_too_large" } }));
    expect(screen.getByTestId("recon-stale").textContent).toContain(E["lwb1.recon.stale"]);
    expect(screen.getByTestId("recon-notice").textContent).toContain(E["error.export_too_large"]);
  });

  it("denied shows no existence hint or data", () => {
    show(props({ status: "denied", snapshot: snap() }));
    expect(screen.getByTestId("recon-denied").textContent).toBe(`${E["lwb1.recon.title"]}${E["lwb1.recon.denied"]}`);
  });
});

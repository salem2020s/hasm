import type { FlagView, Snapshot } from "../../../../../../packages/api-client/src/lw/snapshot";   // type-only: lw/index.ts (agent C) does not export the snapshot types yet (request row Q-L37-1)
import { ActionMenu, Combobox, DataTable, Field, Tabs, useI18n, type TabItem } from "@hasm/ui";
import { useId, useState, type ReactNode } from "react";
import { Banner, ConfirmDialog, ErrorState, PageHeader, RecordHead } from "../../../components";
import { useStickyActionBar } from "../../../useStickyActionBar";
import { ltr, txt } from "../../Lw16/kit/cells";
import type { BankAccountOption } from "./StatementImportPage";

/**
 * LW-V4 C2 WP-C2-6 (CLEARANCE-C2 section 5): the HOST-LESS page shell of the bank reconciliation workbench (Screen B). It renders the header (account picker, Open session),
 * the session identity strip, the shared `Tabs` (Matching, Difference, Flags), the Difference and Flags tabs from the snapshot, and the sticky action bar. The Matching tab is a
 * SLOT (`matching`, WP-C2-7); nothing here reads, writes or registers anything: the snapshot, the actions and the permission probe are injected (the server still decides every
 * action). Every figure is the served string; nothing is added, subtracted or compared. No Close, Reopen, Decide or write-off exists: Close is a DISABLED control with the
 * only permitted hint. Unmounted until the registration slice (WP-C2-8).
 */
export type ShellStatus = "loading" | "ready" | "denied" | "gated" | "notFound" | "error";
export type ShellActionResult = { ok: true } | { ok: false; status: number; code: string };
export type ExportFormat = "csv" | "xlsx" | "pdf";

export interface ReconWorkbenchShellProps {
  status: ShellStatus;
  /** The server code of an `error` status (shown in a details line). */
  errorCode?: string;
  onRetry?: () => void;
  accounts: readonly BankAccountOption[];
  accountId: string;
  onAccountChange: (accountId: string) => void;
  /** Display-only capability probes (the server still decides). */
  can: { match: boolean; review: boolean; acknowledge: boolean; export: boolean };
  snapshot: Snapshot | null;
  /** True when the last reload failed and `snapshot` is the previous unit. */
  stale?: boolean;
  /** The signed-in user id: "You" versus "Another user" (opened-by rule, OQ-14). */
  currentUserId: string;
  /** Flags of the Flags tab: the report's open flags, or the "Open and reviewed" read. */
  flags: readonly FlagView[];
  showAllFlags: boolean;
  onShowAllFlagsChange: (all: boolean) => void;
  /** WP-C2-7 content of the Matching tab. */
  matching: ReactNode;
  /** Unconfirmed staged pairs (marks the Matching tab dirty). */
  stagedCount: number;
  onClearSelection: () => void;
  onOpenSession: () => void;
  onReload: () => void;
  onReview: () => Promise<ShellActionResult>;
  onAcknowledge: (flagId: string, note: string) => Promise<ShellActionResult>;
  onExport: (format: ExportFormat) => void;
  /** A refusal of the last export (`export_busy`, `export_rate_limited`, `export_too_large`) or of Open session. */
  notice?: { kind: "error" | "info"; code: string } | null;
}

const NOTE_MAX = 500;

export function ReconWorkbenchShell(props: ReconWorkbenchShellProps) {
  const { t, locale } = useI18n();
  const { status, snapshot } = props;
  const { barRef, keepFocusAboveBar } = useStickyActionBar(status === "ready" && snapshot !== null);
  const [tab, setTab] = useState("matching");
  const [reviewOpen, setReviewOpen] = useState(false);
  const [reviewBusy, setReviewBusy] = useState(false);
  const [reviewError, setReviewError] = useState<{ status: number; code: string } | null>(null);
  const [ack, setAck] = useState<{ flag: FlagView; note: string; error: string | null; busy: boolean } | null>(null);
  const flagsHeading = useId();
  const title = t("lwb1.recon.title");
  const text = (key: string, code: string) => (t(key) !== key ? t(key) : code);

  if (status === "denied") return <section aria-labelledby="page-title" data-testid="recon-denied"><PageHeader title={title} /><Banner kind="error"><p>{t("lwb1.recon.denied")}</p></Banner></section>;
  if (status === "gated") return <section aria-labelledby="page-title" data-testid="recon-gated"><PageHeader title={title} /><Banner kind="info"><p>{t("lwb1.recon.gate.notEnabled")}</p></Banner></section>;
  if (status === "notFound") return <section aria-labelledby="page-title" data-testid="recon-not-found"><PageHeader title={title} /><Banner kind="warning"><p>{t("error.session_not_found")}</p></Banner></section>;
  if (status === "error") return <ErrorState title={title} message={props.errorCode ?? ""} onRetry={props.onRetry ?? props.onReload} testId="recon-error" />;

  const options = props.accounts.map((a) => ({ value: a.id, label: a.label, code: a.code }));
  const header = (
    <PageHeader title={title} actions={
      <div className="field-row" data-testid="recon-header-actions">
        <Field id="recon-account" size="L" label={t("lwb1.recon.account")}>
          {(aria) => <Combobox id={aria.id} options={options} value={props.accountId} onChange={(v) => props.onAccountChange(v)} />}
        </Field>
        {props.can.match && <button type="button" onClick={props.onOpenSession} disabled={props.accountId === ""}>{t("lwb1.recon.session.open")}</button>}
      </div>} />
  );
  if (status === "loading" || snapshot === null) return <section aria-labelledby="page-title" data-testid="recon-loading" aria-busy="true">{header}<p role="status">{t("loading")}</p></section>;

  const { session, report } = snapshot;
  const readOnly = session.state !== "open";
  const openFlagCount = report.openFlags.length;
  const you = session.openedBy === props.currentUserId;
  const reviewer = session.reviewedBy === null ? null : session.reviewedBy === props.currentUserId ? t("lwb1.recon.session.you") : t("lwb1.recon.session.other");
  const stateText = t(`lwb1.recon.session.state.${session.state}`);
  const asOf = new Intl.DateTimeFormat(locale, { hour: "2-digit", minute: "2-digit" }).format(new Date(snapshot.readAt));
  const asOfText = t("lwb1.recon.difference.asOf").replace("{time}", asOf);

  const identity = (
    <dl className="details" data-testid="recon-identity">
      <div><dt>{t("lwb1.recon.account")}</dt><dd>{txt(props.accounts.find((a) => a.id === report.bankAccountId)?.label ?? report.bankAccountId)}</dd></div>
      <div><dt>{t("lwb1.rwb.df.state")}</dt><dd><span className={`chip ${session.state === "open" ? "chip-ok" : "chip-warn"}`} data-testid="recon-state"><span aria-hidden="true">{session.state === "open" ? "●" : "■"}</span> {stateText}</span></dd></div>
      <div><dt>{t("lwb1.recon.session.openedBy")}</dt><dd data-testid="recon-opened-by">{you ? t("lwb1.recon.session.you") : t("lwb1.recon.session.other")}</dd></div>
      <div><dd data-testid="recon-revision">{t("lwb1.recon.session.revision").replace("{n}", String(session.revision))}</dd></div>
      <div><dd data-testid="recon-open-flags">{t("lwb1.recon.session.openFlags").replace("{n}", String(openFlagCount))}</dd></div>
      {reviewer !== null && <div><dt>{t("lwb1.recon.session.state.reviewed")}</dt><dd data-testid="recon-reviewer">{reviewer}</dd></div>}
    </dl>
  );

  const difference = (
    <div data-testid="recon-difference">
      <p className="hint" data-testid="recon-as-of">{asOfText}</p>
      <DataTable label={t("lwb1.recon.tab.difference")} testId="recon-difference-table" isEmpty={report.currencies.length === 0} empty={<p>{t("lwb1.recon.ledgerLines.empty")}</p>}
        columns={[
          { key: "currency", header: t("lwb1.rwb.df.currency") }, { key: "sn", header: t("lwb1.rwb.df.statementNet"), numeric: true, wrapHeader: true },
          { key: "ln", header: t("lwb1.rwb.df.ledgerNet"), numeric: true, wrapHeader: true }, { key: "sc", header: t("lwb1.rwb.df.statementLines"), numeric: true, wrapHeader: true },
          { key: "lc", header: t("lwb1.rwb.df.ledgerLines"), numeric: true, wrapHeader: true }, { key: "d", header: t("lwb1.rwb.df.difference"), numeric: true }, { key: "st", header: t("lwb1.rwb.df.state") },
        ]}>
        <tbody>{report.currencies.map((c) => (
          <tr key={c.currency}>
            <td>{ltr(c.currency)}</td><td className="num">{ltr(c.unmatchedStatementNet)}</td><td className="num">{ltr(c.unmatchedLedgerNet)}</td>
            <td className="num">{ltr(c.unmatchedStatementLines)}</td><td className="num">{ltr(c.unmatchedLedgerLines)}</td><td className="num">{ltr(c.difference)}</td>
            <td><span className={`chip ${c.isFullyMatched ? "chip-ok" : "chip-warn"}`}><span aria-hidden="true">{c.isFullyMatched ? "✓" : "!"}</span> {t(c.isFullyMatched ? "lwb1.rwb.df.matched" : "lwb1.rwb.df.open")}</span></td>
          </tr>))}
        </tbody>
      </DataTable>
      <div className="actions"><button type="button" onClick={props.onReload} data-testid="recon-difference-reload">{t("lwb1.recon.difference.reload")}</button></div>
    </div>
  );

  const flagsPanel = (
    <div data-testid="recon-flags">
      <h3 id={flagsHeading} tabIndex={-1} data-testid="recon-flags-heading">{t("lwb1.recon.tab.flags")}</h3>
      <Field id="recon-flags-scope" size="M" label={t("lwb1.rwb.fl.onlyOpen")}>
        {(aria) => <select {...aria} value={props.showAllFlags ? "all" : "open"} onChange={(e) => props.onShowAllFlagsChange(e.target.value === "all")}>
          <option value="open">{t("lwb1.rwb.fl.only.true")}</option><option value="all">{t("lwb1.rwb.fl.only.false")}</option></select>}
      </Field>
      <DataTable label={t("lwb1.recon.tab.flags")} testId="recon-flags-table" isEmpty={props.flags.length === 0} empty={<p>{t("lwb1.recon.flags.empty")}</p>}
        columns={[
          { key: "m", header: t("lwb1.rwb.fl.matchId") }, { key: "j", header: t("lwb1.rwb.fl.journalLineId") }, { key: "s", header: t("lwb1.rwb.fl.state") },
          { key: "r", header: t("lwb1.rwb.fl.recordedAtUtc") }, { key: "n", header: t("lwb1.rwb.fl.reviewNote") }, { key: "a", header: <span className="sr-only">{t("lwb1.recon.flags.acknowledge")}</span> },
        ]}>
        <tbody>{props.flags.map((f) => (
          <tr key={f.id} data-testid={`recon-flag-${f.id}`}>
            <td>{ltr(f.matchId)}</td><td>{ltr(f.journalLineId)}</td>
            <td><span className={`chip ${f.isOpen ? "chip-warn" : "chip-ok"}`}>{t(f.isOpen ? "lwb1.rwb.fl.open" : "lwb1.rwb.fl.reviewed")}</span></td>
            <td>{ltr(f.recordedAtUtc)}</td><td>{txt(f.reviewNote)}</td>
            <td>{f.isOpen && props.can.acknowledge && <button type="button" onClick={() => setAck({ flag: f, note: "", error: null, busy: false })}>{t("lwb1.recon.flags.acknowledge")}</button>}</td>
          </tr>))}
        </tbody>
      </DataTable>
    </div>
  );

  const tabs: TabItem[] = [
    { id: "matching", label: t("lwb1.recon.tab.matching"), content: props.matching, dirty: props.stagedCount > 0 },
    { id: "difference", label: t("lwb1.recon.tab.difference"), content: difference },
    { id: "flags", label: openFlagCount > 0 ? t("lwb1.recon.tab.flagsCount").replace("{n}", String(openFlagCount)) : t("lwb1.recon.tab.flags"), content: flagsPanel, invalid: ack?.error != null },
  ];

  async function review() {
    setReviewBusy(true);
    const r = await props.onReview();
    setReviewBusy(false);
    if (r.ok) { setReviewOpen(false); setReviewError(null); setTab("flags"); return; }
    setReviewError({ status: r.status, code: r.code });
  }
  async function acknowledge() {
    if (ack === null) return;
    const note = ack.note.trim();
    if (note === "") { setAck({ ...ack, error: t("lwb1.recon.flags.noteRequired") }); return; }
    if (note.length > NOTE_MAX) { setAck({ ...ack, error: t("lwb1.recon.flags.noteTooLong") }); return; }
    setAck({ ...ack, busy: true, error: null });
    const r = await props.onAcknowledge(ack.flag.id, note);
    if (r.ok) setAck(null);
    else setAck({ ...ack, busy: false, error: text(`error.${r.code}`, r.code) });        // the note is kept on error
  }

  const exportItems = (["csv", "xlsx", "pdf"] as const).map((f) => ({ id: f, label: t(`lwb1.recon.export.${f}`), onSelect: () => props.onExport(f), testId: `recon-export-${f}` }));
  const stagedText = t("lwb1.recon.staging.summary").replace("{n}", String(props.stagedCount));

  return (
    <section aria-labelledby="page-title" data-testid="recon-workbench" onFocus={keepFocusAboveBar as never}>
      {header}
      {props.stale && <Banner kind="warning" testId="recon-stale"><p>{t("lwb1.recon.stale")}</p></Banner>}
      {props.notice && <Banner kind={props.notice.kind} testId="recon-notice"><p>{text(`error.${props.notice.code}`, props.notice.code)}</p></Banner>}
      <RecordHead label={t("lwb1.recon.session.state.open")} summary={<>{stateText} · {t("lwb1.recon.session.openFlags").replace("{n}", String(openFlagCount))}</>} testId="recon-record-head" compactInitialHeader>{identity}</RecordHead>
      {readOnly && <Banner kind="info" testId="recon-read-only"><p>{t("lwb1.recon.review.readOnly")}</p></Banner>}
      <Tabs tabs={tabs} label={title} value={tab} onChange={setTab} testId="recon-tabs" />
      <div className="actions jrn-actions" data-testid="recon-actions" ref={barRef}>
        <span className="hint" data-testid="recon-selection-summary" role="status">{stagedText}</span>
        <button type="button" onClick={props.onClearSelection} disabled={props.stagedCount === 0}>{t("lwb1.recon.staging.clear")}</button>
        <button type="button" onClick={props.onReload} data-testid="recon-reload">{t("lwb1.recon.difference.reload")}</button>
        {props.can.export ? <ActionMenu label={t("lwb1.recon.export.menu")} ariaLabel={t("lwb1.recon.export.menu")} items={exportItems} testId="recon-export" />
          : <button type="button" disabled title={t("lwb1.recon.export.needsExportPermission")} aria-label={`${t("lwb1.recon.export.menu")}: ${t("lwb1.recon.export.needsExportPermission")}`}>{t("lwb1.recon.export.menu")}</button>}
        <button type="button" disabled aria-describedby="recon-close-hint" data-testid="recon-close">{t("lwb1.recon.close.disabledHint")}</button>
        <span id="recon-close-hint" className="sr-only">{t("lwb1.recon.close.disabledHint")}</span>
        <button type="button" className="primary" disabled={!props.can.review || readOnly || reviewBusy} onClick={() => { setReviewError(null); setReviewOpen(true); }} data-testid="recon-review">{t("lwb1.recon.review.action")}</button>
      </div>
      {reviewOpen && (
        <ConfirmDialog idPrefix="recon-review-" title={t("lwb1.recon.review.confirm.title")} message={t("lwb1.recon.review.confirm.body")} confirmLabel={t("lwb1.recon.review.action")}
          confirmDisabled={reviewBusy} onConfirm={() => void review()} onCancel={() => { setReviewOpen(false); setReviewError(null); }}>
          {reviewError && <Banner kind="error" testId="recon-review-error"><p>{reviewError.status === 412 ? t("lwb1.recon.stale") : reviewError.code === "reviewer_not_independent" ? t("lwb1.recon.review.independent") : text(`error.${reviewError.code}`, reviewError.code)}</p></Banner>}
        </ConfirmDialog>)}
      {ack && (
        <ConfirmDialog idPrefix="recon-ack-" title={t("lwb1.recon.flags.acknowledge")} message={t("lwb1.recon.flags.note")} confirmLabel={t("lwb1.recon.flags.acknowledge")}
          confirmDisabled={ack.busy} onConfirm={() => void acknowledge()} onCancel={() => setAck(null)}>
          <Field id="recon-ack-note" size="L" label={t("lwb1.recon.flags.note")} required error={ack.error ?? undefined} hint={`${ack.note.length}/${NOTE_MAX}`}>
            {(aria) => <textarea {...aria} value={ack.note} dir="auto" onChange={(e) => setAck({ ...ack, note: e.target.value, error: null })} />}
          </Field>
        </ConfirmDialog>)}
    </section>
  );
}

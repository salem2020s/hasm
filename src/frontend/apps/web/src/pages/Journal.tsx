import { navigate } from "../router";
import { journalStatusLabel } from "../journalStatusLabel";
import { useDocumentRoute } from "../notifications/DocumentRoute";
import { DocumentActivity, useHistoryActivity, isDocumentUnavailable, LinkedDocumentUnavailable } from "../notifications/DocumentActivity";
import type { Account, AllocatableCostCenter, Branch, JournalEntry, JournalHeader, JournalInput, JournalLine, JournalListResponse, JournalStatus } from "@hasm/api-client";
import { useScreenCreate, useScreenRefresh } from "../screenRefresh";
import { Tabs, TableViewport, Combobox, ColumnChooser, DataTable, ListToolbar, Pagination, useColumnVisibility, useI18n, usePagination, useLatestRequest, type ColumnDef, type ComboboxOption } from "@hasm/ui";
import { Fragment, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ErrorState, errorText, Field, Loading, PageHeader, RecordHead, RowAction, requireTotal, useLoadRetry } from "../components";
import { isolatedRange } from "../reportComponents";
import { calcInsertField } from "../calculator/insertTarget";
import { amountErrorKey, formatAmount, isPositiveAmount, parseAmount } from "../amountInput";
import { addDecimal, localName, toLatinDigits, useRunner, OPEN_JOURNAL_KEY } from "../ledgerCommon";
import { useReportUnsaved, useUnsaved } from "../unsaved";
import { formatDateTime, formatMoneyText } from "../format";
import { useCompanyToday, useFollowCompanyToday } from "../useCompanyToday";
import { journalEventDetail } from "../journalEventDetail";
import { balanceCode, failureBody, nextJournalRequestId, problemCode, useJournalAssist } from "../journalAssist";
import { useDisplayFormat } from "../useDisplayFormat";
import { UserName, useUserNames } from "../components/UserName";
import { JournalReverseDialog } from "./JournalReverseDialog";
import { useInfoPublisher } from "../infoPanel/infoStore";
import { JOURNAL_PAGE, type JournalInfo } from "../infoPanel/providers";

/**
 * Journal entries (Phase 3.2B S5). The whole workflow lives on the server and in PostgreSQL: balance in base currency, approvals for exactly this revision, separation of duties,
 * fiscal periods, rates, accounts, atomic numbering and immutability. This screen only edits drafts and calls the workflow; it never decides whether an entry may post, and it shows
 * or hides controls from what the server reports the caller may do. Amounts stay exact decimal text.
 */

/** Status chip variants (the shared chip, as on the chart of accounts): finished states are green, a draft or a pending approval is neutral or amber, dead states are muted. */
const STATUS_CHIP: Record<JournalStatus, string> = { draft: "chip-off", pending_approval: "chip-warn", approved: "chip-ok", posted: "chip-ok", reversed: "chip-base", cancelled: "chip-off" };
const STATUSES: JournalStatus[] = ["draft", "pending_approval", "approved", "posted", "reversed", "cancelled"];

interface AllocDraft { costCenterId: string; amount: string }
interface LineDraft { allocMode: "amount" | "percent"; key: string; accountId: string; description: string; currency: string; debit: string; credit: string; branchId: string; rateOverride: string; rateReason: string; allocations: AllocDraft[] }
interface Lookups { accounts: Account[]; currencies: string[]; minorUnits: Record<string, number | null>; baseCurrency: string | null; branches: Branch[]; costCenters: AllocatableCostCenter[]; accountsDenied: boolean }

let keySeed = 0;
const newKey = () => `l${++keySeed}`;
const blankLine = (currency: string, branchId = ""): LineDraft => ({ allocMode: "amount", key: newKey(), accountId: "", description: "", currency, debit: "", credit: "", branchId, rateOverride: "", rateReason: "", allocations: [] });
const fromLine = (l: JournalLine): LineDraft => ({
  allocMode: "amount", key: newKey(), accountId: l.accountId, description: l.description ?? "", currency: l.currency, debit: Number(l.debit) > 0 ? l.debit : "", credit: Number(l.credit) > 0 ? l.credit : "",
  branchId: l.branchId, rateOverride: l.rateId === null && l.currency && l.rateOverrideReason ? l.rate : "", rateReason: l.rateOverrideReason ?? "",
  allocations: l.allocations.map((a) => ({ costCenterId: a.costCenterId, amount: a.amount })),
});

function toInput(date: string, description: string, branchId: string, lines: LineDraft[], base: string | null, adjustsId?: string | null): JournalInput {
  return {
    entryDate: date, description: description.trim() || null, branchId, adjustsId: adjustsId ?? null,
    lines: lines.map((l) => ({
      accountId: l.accountId, description: l.description.trim() || null, currency: l.currency && l.currency !== base ? l.currency : null,
      debit: canonicalAmount(l.debit), credit: canonicalAmount(l.credit),
      branchId: l.branchId && l.branchId !== branchId ? l.branchId : null,
      rateOverride: l.rateOverride.trim() ? toLatinDigits(l.rateOverride.trim()) : null, rateOverrideReason: l.rateOverride.trim() ? l.rateReason.trim() : null,
      allocations: l.allocations.filter((a) => a.costCenterId).map((a) => (l.allocMode === "percent"
        ? { costCenterId: a.costCenterId, percent: toLatinDigits(a.amount.trim()) }
        : { costCenterId: a.costCenterId, amount: toLatinDigits(a.amount.trim()) })),
    })),
  };
}

/** The typed debit/credit text as the exact canonical decimal string the API expects ("10,000,000" -> "10000000"); null when blank. Unreadable text is passed on trimmed (the server refuses it; the screen blocks saving first). */
function canonicalAmount(raw: string): string | null {
  if (!raw.trim()) return null;
  const r = parseAmount(raw);
  return r.ok ? r.value : toLatinDigits(raw.trim());
}

function lineProblem(l: LineDraft): string | null {
  const deb = l.debit.trim(), cre = l.credit.trim();
  if (!l.accountId) return "jrn.problem_account";
  if ((deb !== "") === (cre !== "")) return "jrn.problem_side";
  const r = parseAmount(deb || cre);
  if (!r.ok) return amountErrorKey(r.error);
  if (!isPositiveAmount(r.value)) return "jrn.problem_amount";
  return null;
}

/** Sums of the typed amounts per currency, exact (scaled integers). */
function totals(lines: LineDraft[], base: string | null) {
  const out = new Map<string, { debit: string; credit: string }>();
  for (const l of lines) {
    const c = l.currency || base || "";
    const cur = out.get(c) ?? { debit: "0.0000", credit: "0.0000" };
    const d = parseAmount(l.debit), c2 = parseAmount(l.credit);
    if (d.ok) cur.debit = addDecimal(cur.debit, d.value);
    if (c2.ok) cur.credit = addDecimal(cur.credit, c2.value);
    out.set(c, cur);
  }
  return out;
}

/** |debit - credit| of two exact decimal sums (scaled integers, display only: the server alone decides balance in the base currency). */
function sumDifference(debit: string, credit: string): { text: string; zero: boolean } {
  const scaled = (v: string) => { const [i, f = ""] = v.split("."); return BigInt(i || "0") * 10000n + BigInt((f + "0000").slice(0, 4)); };
  const d = scaled(debit) - scaled(credit);
  const abs = d < 0n ? -d : d;
  return { text: `${abs / 10000n}.${(abs % 10000n).toString().padStart(4, "0")}`, zero: d === 0n };
}

function Prompt({ title, label, confirm, required, kind, onConfirm, onCancel }: { title: string; label: string; confirm: string; required: boolean; kind: "text" | "date"; onConfirm: (v: string) => void; onCancel: () => void }) {
  const { t } = useI18n();
  const today = useCompanyToday();
  const [vTouched, setVTouched] = useState(false);
  const [v, setV] = useState(kind === "date" ? today : "");
  useFollowCompanyToday(today, vTouched || kind !== "date", setV);
  const ok = !required || v.trim() !== "";
  return (
    <div className="dialog-backdrop">
      <div role="dialog" aria-modal="true" aria-labelledby="prompt-title" className="dialog" onKeyDown={(e) => { if (e.key === "Escape") onCancel(); }}>
        <h2 id="prompt-title">{title}</h2>
        <Field id="prompt-value" size="Fluid" label={label} required={required}>
          {(a) => kind === "date" ? <input {...a} type="date" value={v} onChange={(e) => { setVTouched(true); setV(e.target.value); }} autoFocus /> : <textarea {...a} rows={3} maxLength={500} value={v} onChange={(e) => setV(e.target.value)} autoFocus />}
        </Field>
        <div className="actions">
          <button type="button" onClick={onCancel}>{t("cancel")}</button>
          <button type="button" className="primary" disabled={!ok} onClick={() => onConfirm(v.trim())}>{confirm}</button>
        </div>
      </div>
    </div>
  );
}

function EntryScreen({ id, adjustsId, lookups, can, onBack, onOpen }: { id: string | null; adjustsId: string | null; lookups: Lookups; can: JournalListResponse["can"]; onBack: () => void; onOpen: (id: string) => void }) {
  const { t, tp, locale } = useI18n();
  const auth = useAuth();
  const { guard } = useUnsaved(); // opening another entry from here (the original link) is an unsaved-changes exit like Back
  const { format } = useDisplayFormat(); // business time zone and company date format (QA-12); display only
  const tRef = useRef(t);
  tRef.current = t;
  const base = lookups.baseCurrency;
  /** Display of an exact amount text in the currency's own decimals (central policy: docs/NUMBER-FORMATTING-POLICY.md); the value itself is never changed. */
  const money = (v: string, currency: string | null | undefined) => formatMoneyText(v, format, { code: currency, minorUnits: currency ? lookups.minorUnits[currency] : null });
  const linked = useDocumentRoute();
  const [refused, setRefused] = useState(false);
  const [entry, setEntry] = useState<JournalEntry | null>(null);
  const [tab, setTab] = useState(linked ? "history" : "editor");
  const historyActivity = useHistoryActivity(entry?.entry ?? null, tab === "history");
  const [loadError, setLoadError] = useState<string | null>(null);
  const defaultBranch = lookups.branches.find((b) => b.isMain)?.id ?? lookups.branches[0]?.id ?? "";
  // A7-M1 (D-278): the default entry date is the company business date; it follows the zone while the user has not edited it and never overrides a loaded entry or a typed date.
  const today = useCompanyToday();
  const [dateTouched, setDateTouched] = useState(false);
  const [date, setDate] = useState(today);
  useFollowCompanyToday(today, dateTouched || entry !== null, setDate);
  const [description, setDescription] = useState("");
  const [branchId, setBranchId] = useState(defaultBranch);
  const [lines, setLines] = useState<LineDraft[]>([blankLine(base ?? "", defaultBranch), blankLine(base ?? "", defaultBranch)]);
  const [dirty, setDirty] = useState(false);
  const [prompt, setPrompt] = useState<null | "reverse" | "reject" | "approve">(null);
  useReportUnsaved("journal-form", dirty, t("jrn.form"));

  const apply = useCallback((e: JournalEntry) => {
    setEntry(e);
    setDate(e.entry.entryDate); setDescription(e.entry.description ?? ""); setBranchId(e.entry.branchId);
    setLines(e.lines.filter((l) => !l.isRounding).map(fromLine)); setDirty(false);
  }, []);
  const load = useCallback(async () => {
    if (!id) return;
    try { apply(await auth.api.getJournalEntry(id)); setLoadError(null); }
    catch (e) { if (!auth.handleError(e)) { if (linked && isDocumentUnavailable(e)) setRefused(true); else setLoadError(errorText(tRef.current, e, "jrn.error.")); } }
  }, [auth.api, auth.handleError, id, apply, linked]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); }, [load]);
  const runner = useRunner("jrn.error.", load);
  const userNames = useUserNames(tab === "history" && !!entry && (entry.approvals.length > 0 || entry.events.length > 0));
  // QA-039: the original entry an adjustment refers to (read-only context; nothing of it is changed or sent). The relationship comes only from `adjustsId` of the header the server returned.
  const originalId = entry ? entry.entry.adjustsId : adjustsId;
  const [original, setOriginal] = useState<JournalEntry | "unavailable" | null>(null);
  const [descTouched, setDescTouched] = useState(false);
  useEffect(() => {
    setOriginal(null);                      // a different original never shows the previous one while it loads
    if (!originalId) return;
    let live = true;
    auth.api.getJournalEntry(originalId).then((o) => { if (live) setOriginal(o); }, () => { if (live) setOriginal("unavailable"); });
    return () => { live = false; };
  }, [auth.api, originalId]);
  // The suggested adjustment description is only a starting text for a NEW adjustment: it is editable and never overwrites typed text.
  const suggestNumber = !entry && adjustsId && original && original !== "unavailable" ? original.entry.number : null;
  useEffect(() => {
    if (suggestNumber && !descTouched) setDescription((d) => d || tRef.current("u19acct.adjust_suggested", { number: suggestNumber }));
  }, [suggestNumber, descTouched]);
  // The sticky action bar's height is added to the document's scroll padding while it is shown (see app.css), so keyboard focus never lands under it.
  const barRef = useRef<HTMLDivElement>(null);
  const barShown = !loadError && !(id && !entry);
  useLayoutEffect(() => {
    const el = barRef.current;
    if (!barShown || !el) return;
    const root = document.documentElement;
    const apply = () => root.style.setProperty("--sticky-bar-height", `${Math.ceil(el.getBoundingClientRect().height)}px`);
    apply();
    const ro = typeof ResizeObserver !== "undefined" ? new ResizeObserver(apply) : null;
    ro?.observe(el);
    return () => { ro?.disconnect(); root.style.removeProperty("--sticky-bar-height"); };
  }, [barShown, entry]);

  const status = entry?.entry.status;
  const editable = !entry ? can.create : status === "draft" && entry.entry.type !== "reversal" && can.create;
  const accountById = useMemo(() => new Map(lookups.accounts.map((a) => [a.id, a])), [lookups.accounts]);
  const accountOptions = useMemo<ComboboxOption[]>(() => lookups.accounts.filter((a) => a.postable && a.isActive).map((a) => ({ value: a.id, code: a.code, label: localName(a, locale), labelAr: a.nameAr, labelEn: a.nameEn })), [lookups.accounts, locale]);
  const problems = lines.map(lineProblem);
  const formOk = !!date && !!branchId && lines.length >= 2 && problems.every((p) => p === null);
  const sums = useMemo(() => totals(lines, base), [lines, base]);
  const balance = useMemo(() => balanceCode(sums, base), [sums, base]);
  // Interactive assistance (UI slice 7b): publishes typed facts about THIS entry and registers it as the open document; changes no value, payload, validation or focus.
  const { emit } = useJournalAssist({ companyId: auth.companyId, id, status: entry ? entry.entry.status : id ? "loading" : "draft", revision: entry?.entry.revision, editable, dirty, balance });
  // Information panel (W2-S2): publishes the entry as the server returned it and the totals exactly as computed above; nothing is recomputed there.
  const infoData = useMemo<JournalInfo>(() => ({ entry, baseCurrency: base, entryDate: date, draftTotals: [...sums.entries()].map(([currency, s]) => ({ currency, debit: s.debit, credit: s.credit })), minorUnits: lookups.minorUnits }), [entry, base, date, sums, lookups.minorUnits]);
  useInfoPublisher(JOURNAL_PAGE, infoData);
  const mark = (fn: () => void) => { fn(); setDirty(true); };
  const setLine = (key: string, patch: Partial<LineDraft>) => mark(() => setLines((ls) => ls.map((l) => (l.key === key ? { ...l, ...patch } : l))));

  const amountInvalid = (raw: string) => (raw.trim() !== "" && !parseAmount(raw).ok ? true : undefined);
  /** On leaving a debit/credit field a readable amount is shown in the consistent grouped form (display only: the payload is rebuilt from the canonical value). Unreadable text is left as typed. */
  const blurAmount = (key: string, side: "debit" | "credit") => {
    const line = lines.find((x) => x.key === key);
    const r = line && line[side].trim() ? parseAmount(line[side]) : null;
    // Assistance facts (no amount is carried): a readable positive amount on one side, or the stable code of what the form itself refuses.
    if (r) emit(() => (!r.ok ? { type: "validationRejected", target: "journal.line-amount", code: problemCode(amountErrorKey(r.error)) } : !isPositiveAmount(r.value) ? { type: "validationRejected", target: "journal.line-amount", code: "amount_not_positive" } : { type: "fieldCommitted", target: "journal.line-amount", code: side }));
    if (r?.ok && formatAmount(r.value, { minFraction: 0 }) !== line![side]) setLines((ls) => ls.map((x) => (x.key === key ? { ...x, [side]: formatAmount(r.value, { minFraction: 0 }) } : x)));
  };

  async function save(e?: FormEvent) {
    setTab("editor");
    e?.preventDefault();
    if (!formOk) {
      emit(() => ({ type: "validationRejected", target: "journal.save-draft", code: !date ? "date_missing" : !branchId ? "branch_missing" : lines.length < 2 ? "lines_min_two" : problemCode(problems.find(Boolean) ?? "") }));
      return;
    }
    const input = toInput(date, description, branchId, lines, base, entry ? entry.entry.adjustsId : adjustsId);
    const requestId = nextJournalRequestId();
    const saved = await runner.run(async () => {
      let result: JournalEntry;
      try {
        result = entry ? await auth.api.updateJournalEntry(entry.entry.id, input, entry.entry.revision) : await auth.api.createJournalEntry(input);
      } catch (err) {
        // The server's own answer is the fact (a rejection code or a revision conflict); the error then continues to the unchanged handling.
        const body = failureBody(err);
        if (body) emit(() => ({ ...body, requestId }));
        throw err;
      }
      // Confirmed by the API: only now does the assistant learn of a save (with the new revision).
      emit(() => ({ type: "draftSaveSucceeded", requestId, status: result.entry.status, revision: result.entry.revision }));
      historyActivity.acknowledgeOwnChange(result.entry);
      apply(result);
      return result;
    }, t("jrn.saved"));
    if (saved && !entry) onOpen(saved.entry.id);
  }

  const step = (fn: (e: JournalEntry) => Promise<JournalEntry>, message: string) => entry && runner.run(async () => { const r = await fn(entry); historyActivity.acknowledgeOwnChange(r.entry); apply(r); return r; }, message);

  const retry = useLoadRetry(load, (!id || !!entry) && !loadError);
  if (linked && refused) return <LinkedDocumentUnavailable base={linked.base} />;
  if (loadError) return <ErrorState title={t("jrn.entry")} message={loadError} testId="jrn-load-error" {...retry} />;
  if (id && !entry) return <Loading title={t("jrn.entry")} />;
  const h = entry?.entry;
  // A role-bound stage is decided (approved OR rejected) only by a holder of its role for everything the entry touches: company-wide, or for the entry's branch and every line branch. A cost-center assignment of
  // the role may also cover the entry; only the server can tell (tree and allocations), so the buttons stay when one exists. The server decides in every case.
  const openStage = entry?.plan?.find((s) => s.approved < s.required);
  const touchedBranches = entry ? [entry.entry.branchId, ...entry.lines.map((l) => l.branchId)].filter((b): b is string => !!b) : [];
  const stageRoleMissing = !!openStage?.roleId && !(touchedBranches.every((b) => auth.hasRoleOnBranch(openStage.roleId!, b)) || auth.hasRoleOnCostCenter(openStage.roleId));
  // QA-S03: why an unbalanced entry cannot be submitted or posted, with the exact difference (scaled integers, display only; the server stays authoritative). Typed sums are used while the form
  // has edits or is new (single base currency only: with foreign currencies the base balance is the server's), the server's own base totals otherwise. Saving a draft stays allowed.
  const typedBase = base ? sums.get(base) : undefined;
  const typedActive = (!entry || dirty) && sums.size === 1 && !!typedBase && (Number(typedBase.debit) > 0 || Number(typedBase.credit) > 0);
  const typedDiff = typedActive && typedBase ? sumDifference(typedBase.debit, typedBase.credit) : null;
  const serverDiff = entry && !dirty && !entry.balanced && (status === "draft" || status === "pending_approval" || status === "approved") ? sumDifference(entry.baseDebitTotal, entry.baseCreditTotal) : null;
  const shownDiff = typedDiff && !typedDiff.zero ? typedDiff : serverDiff && !serverDiff.zero ? serverDiff : null;
  const unbalancedWhy = shownDiff ? { text: money(shownDiff.text, base), currency: h?.baseCurrency ?? base ?? "" } : null;
  const lineView = (l: LineDraft, i: number) => {
    const acc = accountById.get(l.accountId);
    const foreign = l.currency && l.currency !== base;
    return (
      <tr key={l.key} data-testid={`jrn-line-${i}`}>
        <th scope="row" className="jrn-col-no" aria-label={`${t("jrn.line_no")} ${i + 1}`}>
          <span className="jrn-line-no" aria-hidden="true">{i + 1}</span>
          {editable && <button type="button" className="ghost jrn-remove" aria-label={t("jrn.remove_line_n", { n: String(i + 1) })} title={t("jrn.remove_line")} disabled={lines.length <= 2} onClick={() => mark(() => setLines((ls) => ls.filter((x) => x.key !== l.key)))}>×</button>}
        </th>
        <td className="jrn-col-acct" data-label={t("jrn.account")} data-field-help="journal.line-account" data-tour={i === 0 ? "journal.line-account" : undefined}>
          {editable ? (
            <Combobox label={t("jrn.account")} value={l.accountId} options={accountOptions} placeholder={t("jrn.choose_account")}
              selectedLabel={acc ? `${acc.code} — ${localName(acc, locale)}` : undefined} testId={`jrn-account-${i}`}
              onChange={(v) => { setLine(l.key, { accountId: v }); if (v) emit(() => ({ type: "fieldCommitted", target: "journal.line-account" })); }} />
          ) : <span>{acc ? `${acc.code} — ${localName(acc, locale)}` : l.accountId}</span>}
        </td>
        <td className="jrn-col-desc" data-label={t("jrn.line_description")} data-field-help="journal.line-description">{editable ? <input aria-label={t("jrn.line_description")} maxLength={500} value={l.description} onChange={(e) => setLine(l.key, { description: e.target.value })} /> : l.description}</td>
        <td className="jrn-col-currency" data-label={t("jrn.currency")}>
          {editable && lookups.currencies.length > 1 ? (
            <select aria-label={t("jrn.currency")} value={l.currency || base || ""} onChange={(e) => setLine(l.key, { currency: e.target.value })}>{lookups.currencies.map((c) => <option key={c} value={c}>{c}</option>)}</select>
          ) : <bdi dir="ltr">{l.currency || base}</bdi>}
        </td>
        <td className="jrn-col-amt num" data-label={t("jrn.debit")} data-field-help="journal.line-debit" data-tour={i === 0 ? "journal.line-debit" : undefined}>{editable ? <input aria-label={t("jrn.debit")} data-calc-label={`${t("jrn.debit")} ${i + 1}`} {...calcInsertField} inputMode="decimal" dir="ltr" value={l.debit} onBlur={() => blurAmount(l.key, "debit")} aria-invalid={amountInvalid(l.debit)} aria-describedby={amountInvalid(l.debit) ? "jrn-problems" : undefined} onChange={(e) => setLine(l.key, { debit: e.target.value, credit: e.target.value ? "" : l.credit })} /> : <bdi dir="ltr">{money(l.debit, l.currency || base)}</bdi>}</td>
        <td className="jrn-col-amt num" data-label={t("jrn.credit")} data-field-help="journal.line-credit" data-tour={i === 0 ? "journal.line-credit" : undefined}>{editable ? <input aria-label={t("jrn.credit")} data-calc-label={`${t("jrn.credit")} ${i + 1}`} {...calcInsertField} inputMode="decimal" dir="ltr" value={l.credit} onBlur={() => blurAmount(l.key, "credit")} aria-invalid={amountInvalid(l.credit)} aria-describedby={amountInvalid(l.credit) ? "jrn-problems" : undefined} onChange={(e) => setLine(l.key, { credit: e.target.value, debit: e.target.value ? "" : l.debit })} /> : <bdi dir="ltr">{money(l.credit, l.currency || base)}</bdi>}</td>
        <td className="jrn-col-branch" data-label={editable && lookups.branches.length > 1 ? t("jrn.branch") : undefined}>
          {editable && lookups.branches.length > 1 ? (
            <select aria-label={t("jrn.branch")} value={l.branchId || branchId} onChange={(e) => setLine(l.key, { branchId: e.target.value })}>{lookups.branches.map((b) => <option key={b.id} value={b.id}>{localName(b, locale)}</option>)}</select>
          ) : null}
        </td>
        {(foreign && editable && can.rateOverride) || l.allocations.length > 0 || (editable && lookups.costCenters.length > 0) ? (
          <td className="line-extra" data-label={t("jrn.extras")}>
            {foreign && editable && can.rateOverride && (
              <div>
                <input aria-label={t("jrn.rate_override")} placeholder={t("jrn.rate_override")} inputMode="decimal" dir="ltr" value={l.rateOverride} onChange={(e) => setLine(l.key, { rateOverride: e.target.value })} />
                {l.rateOverride && <input aria-label={t("jrn.rate_reason")} placeholder={t("jrn.rate_reason")} maxLength={200} value={l.rateReason} onChange={(e) => setLine(l.key, { rateReason: e.target.value })} />}
              </div>
            )}
            {l.allocations.map((a, k) => (
              <div key={k}>
                {editable ? (
                  <select aria-label={t("jrn.cost_center")} value={a.costCenterId} onChange={(e) => setLine(l.key, { allocations: l.allocations.map((x, j) => (j === k ? { ...x, costCenterId: e.target.value } : x)) })}>
                    <option value="">{t("jrn.choose_cost_center")}</option>
                    {lookups.costCenters.map((c) => <option key={c.id} value={c.id}>{c.code} — {localName(c, locale)}</option>)}
                  </select>
                ) : <span>{lookups.costCenters.find((c) => c.id === a.costCenterId)?.code ?? a.costCenterId}</span>}
                {editable ? <input aria-label={t(l.allocMode === "percent" ? "jrn.allocation_percent" : "jrn.allocation_amount")} inputMode="decimal" dir="ltr" value={a.amount} onChange={(e) => setLine(l.key, { allocations: l.allocations.map((x, j) => (j === k ? { ...x, amount: e.target.value } : x)) })} /> : <bdi dir="ltr">{a.amount}</bdi>}
                {editable && <button type="button" className="ghost" onClick={() => setLine(l.key, { allocations: l.allocations.filter((_, j) => j !== k) })}>{t("jrn.remove_allocation")}</button>}
              </div>
            ))}
            {editable && lookups.costCenters.length > 0 && <button type="button" className="ghost" onClick={() => setLine(l.key, { allocations: [...l.allocations, { costCenterId: "", amount: "" }] })}>{t("jrn.add_allocation")}</button>}
            {editable && l.allocations.length > 0 && (
              <select aria-label={t("jrn.alloc_mode")} value={l.allocMode} onChange={(e) => setLine(l.key, { allocMode: e.target.value as "amount" | "percent", allocations: l.allocations.map((x) => ({ ...x, amount: "" })) })}>
                <option value="amount">{t("jrn.alloc_mode_amount")}</option>
                <option value="percent">{t("jrn.alloc_mode_percent")}</option>
              </select>
            )}
          </td>
        ) : <td />}
      </tr>
    );
  };

  const linesEditor = (
    <Card title={t("jrn.lines")} className="jrn-card-lines" actions={editable ? <button type="button" data-tour="journal.add-line" onClick={() => mark(() => setLines((ls) => [...ls, blankLine(base ?? "", branchId)]))}>{t("jrn.add_line")}</button> : undefined}>
      <DataTable testId="jrn-lines" className="jrn-grid" wrapClassName="jrn-grid-wrap" tour="journal.lines" label={t("jrn.lines")} density="compact" stickyHeader={false} columns={[
        { key: "no", header: t("jrn.line_no"), className: "jrn-col-no" }, { key: "account", header: t("jrn.account"), className: "jrn-col-acct" }, { key: "description", header: t("jrn.line_description"), className: "jrn-col-desc" }, { key: "currency", header: t("jrn.currency"), className: "jrn-col-currency" },
        { key: "debit", header: t("jrn.debit"), numeric: true, className: "jrn-col-amt" }, { key: "credit", header: t("jrn.credit"), numeric: true, className: "jrn-col-amt" }, { key: "branch", header: t("jrn.branch"), className: "jrn-col-branch" }, { key: "extras", header: t("jrn.extras") },
      ]} footer={[...sums.entries()].map(([cur, s]) => (
        <tr key={cur} data-testid={`jrn-total-${cur}`}><th scope="row" colSpan={4}>{t("jrn.total")} <bdi dir="ltr">{cur}</bdi></th><td className="num" data-label={t("jrn.debit")}><bdi dir="ltr">{money(s.debit, cur)}</bdi></td><td className="num" data-label={t("jrn.credit")}><bdi dir="ltr">{money(s.credit, cur)}</bdi></td><td colSpan={2} /></tr>
      ))}>
        {lines.map(lineView)}
      </DataTable>
      {Object.entries(runner.fields).filter(([k]) => k.startsWith("lines")).map(([k, v]) => <p key={k} className="field-error">{k}: {v}</p>)}
      {editable && (
        <div className="jrn-metrics" data-testid="jrn-metrics" data-tour="journal.difference">
          {[...sums.entries()].map(([cur, s]) => {
            const diff = sumDifference(s.debit, s.credit);
            return (
              <span key={cur} className="jrn-metric" data-testid={`jrn-diff-${cur}`}>
                {(sums.size > 1 || cur !== base) && <bdi dir="ltr">{cur}</bdi>}{t("jrn.difference")}: <b><bdi dir="ltr" className="money">{money(diff.text, cur)}</bdi></b>
                {sums.size === 1 && cur === base && (Number(s.debit) > 0 || Number(s.credit) > 0) && <span className={`chip ${diff.zero ? "chip-ok" : "chip-warn"}`} data-testid="jrn-diff-chip">{diff.zero ? t("jrn.diff_equal") : t("jrn.diff_unequal")}</span>}
              </span>
            );
          })}
        </div>
      )}
      {entry && (
        <p data-testid="jrn-balance" data-tour="journal.balance" className={entry.balanced ? "hint" : "field-error"}>
          {entry.balanced ? t("jrn.balanced") : t("jrn.unbalanced")} — {t("jrn.base_totals")}: <bdi dir="ltr" className="money">{money(entry.baseDebitTotal, h?.baseCurrency)}</bdi> / <bdi dir="ltr" className="money">{money(entry.baseCreditTotal, h?.baseCurrency)}</bdi> <bdi dir="ltr">{h?.baseCurrency}</bdi>
        </p>
      )}
      {unbalancedWhy && <p className="field-error" role="status" data-testid="jrn-unbalanced-why">{t("u19acct.unbalanced_why", { difference: unbalancedWhy.text, currency: unbalancedWhy.currency })}</p>}
      {editable && problems.some(Boolean) && <p className="hint" id="jrn-problems" data-testid="jrn-problems">{t(problems.find(Boolean)!)}</p>}
      {entry && h && status === "pending_approval" && can.approve && stageRoleMissing && <p className="hint" data-testid="jrn-stage-role-missing">{t("jrn.stage_role_missing")}</p>}
    </Card>
  );

  return (
    <>
      <PageHeader title={h ? `${t("jrn.entry")} ${h.number ?? t("jrn.no_number")}` : adjustsId ? t("u19acct.adjust_new_title") : t("jrn.new")} description={h ? t(`jrn.status.${h.status}`) : t("jrn.new_hint")} actions={<button type="button" onClick={onBack}>{t("jrn.back")}</button>} />
      {lookups.accountsDenied && <Banner kind="warning" testId="jrn-no-accounts">{t("jrn.accounts_denied")}</Banner>}
      {h?.type === "reversal" && <Banner kind="info">{t("jrn.is_reversal")}</Banner>}
      {h?.type === "adjusting" && <Banner kind="info">{t("jrn.is_adjusting")}</Banner>}
      {originalId && (
        <Card title={t("u19acct.adjust_original")} className="jrn-card-original">
          <div data-testid="jrn-original" aria-busy={original === null}>
            {original === null ? <p className="hint">{t("loading")}</p> : original === "unavailable" ? <p className="hint" data-testid="jrn-original-unavailable">{t("u19acct.adjust_original_unavailable")}</p> : (
              <>
                <p>
                  <RowAction onClick={() => guard(() => onOpen(original.entry.id))} data-testid="jrn-original-link">{t("jrn.entry")} <bdi dir="ltr">{original.entry.number ?? t("jrn.no_number")}</bdi></RowAction>
                  {" — "}{journalStatusLabel(t, original.entry.status)}
                </p>
                <p className="hint">{t("jrn.date")}: <bdi dir="ltr">{original.entry.entryDate}</bdi> — {t("jrn.description")}: {original.entry.description || "—"} — {t("jrn.base_total")}: <bdi dir="ltr">{money(original.entry.baseTotal, original.entry.baseCurrency)}</bdi> <bdi dir="ltr">{original.entry.baseCurrency}</bdi> — {t("u19acct.adjust_source")}: {t(original.entry.source === "automatic" ? "u19acct.adjust_source_automatic" : "u19acct.adjust_source_manual")}</p>
              </>
            )}
            {!entry && <p className="hint">{t("u19acct.adjust_note")}</p>}
          </div>
        </Card>
      )}
      {h && h.status === "pending_approval" && entry && <Banner kind="info" testId="jrn-pending">{t("jrn.pending_note").replace("{n}", String(entry.requiredApprovals))}</Banner>}
      {h && h.status === "pending_approval" && entry?.plan && entry.plan.length > 1 && (
        <Card title={t("jrn.plan")}>
          <ol data-testid="jrn-plan">
            {entry.plan.map((s, i) => {
              const done = s.approved >= s.required;
              const open = !done && entry.plan!.slice(0, i).every((x) => x.approved >= x.required);
              return <li key={s.stage} data-testid={`jrn-plan-${s.stage}`}>{t("jrn.plan_stage", { n: String(s.stage) })}: <bdi dir="ltr">{s.approved}/{s.required}</bdi> — {done ? t("jrn.plan_done") : open ? t("jrn.plan_open") : t("jrn.plan_waiting")}</li>;
            })}
          </ol>
        </Card>
      )}
      <form onSubmit={save} noValidate data-testid="jrn-form">
        <RecordHead label={t("jrn.header")} className="jrn-card-header" actions={<span className={`chip ${STATUS_CHIP[status ?? "draft"]}`} data-testid="jrn-status-chip">{t(`jrn.status.${status ?? "draft"}`)}</span>}>
          <fieldset className="jrn-head-fields field-row" disabled={!editable || runner.busy}>
            <Field id="jrn-date" size="S" tour="journal.date" fieldHelp="journal.date" label={t("jrn.date")} required error={runner.fields.entryDate}>{(a) => <input {...a} type="date" value={date} onChange={(e) => { setDateTouched(true); mark(() => setDate(e.target.value)); if (e.target.value) emit(() => ({ type: "fieldCommitted", target: "journal.date" })); }} />}</Field>
            <Field id="jrn-branch" size="M" fieldHelp="journal.branch" label={t("jrn.branch")} required error={runner.fields.branchId}>
              {(a) => <select {...a} value={branchId} onChange={(e) => mark(() => setBranchId(e.target.value))}>{lookups.branches.map((b) => <option key={b.id} value={b.id}>{localName(b, locale)}</option>)}</select>}
            </Field>
            <Field id="jrn-desc" size="Fluid" tour="journal.description" fieldHelp="journal.description" label={t("jrn.description")} error={runner.fields.description}>{(a) => <input {...a} maxLength={500} value={description} onChange={(e) => { setDescTouched(true); mark(() => setDescription(e.target.value)); }} onBlur={(e) => emit(() => ({ type: "fieldCommitted", target: "journal.description", code: e.target.value.trim() ? "filled" : "empty" }))} />}</Field>
          </fieldset>
        </RecordHead>
        {h ? <Tabs label={t("jrn.entry")} value={tab} onChange={setTab} testId="jrn-tabs" initialFocus={linked ? "history" : undefined} tabs={[
          { id: "editor", label: t("nc.editor"), dirty, content: linesEditor },
          { id: "history", label: t("jrn.history"), activityLabel: historyActivity.label, content: <>
            <DocumentActivity source="journal" id={h.id} revision={h.revision} active={tab === "history"} />
            {entry && entry.approvals.length > 0 && (
              <Card title={t("jrn.approvals")}>
                <p className="hint">{t("history.time_note", { zone: format.timeZone ?? "UTC" })}</p>
                <ul data-testid="jrn-approvals">{entry.approvals.map((a) => <li key={a.id}>{a.approved ? t("jrn.approved_by") : t("jrn.rejected_by")} <UserName id={a.approver} names={userNames} /> — r{a.documentRevision} — <bdi dir="ltr">{formatDateTime(a.decidedAtUtc, format)}</bdi>{a.comment ? ` — ${a.comment}` : ""}</li>)}</ul>
              </Card>
            )}
            {entry && (
              <Card title={t("jrn.history")}>
                <p className="hint" data-testid="time-zone-note">{t("history.time_note", { zone: format.timeZone ?? "UTC" })}</p>
                <ul data-testid="jrn-events">{entry.events.map((ev) => <li key={ev.id}>{t(`jrn.event.${ev.kind}`)} — <UserName id={ev.actor} names={userNames} /> — <bdi dir="ltr">{formatDateTime(ev.atUtc, format)}</bdi>{ev.detail ? ` — ${journalEventDetail(ev.kind, ev.detail, t, tp)}` : ""}</li>)}</ul>
              </Card>
            )}
          </> },
        ]} /> : linesEditor}
        {runner.error && <Banner kind="error" testId="jrn-error">{runner.error}</Banner>}
        {runner.conflict && <Banner kind="warning" testId="jrn-conflict">{t("common.conflict")}</Banner>}
        {runner.notice && <Banner kind="success" testId="jrn-notice">{runner.notice}</Banner>}
        <div className="actions jrn-actions" ref={barRef}>
          {editable && <button type="submit" className="primary" data-tour="journal.save-draft" data-field-help="journal.save-draft" disabled={!formOk || runner.busy}>{t("jrn.save_draft")}</button>}
          {entry && h && can.create && status === "draft" && !dirty && <button type="button" className="primary" data-tour="journal.submit" disabled={runner.busy} onClick={() => void step((e) => auth.api.submitJournalEntry(e.entry.id, e.entry.revision), t("jrn.submitted"))}>{t("jrn.submit")}</button>}
          {entry && h && (status === "pending_approval" || status === "approved") && can.create && <button type="button" disabled={runner.busy} onClick={() => void step((e) => auth.api.withdrawJournalEntry(e.entry.id, e.entry.revision), t("jrn.withdrawn"))}>{t("jrn.withdraw")}</button>}
          {entry && h && status === "pending_approval" && can.approve && !stageRoleMissing && <><button type="button" className="primary" disabled={runner.busy} onClick={() => setPrompt("approve")}>{t("jrn.approve")}</button><button type="button" disabled={runner.busy} onClick={() => setPrompt("reject")}>{t("jrn.reject")}</button></>}
          {entry && h && status === "approved" && can.post && <button type="button" className="primary" data-tour="journal.post" disabled={runner.busy} onClick={() => void step((e) => auth.api.postJournalEntry(e.entry.id, e.entry.revision), t("jrn.posted"))}>{t("jrn.post")}</button>}
          {entry && h && status === "posted" && h.type !== "reversal" && can.reverse && <button type="button" disabled={runner.busy} onClick={() => setPrompt("reverse")}>{t("jrn.reverse")}</button>}
          {entry && h && (status === "posted" || status === "reversed") && can.create && <button type="button" onClick={() => onOpen(`adjust:${h.id}`)}>{t("jrn.adjust")}</button>}
          {entry && h && (status === "draft" || status === "pending_approval" || status === "approved") && can.create && <button type="button" className="danger" disabled={runner.busy} onClick={() => void step((e) => auth.api.cancelJournalEntry(e.entry.id, e.entry.revision), t("jrn.cancelled"))}>{t("jrn.cancel_entry")}</button>}
        </div>
      </form>
      {prompt === "reverse" && entry && <JournalReverseDialog entry={entry} accountLabel={(id) => { const a = accountById.get(id); return a ? `${a.code} — ${localName(a, locale)}` : t("u19acct.account_unknown"); }} money={money} onCancel={() => setPrompt(null)}
        onConfirm={(v) => { setPrompt(null); void runner.run(async () => { const r = await auth.api.reverseJournalEntry(entry.entry.id, v, null, entry.entry.revision); onOpen(r.entry.id); return r; }, t("jrn.reversal_drafted")); }} />}
      {prompt === "approve" && entry && <Prompt title={t("jrn.approve")} label={t("jrn.comment_optional")} confirm={t("jrn.approve")} required={false} kind="text" onCancel={() => setPrompt(null)}
        onConfirm={(v) => { setPrompt(null); void step((e) => auth.api.decideJournalEntry(e.entry.id, true, v || null, e.entry.revision), t("jrn.decision_recorded")); }} />}
      {prompt === "reject" && entry && <Prompt title={t("jrn.reject")} label={t("jrn.reject_reason")} confirm={t("jrn.reject")} required kind="text" onCancel={() => setPrompt(null)}
        onConfirm={(v) => { setPrompt(null); void step((e) => auth.api.decideJournalEntry(e.entry.id, false, v, e.entry.revision), t("jrn.decision_recorded")); }} />}

    </>
  );
}

/** Presentation-only column model of the journal list (W1-S3): number, status, base total and the open action are required; date, description and type are optional. */
const LIST_COLUMNS: ColumnDef[] = [{ key: "number", required: true }, { key: "date" }, { key: "description" }, { key: "type" }, { key: "status", required: true }, { key: "base_total", required: true }];
const LIST_COLUMN_LABEL: Record<string, string> = { number: "jrn.number", date: "jrn.date", description: "jrn.description", type: "jrn.type", status: "common.status", base_total: "jrn.base_total" };

type JournalFilters = { status: "" | JournalStatus; from: string; to: string; text: string };
const EMPTY_FILTERS: JournalFilters = { status: "", from: "", to: "", text: "" };
export function JournalPage() {
  const linked = useDocumentRoute();
  const { t } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const { guard } = useUnsaved();
  const { format } = useDisplayFormat(); // numerals and money precision of the base total (display only)
  const [list, setList] = useState<JournalListResponse | null>(null);
  const [lookups, setLookups] = useState<Lookups | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [filters, setFilters] = useState<JournalFilters>(EMPTY_FILTERS);
  const [applied, setApplied] = useState(filters);
  const pager = usePagination([applied]);
  const begin = useLatestRequest();
  const cols = useColumnVisibility("journal.list", LIST_COLUMNS);
  const [screen, setScreen] = useState<{ kind: "list" } | { kind: "entry"; id: string | null; adjustsId: string | null }>(() => {
    if (linked) return { kind: "entry", id: linked.id, adjustsId: null };
    // a drill-down from a report opens its entry straight away (the server still decides whether the caller may see it)
    try { const id = sessionStorage.getItem(OPEN_JOURNAL_KEY); if (id) { sessionStorage.removeItem(OPEN_JOURNAL_KEY); return { kind: "entry", id, adjustsId: null }; } } catch { /* list */ }
    return { kind: "list" };
  });

  const load = useCallback(async () => {
    const live = begin();
    try {
      const r = await auth.api.listJournal({ status: applied.status || undefined, from: applied.from || undefined, to: applied.to || undefined, text: applied.text || undefined, offset: pager.offset, limit: pager.limit });
      requireTotal(r.total);
      if (!live()) return;
      setList(r); setLoadError(null);
    } catch (e) { if (!live()) return; if (!auth.handleError(e)) setLoadError(errorText(tRef.current, e, "jrn.error.")); }
  }, [auth.api, auth.handleError, begin, applied, pager.offset, pager.limit]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); }, [load]);
  useEffect(() => {
    void (async () => {
      let accounts: Account[] = []; let denied = false; let currencies: string[] = []; let minorUnits: Record<string, number | null> = {}; let baseCurrency: string | null = null; let branches: Branch[] = []; let costCenters: AllocatableCostCenter[] = [];
      try { accounts = (await auth.api.listAccounts()).accounts; } catch { denied = true; }
      try { const c = await auth.api.getCurrencies(); currencies = c.currencies.filter((x) => x.enabled).map((x) => x.code); minorUnits = Object.fromEntries(c.currencies.map((x) => [x.code, x.minorUnits])); baseCurrency = c.baseCurrency; } catch { /* no permission: base currency lines only */ }
      try { branches = (await auth.api.listBranches()).branches.filter((b) => b.isActive); } catch { /* none */ }
      try { costCenters = (await auth.api.listAllocatableCostCenters()).costCenters; } catch { /* no permission */ }
      setLookups({ accounts, accountsDenied: denied, currencies, minorUnits, baseCurrency, branches, costCenters });
    })();
  }, [auth.api]);

  const retry = useLoadRetry(load, !!list && !!lookups && !loadError);
  useScreenRefresh(load, screen.kind === "list");   // R5-3b: the command "Refresh this list" runs this screen's own reload while the list (not an editor) is shown
  const openNew = () => setScreen({ kind: "entry", id: null, adjustsId: null });
  useScreenCreate(openNew, !!(screen.kind === "list" && !loadError && lookups && list?.can.create));
  if (loadError) return <ErrorState title={t("jrn.title")} message={loadError} testId="jrn-load-error" {...retry} />;
  if (!list || !lookups) return <Loading title={t("jrn.title")} />;

  if (screen.kind === "entry") {
    return <EntryScreen key={`${screen.id}-${screen.adjustsId}`} id={screen.id} adjustsId={screen.adjustsId} lookups={lookups} can={list.can}
      onBack={() => guard(() => { if (linked) navigate(linked.base); else { setScreen({ kind: "list" }); void load(); } })}
      onOpen={(id) => { void load(); setScreen(id.startsWith("adjust:") ? { kind: "entry", id: null, adjustsId: id.slice(7) } : { kind: "entry", id, adjustsId: null }); }} />;
  }
  const nameOf = (h: JournalHeader) => h.description ?? "";
  const listTotal = requireTotal(list.total); // the server total of the filter (permission-scoped), validated when the page was loaded
  const summaryParts: ReactNode[] = [applied.status ? t(`jrn.status.${applied.status}`) : "", applied.from || applied.to ? isolatedRange(`${applied.from || "…"} .. ${applied.to || "…"}`) : "", applied.text].filter(Boolean);
  const summary: ReactNode = summaryParts.length ? summaryParts.map((x, i) => <Fragment key={i}>{i > 0 && " · "}{x}</Fragment>) : t("common.all");
  return (
    <>
      <PageHeader title={t("jrn.title")} description={t("jrn.subtitle")} actions={list.can.create ? <button type="button" className="primary" data-tour="journal.new" onClick={openNew}>{t("jrn.new")}</button> : undefined} />
      <Card>
        <form className="filters" onSubmit={(e) => { e.preventDefault(); setApplied(filters); }} data-testid="jrn-filter-form">
          <ListToolbar pager={pager} testId="jrn-toolbar" dirty={JSON.stringify(filters) !== JSON.stringify(EMPTY_FILTERS) || JSON.stringify(applied) !== JSON.stringify(EMPTY_FILTERS)} onClear={() => { setFilters(EMPTY_FILTERS); setApplied(EMPTY_FILTERS); }}
            filters={{ persistId: "journal.list", summary, actions: <button type="submit">{t("jrn.apply_filters")}</button>, children: <>
          <Field id="jf-status" size="M" label={t("jrn.filter_status")}>
            {(a) => <select {...a} value={filters.status} onChange={(e) => setFilters({ ...filters, status: e.target.value as "" | JournalStatus })}><option value="">{t("common.all")}</option>{STATUSES.map((s) => <option key={s} value={s}>{t(`jrn.status.${s}`)}</option>)}</select>}
          </Field>
          <Field id="jf-from" size="S" label={t("jrn.filter_from")}>{(a) => <input {...a} type="date" value={filters.from} onChange={(e) => setFilters({ ...filters, from: e.target.value })} />}</Field>
          <Field id="jf-to" size="S" label={t("jrn.filter_to")}>{(a) => <input {...a} type="date" value={filters.to} onChange={(e) => setFilters({ ...filters, to: e.target.value })} />}</Field>
          <Field id="jf-text" size="L" label={t("jrn.filter_text")}>{(a) => <input {...a} value={filters.text} onChange={(e) => setFilters({ ...filters, text: e.target.value })} />}</Field>
          </> }} />
        </form>
      </Card>
      <Card>
        {listTotal === 0 ? <p data-testid="jrn-empty">{t("jrn.empty")}</p> : (
          <>
          <div className="table-toolbar"><ColumnChooser visibility={cols} labelOf={(k) => t(LIST_COLUMN_LABEL[k] ?? k)} testId="jrn-columns" /></div>
          <TableViewport label={t("jrn.title")}><table className="data-table" data-testid="jrn-table">
            <thead><tr>{cols.isVisible("number") && <th>{t("jrn.number")}</th>}{cols.isVisible("date") && <th>{t("jrn.date")}</th>}{cols.isVisible("description") && <th>{t("jrn.description")}</th>}{cols.isVisible("type") && <th>{t("jrn.type")}</th>}<th>{t("common.status")}</th><th className="nowrap">{t("jrn.base_total")}</th><th /></tr></thead>
            <tbody>
              {list.entries.map((h) => (
                <tr key={h.id} data-testid={`jrn-row-${h.id}`}>
                  <td className="nowrap jrn-col-number">{h.number ? <bdi dir="ltr">{h.number}</bdi> : <><span aria-hidden="true" className="jrn-dash">—</span><span className="visually-hidden">{t("jrn.no_number")}</span></>}</td>{cols.isVisible("date") && <td className="nowrap"><bdi dir="ltr">{h.entryDate}</bdi></td>}{cols.isVisible("description") && <td>{nameOf(h)}</td>}{cols.isVisible("type") && <td className="nowrap jrn-col-type">{t(`jrn.type_${h.type}`)}</td>}
                  <td><span className={`chip ${STATUS_CHIP[h.status]}`}>{t(`jrn.status.${h.status}`)}</span></td>
                  <td className="nowrap"><bdi dir="ltr" className="money">{formatMoneyText(h.baseTotal, format, { code: h.baseCurrency, minorUnits: lookups?.minorUnits[h.baseCurrency] })} {h.baseCurrency}</bdi></td>
                  <td><RowAction onClick={() => setScreen({ kind: "entry", id: h.id, adjustsId: null })}>{t("jrn.open")}</RowAction></td>
                </tr>
              ))}
            </tbody>
          </table></TableViewport>
          </>
        )}
        <Pagination pager={pager} total={listTotal} />
      </Card>
    </>
  );
}

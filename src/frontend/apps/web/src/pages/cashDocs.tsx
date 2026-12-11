import type { CashAccount, CashDocEvent, CashDocStatus, WarehouseBranchRef } from "@hasm/api-client";
import { TableViewport, useI18n } from "@hasm/ui";
import { useEffect, useMemo, useRef, useState } from "react";
import { useAuth } from "../auth";
import { ConfirmDialog, Field } from "../components";
import { formatDate, formatDateTime, formatMoneyText, type DecimalInput, type DisplayFormat } from "../format";
import { branchName } from "./Branches";
import { cashAccountName } from "./CashAccounts";

/**
 * Shared pieces of the cash voucher and cash transfer screens (Phase 3.14 slice S4a). ONE implementation for the Web app and the Windows Desktop app. Both screens only edit drafts and call the workflow of
 * the server: the server (RBAC by branch, validation, optimistic concurrency, PostgreSQL guards) decides everything again. Nothing here approves, numbers or posts: the only states are draft, submitted and cancelled (D-214).
 */
export const newKey = () => (typeof crypto !== "undefined" && "randomUUID" in crypto ? crypto.randomUUID() : `k-${Date.now()}-${Math.random().toString(16).slice(2)}`);
export const shortId = (id: string) => id.slice(0, 8);
export const blankToNull = (s: string) => (s.trim() ? s.trim() : null);
export const DATE_SHAPE = /^\d{4}-\d{2}-\d{2}$/;
export const todayIso = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`; };

/** A date-only value in the company date format and numerals (noon UTC, so no time zone can move the day). */
export const showDate = (iso: string, f: DisplayFormat) => formatDate(`${iso}T12:00:00Z`, { ...f, timeZone: "UTC" });
/** A cash amount in the minor units of ITS currency (configured `minorUnits` when the currencies were readable, else the ISO table), then the code; the number and the code are separate left-to-right isolates (central number policy). */
export const showMoney = (amount: DecimalInput, currency: string, f: DisplayFormat, lookups: Pick<CashLookups, "minorUnits">) => (
  <><bdi dir="ltr">{formatMoneyText(amount, f, { code: currency, minorUnits: lookups.minorUnits[currency] })}</bdi> <bdi dir="ltr">{currency}</bdi></>
);

export interface CashLookups {
  accounts: CashAccount[];
  branches: WarehouseBranchRef[];
  /** Decimals of the base currency (2 when the caller may not read the currencies). */
  minor: number;
  /** Configured minor units by currency code (empty when the caller may not read the currencies: the ISO table applies). */
  minorUnits: Record<string, number>;
  denied: boolean;
}

/** Loads the cash and bank accounts (the caller needs the account view permission, otherwise `denied`) and the decimals of the base currency. Display and pickers only; the server validates every choice. */
export function useCashLookups(): CashLookups | null {
  const auth = useAuth();
  const [state, setState] = useState<CashLookups | null>(null);
  useEffect(() => {
    let live = true;
    (async () => {
      let accounts: CashAccount[] = []; let branches: WarehouseBranchRef[] = []; let denied = false; let minor = 2; const minorUnits: Record<string, number> = {};
      try { const r = await auth.api.listCashAccounts(); accounts = r.accounts; branches = r.branches; } catch (e) { if (auth.handleError(e)) return; denied = true; }
      if (auth.can("company.currencies.view")) {
        try { const c = await auth.api.getCurrencies(); minor = c.currencies.find((x) => x.isBase)?.minorUnits ?? 2; for (const x of c.currencies) if (x.minorUnits !== null) minorUnits[x.code] = x.minorUnits; } catch (e) { if (auth.handleError(e)) return; }
      }
      if (live) setState({ accounts, branches, minor, minorUnits, denied });
    })();
    return () => { live = false; };
  }, [auth.api, auth.handleError, auth.can]);
  return state;
}

export function useCashLabels(lookups: CashLookups | null) {
  const { t, locale } = useI18n();
  return useMemo(() => {
    const byId = new Map((lookups?.accounts ?? []).map((a) => [a.id, a]));
    const branchById = new Map((lookups?.branches ?? []).map((b) => [b.id, b]));
    return {
      account: (id: string) => { const a = byId.get(id); return a ? `${a.code} — ${cashAccountName(a, locale)}` : `${t("cashd.unknown_account")} (${shortId(id)})`; },
      branch: (id: string) => { const b = branchById.get(id); return b ? `${b.code} — ${branchName(b, locale)}` : t("cashd.unknown_branch"); },
    };
  }, [lookups, locale, t]);
}

export function StatusChip({ status }: { status: CashDocStatus }) {
  const { t } = useI18n();
  return <span className={`chip ${status === "submitted" ? "chip-ok" : status === "cancelled" ? "chip-off" : ""}`} data-status={status}>{t(`cashd.status.${status}`)}</span>;
}

/** The append-only history of a document: who did what and when, and the reason of a cancellation. The actor is shown by a short id (the screen has no user directory). */
export function EventsTable({ events, format }: { events: CashDocEvent[]; format: DisplayFormat }) {
  const { t } = useI18n();
  return (
    <TableViewport label={t("cashd.history")}>
      <table className="data-table" data-testid="cashd-history">
        <caption className="visually-hidden">{t("cashd.history")}</caption>
        <thead><tr><th scope="col">{t("cashd.history.at")}</th><th scope="col">{t("cashd.history.event")}</th><th scope="col">{t("cashd.history.change")}</th><th scope="col">{t("cashd.history.by")}</th><th scope="col">{t("cashd.history.reason")}</th></tr></thead>
        <tbody>
          {events.length === 0 && <tr><td colSpan={5}>{t("cashd.history_none")}</td></tr>}
          {events.map((e) => (
            <tr key={`${e.revision}-${e.kind}`}>
              <td><bdi dir="ltr">{formatDateTime(e.atUtc, format)}</bdi></td>
              <td>{t(`cashd.event.${e.kind}`)}</td>
              <td>{e.fromStatus ? `${t(`cashd.status.${e.fromStatus}`)} → ` : ""}{t(`cashd.status.${e.toStatus}`)}</td>
              <td><bdi dir="ltr">{shortId(e.actorUserId)}</bdi></td>
              <td>{e.reason ? <bdi>{e.reason}</bdi> : "—"}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </TableViewport>
  );
}

/** The cancellation dialog: a reason is mandatory (the server and PostgreSQL require it too). */
export function CancelDialog({ busy, onConfirm, onClose }: { busy: boolean; onConfirm: (reason: string) => void; onClose: () => void }) {
  const { t } = useI18n();
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  return (
    <ConfirmDialog idPrefix="cd-" title={t("cashd.cancel_title")} message={t("cashd.cancel_message")} confirmLabel={t("cashd.confirm_cancel")} confirmDisabled={busy} onCancel={onClose}
      onConfirm={() => { const text = reason.trim(); if (!text) { setError(t("cashd.reason_required")); return; } onConfirm(text); }}>
      <Field id="cd-reason" size="Fluid" label={t("cashd.reason")} error={error ?? undefined} required>
        {(aria) => <textarea {...aria} value={reason} rows={3} maxLength={500} onChange={(e) => { setReason(e.target.value); setError(null); }} />}
      </Field>
    </ConfirmDialog>
  );
}

/** One idempotency key per payload: it is kept while the payload stays exactly the same (a retry replays the same creation) and rotates as soon as the payload changes, after a success and after a reuse refusal. */
export function useCreateKey() {
  const attempt = useRef({ sig: "", key: newKey() });
  return {
    keyFor(sig: string) { if (attempt.current.sig !== sig) attempt.current = { sig, key: newKey() }; return attempt.current.key; },
    rotate() { attempt.current = { sig: "", key: newKey() }; },
  };
}

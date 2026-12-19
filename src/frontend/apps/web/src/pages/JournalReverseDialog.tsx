import { DataTable, useI18n } from "@hasm/ui";
import { useState, type ReactNode } from "react";
import type { JournalEntry } from "@hasm/api-client";
import { Field } from "../components";
import { useCompanyToday, useFollowCompanyToday } from "../useCompanyToday";

/**
 * QA-037: the confirmation of a journal reversal shows the original entry, the proposed reversal date and a preview of the swapped sides before anything is sent.
 * Display only: the server builds the reversal; this dialog never changes the request (entry id, date, no reason, revision).
 */
export function JournalReverseDialog({ entry, accountLabel, money, onCancel, onConfirm }: {
  entry: JournalEntry;
  accountLabel: (accountId: string) => string;
  money: (v: string, currency: string | null | undefined) => ReactNode;
  onCancel: () => void;
  onConfirm: (date: string) => void;
}) {
  const { t } = useI18n();
  const today = useCompanyToday();
  const [touched, setTouched] = useState(false);
  const [date, setDate] = useState(today);
  useFollowCompanyToday(today, touched, setDate);
  const h = entry.entry;
  const lines = entry.lines;
  return (
    <div className="dialog-backdrop">
      <div role="dialog" aria-modal="true" aria-labelledby="reverse-title" className="dialog" data-testid="jrn-reverse-dialog" onKeyDown={(e) => { if (e.key === "Escape") onCancel(); }}>
        <h2 id="reverse-title">{t("jrn.reverse")}</h2>
        <dl className="detail-list" data-testid="jrn-reverse-original">
          <dt>{t("u19acct.reverse_original")}</dt><dd><bdi dir="ltr">{h.number ?? t("jrn.no_number")}</bdi></dd>
          <dt>{t("jrn.date")}</dt><dd><bdi dir="ltr">{h.entryDate}</bdi></dd>
          <dt>{t("jrn.description")}</dt><dd>{h.description || "—"}</dd>
          <dt>{t("jrn.base_total")}</dt><dd><bdi dir="ltr">{money(h.baseTotal, h.baseCurrency)}</bdi> <bdi dir="ltr">{h.baseCurrency}</bdi></dd>
        </dl>
        <Field id="prompt-value" size="Fluid" label={t("jrn.reverse_date")} required hint={t("u19acct.reverse_date_hint")}>
          {(a) => <input {...a} type="date" value={date} onChange={(e) => { setTouched(true); setDate(e.target.value); }} autoFocus />}
        </Field>
        <p className="hint">{t("u19acct.reverse_preview_title")}</p>
        <DataTable testId="jrn-reverse-preview" label={t("u19acct.reverse_preview_title")} density="compact" stickyHeader={false} columns={[
          { key: "account", header: t("jrn.account") },
          { key: "debit", header: t("u19acct.reverse_debit_after"), numeric: true },
          { key: "credit", header: t("u19acct.reverse_credit_after"), numeric: true },
        ]}>
          {lines.map((l) => (
            <tr key={l.id}>
              <td>{accountLabel(l.accountId)}</td>
              <td className="num"><bdi dir="ltr">{money(l.credit, l.currency)}</bdi></td>
              <td className="num"><bdi dir="ltr">{money(l.debit, l.currency)}</bdi></td>
            </tr>
          ))}
        </DataTable>
        <p className="hint" data-testid="jrn-reverse-note">{t("u19acct.reverse_note")}</p>
        <div className="actions">
          <button type="button" onClick={onCancel}>{t("cancel")}</button>
          <button type="button" className="primary" disabled={!date} onClick={() => onConfirm(date.trim())}>{t("jrn.reverse")}</button>
        </div>
      </div>
    </div>
  );
}

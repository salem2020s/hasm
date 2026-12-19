import { ApiError } from "@hasm/api-client";
import { Combobox, Field, FileInput, useI18n } from "@hasm/ui";
import { useState, type ReactNode } from "react";
import { Banner, PageHeader } from "../../../components";
import { ltr } from "../../Lw16/kit/cells";
import { StatementFormatGuide } from "./StatementFormatGuide";

/**
 * LW-V4 (P-M4-2) bank statement import, Screen A of DS-05 section 1 (tab-less). The server decides everything (access, format, duplicates, counts):
 * the screen sends the raw CSV and shows the answer exactly as given; nothing is computed here. The chosen account and file survive every refusal.
 * Route: POST /api/v1/company/bank-reconciliation/accounts/{id}/statements (docs/api-contracts/bank-reconciliation.md). The transport is injected.
 */
export interface StatementUploadTransport { postCsv<T>(path: string, file: Blob): Promise<{ status: number; body: T }> }
export interface StatementImportBody { importId: string; supplied: number; created: number; accepted: number; duplicates: number; inReview: number }
export interface BankAccountOption { id: string; code?: string; label: string }
export const STATEMENT_MAX_BYTES = 10 * 1024 * 1024;

type Outcome =
  | { kind: "none" }
  | { kind: "created"; body: StatementImportBody }
  | { kind: "duplicates"; body: StatementImportBody }
  | { kind: "error"; status: number; code: string }
  | { kind: "network" };

export interface StatementImportPageProps {
  transport: StatementUploadTransport;
  accounts: readonly BankAccountOption[];
  /** Display-only capability probe (the server still decides). */
  can?: (permission: string) => boolean;
}

export function StatementImportPage({ transport, accounts, can }: StatementImportPageProps) {
  const { t } = useI18n();
  const [accountId, setAccountId] = useState("");
  const [file, setFile] = useState<File | null>(null);
  const [rejections, setRejections] = useState(0);   // changes after a rejected file: the file control is re-created and shows nothing chosen
  const [errors, setErrors] = useState<{ account?: string; file?: string }>({});
  const [notCsv, setNotCsv] = useState(false);
  const [busy, setBusy] = useState(false);
  const [outcome, setOutcome] = useState<Outcome>({ kind: "none" });
  const title = t("lwb1.bankimport.title");

  if (can !== undefined && !can("company.reconciliation.import")) {
    return <section aria-labelledby="page-title" data-testid="bank-import-forbidden"><PageHeader title={title} /><Banner kind="error"><p>{t("lwb1.bankimport.forbidden")}</p></Banner></section>;
  }

  const options = accounts.map((a) => ({ value: a.id, label: a.label, code: a.code }));

  async function submit() {
    const next: { account?: string; file?: string } = {};
    if (!accountId) next.account = t("lwb1.bankimport.required");
    if (!file) next.file = notCsv ? t("lwb1.bankimport.notCsv") : t("lwb1.bankimport.required");
    else if (file.size > STATEMENT_MAX_BYTES) next.file = t("lwb1.bankimport.tooLarge");
    setErrors(next);
    setOutcome({ kind: "none" });
    if (next.account || next.file || !file) return;
    setBusy(true);
    try {
      const res = await transport.postCsv<StatementImportBody>(`/api/v1/company/bank-reconciliation/accounts/${encodeURIComponent(accountId)}/statements`, file);
      setOutcome({ kind: res.status === 200 ? "duplicates" : "created", body: res.body });
    } catch (error) {
      setOutcome(error instanceof ApiError ? { kind: "error", status: error.status, code: error.code } : { kind: "network" });
    } finally {
      setBusy(false);
    }
  }

  return <section aria-labelledby="page-title" data-testid="bank-import">
    <PageHeader title={title} description={t("lwb1.bankimport.description")} />
    <StatementFormatGuide />
    <form aria-label={title} onSubmit={(event) => { event.preventDefault(); if (!busy) void submit(); }} noValidate>
      <div className="field-row">
        <Field id="bank-import-account" size="L" label={t("lwb1.bankimport.account")} required error={errors.account}>
          {(aria) => <Combobox id={aria.id} options={options} value={accountId} onChange={(v) => { setAccountId(v); setErrors((e) => ({ ...e, account: undefined })); }} required invalid={aria["aria-invalid"]} describedBy={aria["aria-describedby"]} placeholder={t("lwb1.bankimport.accountPlaceholder")} testId="bank-import-account-combobox" />}
        </Field>
        <Field id="bank-import-file" size="L" label={t("lwb1.bankimport.file")} required hint={t("lwb1.bankimport.fileHint")} error={errors.file}>
          {(aria) => <FileInput {...aria} accept=".csv,text/csv" resetKey={rejections} chooseLabel={t("lwb1.file.choose")} noFileLabel={t("lwb1.file.none")} onFile={(chosen) => {
            if (chosen && !/\.csv$/i.test(chosen.name) && chosen.type !== "text/csv") { setRejections((n) => n + 1); setFile(null); setNotCsv(true); setErrors((x) => ({ ...x, file: t("lwb1.bankimport.notCsv") })); return; }
            setNotCsv(false); setFile(chosen); setErrors((x) => ({ ...x, file: undefined }));
          }} />}
        </Field>
      </div>
      {file && <p className="hint" data-testid="bank-import-chosen">{t("lwb1.bankimport.chosen")}: <bdi dir="ltr">{file.name}</bdi></p>}
      <div className="actions"><button type="submit" className="primary" disabled={busy} aria-busy={busy}>{busy ? t("lwb1.bankimport.sending") : t("lwb1.bankimport.submit")}</button></div>
    </form>
    <Result outcome={outcome} t={t} />
  </section>;
}

function Result({ outcome, t }: { outcome: Outcome; t: (k: string) => string }): ReactNode {
  if (outcome.kind === "none") return null;
  if (outcome.kind === "network") return <Banner kind="error" testId="bank-import-error"><p>{t("lwb1.bankimport.error.network")}</p></Banner>;
  if (outcome.kind === "created" || outcome.kind === "duplicates") {
    const b = outcome.body;
    const rows: [string, string | number][] = [["importId", b.importId], ["supplied", b.supplied], ["createdCount", b.created], ["accepted", b.accepted], ["duplicatesCount", b.duplicates], ["inReview", b.inReview]];
    return <div data-testid={outcome.kind === "created" ? "bank-import-created" : "bank-import-duplicates"} role="status">
      <Banner kind={outcome.kind === "created" ? "success" : "info"}>
        <p><strong>{t(outcome.kind === "created" ? "lwb1.bankimport.created.title" : "lwb1.bankimport.duplicates.title")}</strong></p>
        {outcome.kind === "duplicates" && <p>{t("lwb1.bankimport.duplicates.body")}</p>}
      </Banner>
      <dl className="details" data-testid="bank-import-summary">{rows.map(([k, v]) => <div key={k}><dt>{t(`lwb1.bankimport.${k}`)}</dt><dd>{ltr(v)}</dd></div>)}</dl>
    </div>;
  }
  const { status, code } = outcome;
  if (status === 403) return <Banner kind="error" testId="bank-import-forbidden-state"><p>{t("lwb1.bankimport.forbidden")}</p></Banner>;
  if (status === 501) {
    const key = `lwb1.bankimport.gated.${code}`;
    return <Banner kind="warning" testId="bank-import-gated-state"><p><strong>{t("lwb1.bankimport.gated.title")}</strong></p><p>{t(key) !== key ? t(key) : t("lwb1.gated.generic")}</p></Banner>;
  }
  const key = `lwb1.bankimport.error.${code}`;
  if (t(key) !== key) return <Banner kind="error" testId="bank-import-error"><p>{t(key)}</p></Banner>;
  return <Banner kind="error" testId="bank-import-error"><p>{t("lwb1.bankimport.error.generic")} {ltr(code)}</p></Banner>;
}

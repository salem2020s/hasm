import { ChevronIcon, useI18n } from "@hasm/ui";
import { useId, useState } from "react";

/**
 * WP-C2-5 (CLEARANCE-C2 section 4 item 1): the inline collapsible "File format" region of the statement import screen. A shared button with `aria-expanded` /
 * `aria-controls` (the DS-00 Disclosure fallback; Q-L39 / QL34-L2: a chevron that turns when open, so it reads as a collapsible region and never as a tab) opens the rules of the canonical CSV as plain text and ONE illustrative example in a `<pre dir="ltr">` block
 * (the values are not business data). No file download, so no filesystem adapter and no Web/Desktop gap. Opening it issues no request; its open or closed state is
 * component state, so it survives a language switch (the locale changes, the component is not remounted). Texts: `lwb1.recon.bankimport.format.*` (WP-C2-4).
 */
export const FORMAT_EXAMPLE = [
  "date,amount,currency,bank_txn_id,reference",
  "2026-01-31,-250.00,USD,TX-0001,Rent January",
  "2026-02-01,1200.00,USD,TX-0002,Customer payment",
].join("\n");
const RULES = ["encoding", "required", "amount", "optional", "refusal"] as const;

export function StatementFormatGuide() {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const bodyId = useId();
  const title = t("lwb1.recon.bankimport.format.title");
  return <div data-testid="bank-import-format">
    <button type="button" className="ghost disclosure-toggle" aria-expanded={open} aria-controls={bodyId} onClick={() => setOpen((v) => !v)} data-testid="bank-import-format-toggle"><span className="disclosure-chevron" aria-hidden="true"><ChevronIcon /></span>{title}</button>
    <div id={bodyId} hidden={!open} role="region" aria-label={title} data-testid="bank-import-format-body">
      <h3>{t("lwb1.recon.bankimport.format.rules")}</h3>
      <ul>{RULES.map((r) => <li key={r}>{t(`lwb1.recon.bankimport.format.rule.${r}`)}</li>)}</ul>
      <h3>{t("lwb1.recon.bankimport.format.example")}</h3>
      <pre dir="ltr" lang="en" tabIndex={0} aria-label={t("lwb1.recon.bankimport.format.example")} data-testid="bank-import-format-example">{FORMAT_EXAMPLE}</pre>
    </div>
  </div>;
}

import type { Account, CashDocStatus, JournalEntry } from "@hasm/api-client";

/** Page ids are the stable Learning Mode ids (`learning/registry.ts`), so route renames do not orphan a provider. */
export const JOURNAL_PAGE = "accounting.journal";
export const ACCOUNTS_PAGE = "company.chart-of-accounts";
export const VOUCHERS_PAGE = "accounting.cash-vouchers";

/** What the journal entry screen publishes: the entry as the server returned it (null for a new entry) and the totals of the lines as typed (the screen's own sums). */
export interface JournalInfo {
  entry: JournalEntry | null;
  baseCurrency: string | null;
  entryDate: string;
  /** Configured minor units per currency code (API company currencies), for the display precision of the amounts; the ISO table applies for a currency not listed. */
  minorUnits?: Record<string, number | null>;
  /** Totals of the typed lines, per currency, exactly as the screen's footer shows them (draft figures: not a posted balance). */
  draftTotals: { currency: string; debit: string; credit: string }[];
}
/** What the chart of accounts screen publishes: the account the user opened (as the server returned it) and its parent from the same list. */
export interface AccountInfo { account: Account; parent: Account | null }
/** Only status and currency already shown in the open voucher. */
export interface VoucherInfo { status: CashDocStatus; currency: string }

/**
 * Provider registry keyed by page id. A provider declares the permission the page itself requires (`anyScope`: a grant in any scope is enough, as for the
 * page); without it the panel renders nothing for the page and no request is made. Sections inside a provider may need further permissions (declared there).
 */
export interface InfoProviderDef { pageId: string; permission: string; anyScope?: boolean; titleKey: string; emptyKey: string }
export const PROVIDERS: readonly InfoProviderDef[] = [
  { pageId: JOURNAL_PAGE, permission: "company.journal.view", anyScope: true, titleKey: "info.journal.title", emptyKey: "info.journal.empty" },
  { pageId: ACCOUNTS_PAGE, permission: "company.accounts.view", titleKey: "info.accounts.title", emptyKey: "info.accounts.empty" },
  { pageId: VOUCHERS_PAGE, permission: "company.cashvouchers.view", anyScope: true, titleKey: "cashv.header_label", emptyKey: "cashv.info_empty" },
];

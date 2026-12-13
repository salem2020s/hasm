export type ChequeDirection = "incoming" | "outgoing";
export type ChequeState = "portfolio" | "deposited" | "under_collection" | "collected" | "returned" | "cancelled" | "endorsed";
export type ReceivableKind = "receivable" | "payable";

interface ReadPageQuery { offset?: number; limit?: number }
interface BranchQuery { branchId?: string }
interface PartyQuery extends BranchQuery { partyId?: string }

export interface ChequeQuery extends ReadPageQuery, PartyQuery {
  state?: ChequeState;
  direction?: ChequeDirection;
  dueFrom?: string;
  dueTo?: string;
  openOnly?: boolean;
}

export interface DueChequeQuery extends ReadPageQuery, BranchQuery {
  asOf?: string;
  days?: string;
  direction?: ChequeDirection;
}

export interface OpenItemsQuery extends ReadPageQuery, PartyQuery { kind: ReceivableKind }
export interface AgeingQuery extends PartyQuery { kind: ReceivableKind; asOf?: string; buckets?: string }

export interface CompanyReadPage<T> { items: T[]; total: number; offset: number; limit: number }

export interface ChequeRecord {
  id: string;
  direction: ChequeDirection;
  state: ChequeState;
  branchId: string;
  bankName: string;
  chequeNumber: string;
  partyId: string | null;
  currency: string;
  amount: string;
  issueDate: string;
  dueDate: string;
  revision: number;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface DueCheque { cheque: ChequeRecord; daysToDue: number; overdue: boolean }
export interface DueChequePage extends CompanyReadPage<DueCheque> { asOf: string; days: number; horizon: string }

export interface ChequeTransition {
  id: string;
  fromState: ChequeState;
  toState: ChequeState;
  actorId: string;
  occurredAtUtc: string;
  note: string | null;
}
export interface ChequeDetail { cheque: ChequeRecord; transitions: ChequeTransition[] }

export interface OpenItem {
  documentId: string;
  docType: string;
  number: string | null;
  partyId: string;
  branchId: string;
  currency: string;
  documentDate: string;
  dueDate: string | null;
  amount: string;
  allocated: string;
  openAmount: string;
}
export interface OpenItemsPage extends CompanyReadPage<OpenItem> { kind: ReceivableKind }

interface AgeingAmounts { currency: string; buckets: string[]; noDueDate: string; total: string }
export interface AgeingPartyRow extends AgeingAmounts { partyId: string }
export interface AgeingCurrencyTotal extends AgeingAmounts { partyId: null }
export interface AgeingReport {
  kind: ReceivableKind;
  asOf: string;
  upperBoundsDays: number[];
  bucketLabels: string[];
  rows: AgeingPartyRow[];
  currencyTotals: AgeingCurrencyTotal[];
}

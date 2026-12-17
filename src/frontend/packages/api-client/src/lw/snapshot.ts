import { ApiError } from "../index";
import { buildLwPath, matchLwPath, type LwRouteId } from "./routes";

/**
 * LW-V4 C2 (WP-C2-2, CLEARANCE-C2 sections 2, 3 OQ-1/OQ-14, 13) snapshot reader of the bank reconciliation workbench: a PAIR of reads, never described as one atomic snapshot.
 *   1. `GET /sessions/{id}`  -> state, isOpen, openedBy, reviewedBy, closedBy, revision (the only source of `revision`, used for the Review `If-Match`).
 *   2. `GET /accounts/{id}/report?sessionId=` -> tables, difference, open flags, matches (the only source of figures).
 * Rules: every figure is an exact decimal STRING and is taken unchanged from the server body; a number or a missing string in a figure field is refused
 * (`SnapshotShapeError`), so a JSON number is never turned into a displayed amount. The reader performs no arithmetic and no sorting of money. The pair is read
 * session FIRST; if the report's `sessionState` differs from the session's `state` it is re-read ONCE (no loop, no polling) and a remaining difference is reported as
 * `consistent: false` (the screen shows the stale banner). Ids are validated as GUIDs before any request. Only the three read routes below are ever requested
 * (`isWorkbenchReadPath`): the `difference` and `statement-lines/unmatched` reads, `/close`, `/reopen-requests`, `/decision` and `/execute` are refused, so a caller
 * cannot reach them through this reader. Authentication, step-up, 401 handling and the `ApiError` mapping are those of the injected authenticated source
 * (`createApiClient(...).getJson`); a 403/404/501 reaches the screen unchanged. Pure transport view-model: no UI, no catalog, no permission decision.
 */
export interface SnapshotSource { getJson<T>(path: string): Promise<T> }

export type SessionState = "open" | "reviewed" | "closed";

export interface SessionView {
  readonly id: string;
  readonly bankAccountId: string;
  readonly state: SessionState;
  readonly isOpen: boolean;
  readonly openedBy: string;
  readonly openedAtUtc: string;
  readonly reviewedBy: string | null;
  readonly closedBy: string | null;
  readonly closedAtUtc: string | null;
  /** Session revision as served (an integer, not money); the Review `If-Match` value. */
  readonly revision: number;
}

export interface StatementLineView {
  readonly id: string;
  readonly date: string;
  readonly amount: string;
  /** C2 R-9: the server-computed unmatched remainder (exact decimal string, signed like the statement line). Never computed or converted by the client. */
  readonly remainingAmount: string;
  readonly reference: string | null;
}
export interface LedgerLineView { readonly id: string; readonly date: string; readonly remainingAmount: string; readonly reference: string | null }
export interface CurrencyView {
  readonly currency: string;
  readonly unmatchedStatementNet: string;
  readonly unmatchedLedgerNet: string;
  readonly difference: string;
  readonly unmatchedStatementLines: number;
  readonly unmatchedLedgerLines: number;
  readonly isFullyMatched: boolean;
  readonly statementLines: readonly StatementLineView[];
  readonly ledgerLines: readonly LedgerLineView[];
}
export interface MatchView {
  readonly id: string;
  readonly statementLineId: string;
  readonly journalLineId: string;
  readonly matchedAmount: string;
  readonly matchedAtUtc: string;
  /** C2 R-2 (yyyy-MM-dd, or null when the server could not read the line). */
  readonly statementLineDate: string | null;
  readonly statementLineReference: string | null;
  readonly journalLineDate: string | null;
  readonly journalLineReference: string | null;
}
export interface FlagView {
  readonly id: string;
  readonly matchId: string;
  readonly sessionId: string;
  readonly journalLineId: string;
  readonly isOpen: boolean;
  readonly recordedBy: string;
  readonly recordedAtUtc: string;
  readonly reviewedBy: string | null;
  readonly reviewedAtUtc: string | null;
  readonly reviewNote: string | null;
}
export interface ReportView {
  readonly bankAccountId: string;
  readonly sessionId: string;
  readonly sessionState: SessionState;
  readonly sessionIsOpen: boolean | null;
  readonly currencies: readonly CurrencyView[];
  readonly openFlags: readonly FlagView[];
  readonly matches: readonly MatchView[];
  /** Statement line ids that appear in `matches[].statementLineId` (set membership only; a remainder would need subtraction, which the client never does). */
  readonly partlyMatchedStatementLineIds: ReadonlySet<string>;
}
export interface Snapshot {
  readonly session: SessionView;
  readonly report: ReportView;
  /** False when the session state and the report's `sessionState` still differ after the single re-read. */
  readonly consistent: boolean;
  /** Epoch milliseconds of the read (injected clock; "figures as of hh:mm"). */
  readonly readAt: number;
}
export interface FlagsView { readonly items: readonly FlagView[]; readonly total: number }

/** The served body does not have the documented shape (a figure that is not a string, a missing field). The screen shows a neutral error with a retry. */
export class SnapshotShapeError extends Error {
  readonly field: string;
  constructor(field: string) {
    super(`snapshot_invalid: ${field}`);
    this.name = "SnapshotShapeError";
    this.field = field;
  }
}

const GUID = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;
const READ_ROUTES: readonly LwRouteId[] = ["reconSession", "bankReconciliationReport", "reconFlags"];

/** True only for the three workbench read routes (session, report in JSON form, flags); everything else, including the forbidden routes of section 7, is false. */
export function isWorkbenchReadPath(path: string): boolean {
  const m = matchLwPath(path);
  return m !== null && READ_ROUTES.includes(m.id) && (m.format === null || m.format === "json");
}

type Obj = Record<string, unknown>;
const obj = (v: unknown, field: string): Obj => {
  if (v === null || typeof v !== "object" || Array.isArray(v)) throw new SnapshotShapeError(field);
  return v as Obj;
};
const str = (o: Obj, k: string, path: string): string => {
  const v = o[k];
  if (typeof v !== "string") throw new SnapshotShapeError(`${path}.${k}`);
  return v;
};
const nstr = (o: Obj, k: string, path: string): string | null => {
  const v = o[k];
  if (v === null || v === undefined) return null;
  if (typeof v !== "string") throw new SnapshotShapeError(`${path}.${k}`);
  return v;
};
/** An exact decimal STRING as served (optional minus, digits, optional fraction); anything else (a number, "1e3", "NaN", ".5", spaces) is refused. */
const DECIMAL = /^-?\d+(\.\d+)?$/;
const dec = (o: Obj, k: string, path: string): string => {
  const v = str(o, k, path);
  if (!DECIMAL.test(v)) throw new SnapshotShapeError(`${path}.${k}`);
  return v;
};
const DATE_ONLY = /^\d{4}-\d{2}-\d{2}$/;
/** A real calendar date: the shape AND a round trip through UTC (2026-02-30 and 2026-13-45 are refused). */
const isRealDate = (v: string): boolean => {
  if (!DATE_ONLY.test(v)) return false;
  const [y, m, d] = v.split("-").map(Number) as [number, number, number];
  const t = new Date(Date.UTC(y, m - 1, d));
  return t.getUTCFullYear() === y && t.getUTCMonth() === m - 1 && t.getUTCDate() === d;
};
const ndate = (o: Obj, k: string, path: string): string | null => {
  const v = nstr(o, k, path);
  if (v !== null && !isRealDate(v)) throw new SnapshotShapeError(`${path}.${k}`);
  return v;
};
const int = (o: Obj, k: string, path: string): number => {
  const v = o[k];
  if (typeof v !== "number" || !Number.isInteger(v)) throw new SnapshotShapeError(`${path}.${k}`);
  return v;
};
const bool = (o: Obj, k: string, path: string): boolean => {
  const v = o[k];
  if (typeof v !== "boolean") throw new SnapshotShapeError(`${path}.${k}`);
  return v;
};
const arr = (v: unknown, field: string): unknown[] => {
  if (!Array.isArray(v)) throw new SnapshotShapeError(field);
  return v;
};
const state = (o: Obj, k: string, path: string): SessionState => {
  const v = str(o, k, path);
  if (v !== "open" && v !== "reviewed" && v !== "closed") throw new SnapshotShapeError(`${path}.${k}`);
  return v;
};

export function parseSession(body: unknown): SessionView {
  const o = obj(body, "session");
  return {
    id: str(o, "id", "session"), bankAccountId: str(o, "bankAccountId", "session"), state: state(o, "state", "session"), isOpen: bool(o, "isOpen", "session"),
    openedBy: str(o, "openedBy", "session"), openedAtUtc: str(o, "openedAtUtc", "session"), reviewedBy: nstr(o, "reviewedBy", "session"),
    closedBy: nstr(o, "closedBy", "session"), closedAtUtc: nstr(o, "closedAtUtc", "session"), revision: int(o, "revision", "session"),
  };
}

export function parseFlag(body: unknown, path = "flag"): FlagView {
  const o = obj(body, path);
  return {
    id: str(o, "id", path), matchId: str(o, "matchId", path), sessionId: str(o, "sessionId", path), journalLineId: str(o, "journalLineId", path), isOpen: bool(o, "isOpen", path),
    recordedBy: str(o, "recordedBy", path), recordedAtUtc: str(o, "recordedAtUtc", path), reviewedBy: nstr(o, "reviewedBy", path), reviewedAtUtc: nstr(o, "reviewedAtUtc", path),
    reviewNote: nstr(o, "reviewNote", path),
  };
}

export function parseReport(body: unknown): ReportView {
  const o = obj(body, "report");
  const sessionIsOpen = o["sessionIsOpen"] === null || o["sessionIsOpen"] === undefined ? null : bool(o, "sessionIsOpen", "report");
  const currencies = arr(o["currencies"], "report.currencies").map((c, i): CurrencyView => {
    const p = `report.currencies[${i}]`;
    const co = obj(c, p);
    return {
      currency: str(co, "currency", p), unmatchedStatementNet: str(co, "unmatchedStatementNet", p), unmatchedLedgerNet: str(co, "unmatchedLedgerNet", p), difference: str(co, "difference", p),
      unmatchedStatementLines: int(co, "unmatchedStatementLines", p), unmatchedLedgerLines: int(co, "unmatchedLedgerLines", p), isFullyMatched: bool(co, "isFullyMatched", p),
      statementLines: arr(co["statementLines"], `${p}.statementLines`).map((l, j): StatementLineView => {
        const lp = `${p}.statementLines[${j}]`;
        const lo = obj(l, lp);
        return { id: str(lo, "id", lp), date: str(lo, "date", lp), amount: dec(lo, "amount", lp), remainingAmount: dec(lo, "remainingAmount", lp), reference: nstr(lo, "reference", lp) };
      }),
      ledgerLines: arr(co["ledgerLines"], `${p}.ledgerLines`).map((l, j): LedgerLineView => {
        const lp = `${p}.ledgerLines[${j}]`;
        const lo = obj(l, lp);
        return { id: str(lo, "id", lp), date: str(lo, "date", lp), remainingAmount: str(lo, "remainingAmount", lp), reference: nstr(lo, "reference", lp) };
      }),
    };
  });
  const matches = o["matches"] === null || o["matches"] === undefined ? [] : arr(o["matches"], "report.matches").map((m, i): MatchView => {
    const p = `report.matches[${i}]`;
    const mo = obj(m, p);
    return { id: str(mo, "id", p), statementLineId: str(mo, "statementLineId", p), journalLineId: str(mo, "journalLineId", p), matchedAmount: str(mo, "matchedAmount", p), matchedAtUtc: str(mo, "matchedAtUtc", p),
      statementLineDate: ndate(mo, "statementLineDate", p), statementLineReference: nstr(mo, "statementLineReference", p),
      journalLineDate: ndate(mo, "journalLineDate", p), journalLineReference: nstr(mo, "journalLineReference", p),
    };
  });
  return {
    bankAccountId: str(o, "bankAccountId", "report"), sessionId: str(o, "sessionId", "report"), sessionState: state(o, "sessionState", "report"), sessionIsOpen, currencies,
    openFlags: arr(o["openFlags"], "report.openFlags").map((f, i) => parseFlag(f, `report.openFlags[${i}]`)), matches,
    partlyMatchedStatementLineIds: new Set(matches.map((m) => m.statementLineId)),
  };
}

export interface SnapshotReader {
  /** Reads the session, then the report; one re-read of the pair when the states disagree. Rejects with the source's `ApiError` or `SnapshotShapeError`. */
  read(bankAccountId: string, sessionId: string): Promise<Snapshot>;
  /**
   * Like `read`, but a failure keeps the previous unit (revision and tables replaced together or not at all): `stale: true` carries the error.
   * EVERY failure is mapped this way, including an `AbortError` of a deliberately aborted read: the result is `stale: true` with `error` set to the AbortError, never a
   * rejection. A caller that aborts on purpose (unmount, navigation) must check `error` (name `AbortError`) and not show the stale banner for it.
   */
  refresh(previous: Snapshot, bankAccountId: string, sessionId: string): Promise<{ snapshot: Snapshot; stale: boolean; error?: unknown }>;
  /** `GET /flags?bankAccountId&onlyOpen` for the "Open and reviewed" toggle. */
  flags(bankAccountId: string, onlyOpen: boolean): Promise<FlagsView>;
}

export function createSnapshotReader(source: SnapshotSource, now: () => number = () => Date.now()): SnapshotReader {
  const get = async (path: string): Promise<unknown> => {
    if (!isWorkbenchReadPath(path)) throw new ApiError(400, "path_not_allowed");
    return source.getJson<unknown>(path);
  };
  const ids = (bankAccountId: string, sessionId?: string) => {
    if (typeof bankAccountId !== "string" || !GUID.test(bankAccountId) || (sessionId !== undefined && (typeof sessionId !== "string" || !GUID.test(sessionId)))) throw new ApiError(400, "path_not_allowed");
  };
  const pair = async (bankAccountId: string, sessionId: string) => {
    const session = parseSession(await get(buildLwPath("reconSession", { path: { sessionId } })));
    const report = parseReport(await get(buildLwPath("bankReconciliationReport", { path: { bankAccountId }, query: { sessionId } })));
    return { session, report };
  };
  async function read(bankAccountId: string, sessionId: string): Promise<Snapshot> {
    ids(bankAccountId, sessionId);
    let unit = await pair(bankAccountId, sessionId);
    if (unit.report.sessionState !== unit.session.state) unit = await pair(bankAccountId, sessionId);   // ONE re-read, no loop
    return { ...unit, consistent: unit.report.sessionState === unit.session.state, readAt: now() };
  }
  return {
    read,
    async refresh(previous, bankAccountId, sessionId) {
      try {
        return { snapshot: await read(bankAccountId, sessionId), stale: false };
      } catch (error) {
        return { snapshot: previous, stale: true, error };
      }
    },
    async flags(bankAccountId, onlyOpen) {
      ids(bankAccountId);
      const o = obj(await get(buildLwPath("reconFlags", { query: { bankAccountId, onlyOpen } })), "flags");
      const total = o["total"];
      if (typeof total !== "number" || !Number.isInteger(total)) throw new SnapshotShapeError("flags.total");
      return { items: arr(o["items"], "flags.items").map((f, i) => parseFlag(f, `flags.items[${i}]`)), total };
    },
  };
}

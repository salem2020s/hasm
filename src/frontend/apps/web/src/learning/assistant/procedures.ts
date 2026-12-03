import { journalProcedure } from "./journalProcedure";
import type { ProcedureDef } from "./procedure";

/**
 * Test-build only (`VITE_E2E_LOCATE=1` in the Playwright QA web server; replaced at build time and compiled out of production builds, same pattern as `VITE_E2E_WORKSPACE`): a ONE-step procedure on the
 * cash accounts page that points at the bank name inside the "Bank details" tab, so e2e and screenshots can drive the real cross-tab Locate (R4-4). It has no guide text and ships to nobody.
 */
const e2eCashLocate: ProcedureDef = {
  id: "e2e.cash-bank-locate", pageId: "company.cash-accounts",
  steps: [{ id: "bank", target: "cash.bank-name", accepts: { type: "fieldCommitted", target: "cash.bank-name" }, statuses: ["draft"] }],
};

/** The registered procedures. One procedure family so far: the journal pilot (UI slice 7b). Further modules adopt the same engine one at a time (roadmap slice 8). */
export const PROCEDURES: readonly ProcedureDef[] = import.meta.env.VITE_E2E_LOCATE === "1" ? [journalProcedure, e2eCashLocate] : [journalProcedure];

import type { FeatureDef, PageDef } from "./types";

/** Stable page ids -> route and permission. Verified against the real route table (App.tsx) by content.test.ts. */
export const PAGES: readonly PageDef[] = [
  { id: "accounting.journal", route: "/accounting/journal", permission: "company.journal.view", anyScope: true, assistanceRequired: true },
  { id: "company.chart-of-accounts", route: "/company/accounts", permission: "company.accounts.view", assistanceRequired: true },
];

/** Feature map: implemented flag, first release, editions and the pages exposing the feature. */
export const FEATURES: readonly FeatureDef[] = [
  { id: "journal-entries", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["accounting.journal"] },
  { id: "chart-of-accounts", implemented: true, minVersion: "1.0.0", editions: ["trial", "commercial"], pageIds: ["company.chart-of-accounts"] },
];

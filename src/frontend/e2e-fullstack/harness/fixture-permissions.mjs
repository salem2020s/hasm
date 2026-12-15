// TEST-ONLY allowlist for the approval-broker route /seed-fixture-role-permissions (see orchestrate.mjs and docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md).
// Exactly the catalogue-only codes that no preset holds and the API cannot grant (creator-holds guard), limited to the read / export / print-use surface the V4 phases need.
// Never add: *.approve, *.resolve, *.request, *.configure, *.allocate, *.unallocate*, *.publish, *.retire, *.share, *.import, *.match, *.review, *.acknowledge, *.retry, *.create, *.update, *.skip,
// *.register, *.transition, migration/fx/admin/access codes. The unit test fails if a forbidden class is added or a code is missing from PermissionCatalog.cs.
export const DEFAULT_FIXTURE_PERMISSIONS = Object.freeze(["company.cheques.view", "company.receivables.view"]);

export const FIXTURE_PERMISSION_ALLOWLIST = Object.freeze([
  "company.cheques.view", "company.receivables.view",
  "company.reconciliation.view", "company.reconciliation.export",
  "company.recurring.view",
  "company.printtemplates.design", "company.printtemplates.print",
  "company.stocktracking.view", "company.stocktracking.export",
  "company.stockbalance.view", "company.stockbalance.export",
  "company.documentreports.export", "company.numbering.export",
  "company.allocations.view",
  "company.reportdesigner.run",
]);

export const FORBIDDEN_CODE_PATTERN = /\.(approve|resolve|request|configure|allocate|unallocate|publish|retire|share|import|match|review|acknowledge|retry|create|update|skip|register|transition|prepare|apply|accept|manage|admin|post|delete)(\.|$)|^(company\.)?(migration|fxrevaluation|fxclassification|access|roles?)\./;

/** Returns the validated, de-duplicated permission list, or null when the request is invalid (the broker answers 400). Omitted/undefined = the two original codes. */
export function validateFixturePermissions(requested) {
  if (requested === undefined) return [...DEFAULT_FIXTURE_PERMISSIONS];
  if (!Array.isArray(requested) || requested.length < 1 || requested.length > FIXTURE_PERMISSION_ALLOWLIST.length) return null;
  const out = [];
  for (const code of requested) {
    if (typeof code !== "string" || !FIXTURE_PERMISSION_ALLOWLIST.includes(code)) return null;
    if (!out.includes(code)) out.push(code);
  }
  return out;
}

/** SQL array literal built ONLY from allowlist constants (never from request text). */
export function permissionsSqlArray(validated) {
  return `ARRAY[${validated.map((c) => FIXTURE_PERMISSION_ALLOWLIST.find((a) => a === c)).map((c) => `'${c}'`).join(",")}]`;
}

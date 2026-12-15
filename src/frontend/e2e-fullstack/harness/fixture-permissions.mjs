// TEST-ONLY allowlist for the approval-broker route /seed-fixture-role-permissions (see orchestrate.mjs and docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md).
// Catalogue-only codes that the API cannot grant (creator-holds guard; no preset holds them, except company.stockbalance.view which Company Administrator holds), limited to READ / EXPORT / PRINT-USE / RUN
// actions (suffix view, export, print, run; enforced by a positive rule in the test, plus an exact list assertion: any addition fails the test and forces review).
// PRIVILEGED BY RESOURCE (PrivilegedAccess.PrivilegedResources): reconciliation.view/.export, recurring.view, stocktracking.view/.export, reportdesigner.run. Seeding any of them makes the fixture role
// privileged WITHOUT the SA-01 dual approval the API requires for privileged grants; consequences: the user becomes MFA-mandatory at login (IdentityStore.cs MfaMandatoryReason.PrivilegedRole) and later
// membership/assignment changes are approval-bound (AccessService.cs). The harness only holds TOTP secrets for admin/approver/dual (support.ts signInApi), so a seeded user without an authenticator
// cannot complete login after seeding (NOT VERIFIED against a real backend). company.printtemplates.design is deliberately NOT allowlisted: it authorizes creating print templates (a write).
export const DEFAULT_FIXTURE_PERMISSIONS = Object.freeze(["company.cheques.view", "company.receivables.view"]);

export const FIXTURE_PERMISSION_ALLOWLIST = Object.freeze([
  "company.cheques.view", "company.receivables.view",
  "company.reconciliation.view", "company.reconciliation.export",
  "company.recurring.view",
  "company.printtemplates.print",
  "company.stocktracking.view", "company.stocktracking.export",
  "company.stockbalance.view", "company.stockbalance.export",
  "company.documentreports.export", "company.numbering.export",
  "company.allocations.view",
  "company.reportdesigner.run",
]);

export const ALLOWED_ACTION_SUFFIXES = Object.freeze(["view", "export", "print", "run"]);
export const PRIVILEGED_BY_RESOURCE = Object.freeze(["company.reconciliation.view", "company.reconciliation.export", "company.recurring.view", "company.stocktracking.view", "company.stocktracking.export", "company.reportdesigner.run"]);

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
  if (!Array.isArray(validated) || validated.length < 1 || validated.some((c) => typeof c !== "string" || !FIXTURE_PERMISSION_ALLOWLIST.includes(c))) throw new Error("permissionsSqlArray: unvalidated input");
  return `ARRAY[${validated.map((c) => FIXTURE_PERMISSION_ALLOWLIST.find((a) => a === c)).map((c) => `'${c}'`).join(",")}]`;
}

/** The seeding SQL. Guard: the role must belong to company A and be a NON-preset role (c_65735af7 IS NULL). roleId must already be uuid-validated by the caller; companyId is a harness constant. */
export function fixtureSeedSql(roleId, companyAId, validatedCodes) {
  const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  if (!uuid.test(roleId) || !uuid.test(companyAId)) throw new Error("fixtureSeedSql: invalid id");
  return `WITH r AS (SELECT c_59b19fa5 AS id FROM t_359332ac WHERE c_59b19fa5 = '${roleId}' AND c_0f3f541d = '${companyAId}' AND c_65735af7 IS NULL),\n`
    + `ins AS (INSERT INTO t_3e3d4119 (c_0258a1a8, c_27be2f9e) SELECT r.id, p FROM r, unnest(${permissionsSqlArray(validatedCodes)}) AS p ON CONFLICT DO NOTHING RETURNING 1)\n`
    + `SELECT count(*) FROM r;\n`;
}

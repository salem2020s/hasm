// Offline test: node --test src/frontend/e2e-fullstack/harness/fixture-permissions.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { DEFAULT_FIXTURE_PERMISSIONS, FIXTURE_PERMISSION_ALLOWLIST, ALLOWED_ACTION_SUFFIXES, PRIVILEGED_BY_RESOURCE, validateFixturePermissions, permissionsSqlArray, fixtureSeedSql } from "./fixture-permissions.mjs";

const HERE = dirname(fileURLToPath(import.meta.url));
const catalog = readFileSync(resolve(HERE, "../../../backend/Hasm.Infrastructure/Access/PermissionCatalog.cs"), "utf8");

test("every allowlisted code exists in PermissionCatalog.cs", () => {
  for (const c of FIXTURE_PERMISSION_ALLOWLIST) assert.ok(catalog.includes(`"${c}"`), `${c} is not a literal in PermissionCatalog.cs`);
});
test("positive rule: every code ends in view/export/print/run, is unique, and the complete list is exactly the reviewed one", () => {
  for (const c of FIXTURE_PERMISSION_ALLOWLIST) assert.ok(ALLOWED_ACTION_SUFFIXES.includes(c.split(".").pop()), `${c}: action not in ${ALLOWED_ACTION_SUFFIXES}`);
  assert.equal(new Set(FIXTURE_PERMISSION_ALLOWLIST).size, FIXTURE_PERMISSION_ALLOWLIST.length);
  assert.deepEqual([...FIXTURE_PERMISSION_ALLOWLIST], [
    "company.cheques.view", "company.receivables.view", "company.reconciliation.view", "company.reconciliation.export", "company.recurring.view", "company.printtemplates.print",
    "company.stocktracking.view", "company.stocktracking.export", "company.stockbalance.view", "company.stockbalance.export", "company.documentreports.export", "company.numbering.export",
    "company.allocations.view", "company.reportdesigner.run"]);
  for (const c of PRIVILEGED_BY_RESOURCE) assert.ok(FIXTURE_PERMISSION_ALLOWLIST.includes(c), c);
  assert.ok(!FIXTURE_PERMISSION_ALLOWLIST.includes("company.printtemplates.design"));
});
test("permissionsSqlArray throws on unvalidated input", () => {
  for (const bad of [undefined, null, [], ["x"], "company.cheques.view", [undefined]]) assert.throws(() => permissionsSqlArray(bad));
});
test("role guard: company A and NON-preset role only; ids are validated", () => {
  const A = "11111111-1111-4111-8111-111111111111", R = "22222222-2222-4222-8222-222222222222";
  const sql = fixtureSeedSql(R, A, ["company.cheques.view"]);
  assert.ok(sql.includes(`c_59b19fa5 = '${R}'`));
  assert.ok(sql.includes(`c_0f3f541d = '${A}'`), "company clause");
  assert.ok(sql.includes("c_65735af7 IS NULL"), "non-preset clause");
  assert.ok(sql.includes("ON CONFLICT DO NOTHING") && sql.includes("SELECT count(*) FROM r"));
  assert.throws(() => fixtureSeedSql("x' OR 1=1 --", A, ["company.cheques.view"]));
  assert.throws(() => fixtureSeedSql(R, "x", ["company.cheques.view"]));
});
test("default equals the two original codes; omitted body keeps old behaviour", () => {
  assert.deepEqual([...DEFAULT_FIXTURE_PERMISSIONS], ["company.cheques.view", "company.receivables.view"]);
  assert.deepEqual(validateFixturePermissions(undefined), ["company.cheques.view", "company.receivables.view"]);
  assert.equal(permissionsSqlArray(validateFixturePermissions(undefined)), "ARRAY['company.cheques.view','company.receivables.view']");
});
test("unknown, forbidden, malformed and oversized requests are rejected", () => {
  for (const bad of [[], "company.cheques.view", null, {}, [1], ["company.foo.view"], ["company.cheques.view'; DROP TABLE x;--"], ["company.recurring.retry"], ["company.allocations.unallocate.approve"], ["company.printtemplates.design"], ["company.cashvouchers.reverse"], [...FIXTURE_PERMISSION_ALLOWLIST, "company.cheques.view"]])
    assert.equal(validateFixturePermissions(bad), null, JSON.stringify(bad));
});
test("valid V4 subset is accepted and de-duplicated; SQL only contains allowlisted constants", () => {
  const v = validateFixturePermissions(["company.reconciliation.view", "company.recurring.view", "company.reconciliation.view"]);
  assert.deepEqual(v, ["company.reconciliation.view", "company.recurring.view"]);
  assert.match(permissionsSqlArray(v), /^ARRAY\['company\.[a-z.]+'(,'company\.[a-z.]+')*\]$/);
});

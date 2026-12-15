// Offline test: node --test src/frontend/e2e-fullstack/harness/fixture-permissions.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { DEFAULT_FIXTURE_PERMISSIONS, FIXTURE_PERMISSION_ALLOWLIST, FORBIDDEN_CODE_PATTERN, validateFixturePermissions, permissionsSqlArray } from "./fixture-permissions.mjs";

const HERE = dirname(fileURLToPath(import.meta.url));
const catalog = readFileSync(resolve(HERE, "../../../backend/Hasm.Infrastructure/Access/PermissionCatalog.cs"), "utf8");

test("every allowlisted code exists in PermissionCatalog.cs", () => {
  for (const c of FIXTURE_PERMISSION_ALLOWLIST) assert.ok(catalog.includes(`"${c}"`), `${c} is not a literal in PermissionCatalog.cs`);
});
test("allowlist has no forbidden class and no duplicates", () => {
  for (const c of FIXTURE_PERMISSION_ALLOWLIST) assert.ok(!FORBIDDEN_CODE_PATTERN.test(c), `${c} is a forbidden class`);
  assert.equal(new Set(FIXTURE_PERMISSION_ALLOWLIST).size, FIXTURE_PERMISSION_ALLOWLIST.length);
  for (const bad of ["company.allocations.unallocate.approve", "company.cheques.register", "company.recurring.retry", "company.migration.apply", "company.reconciliation.match"])
    assert.ok(FORBIDDEN_CODE_PATTERN.test(bad), `pattern must reject ${bad}`);
});
test("default equals the two original codes; omitted body keeps old behaviour", () => {
  assert.deepEqual([...DEFAULT_FIXTURE_PERMISSIONS], ["company.cheques.view", "company.receivables.view"]);
  assert.deepEqual(validateFixturePermissions(undefined), ["company.cheques.view", "company.receivables.view"]);
  assert.equal(permissionsSqlArray(validateFixturePermissions(undefined)), "ARRAY['company.cheques.view','company.receivables.view']");
});
test("unknown, forbidden, malformed and oversized requests are rejected", () => {
  for (const bad of [[], "company.cheques.view", null, {}, [1], ["company.foo.view"], ["company.cheques.view'; DROP TABLE x;--"], ["company.recurring.retry"], ["company.allocations.unallocate.approve"], [...FIXTURE_PERMISSION_ALLOWLIST, "company.cheques.view"]])
    assert.equal(validateFixturePermissions(bad), null, JSON.stringify(bad));
});
test("valid V4 subset is accepted and de-duplicated; SQL only contains allowlisted constants", () => {
  const v = validateFixturePermissions(["company.reconciliation.view", "company.recurring.view", "company.reconciliation.view"]);
  assert.deepEqual(v, ["company.reconciliation.view", "company.recurring.view"]);
  assert.match(permissionsSqlArray(v), /^ARRAY\['company\.[a-z.]+'(,'company\.[a-z.]+')*\]$/);
});

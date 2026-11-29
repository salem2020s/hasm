// Local test (node --test scripts/windows-preview/smoke-login.test.mjs): the sign-in smoke must fail closed.
import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const script = fileURLToPath(new URL("./smoke-login.mjs", import.meta.url));
function run(env) {
  const dir = mkdtempSync(join(tmpdir(), "smoke-login-test-"));
  const ca = join(dir, "ca.pem");
  writeFileSync(ca, "not a real CA");
  return spawnSync(process.execPath, [script], { encoding: "utf8", env: { PATH: process.env.PATH, HASM_SMOKE_CA: ca, HASM_SMOKE_API: "https://127.0.0.1:9", ...env } });
}

test("an empty administrator password exits non-zero, with a FAIL line and NOT RUN for the rest", () => {
  const r = run({ HASM_SETUP_ADMIN_PASSWORD: "" });
  assert.notEqual(r.status, 0);
  const lines = r.stdout.trim().split("\n");
  assert.equal(lines.length, 7);
  assert.match(lines[0], /^\[FAIL\] login: wrong password refused/);
  for (const l of lines.slice(1)) assert.match(l, /^\[NOT RUN\]/);
});

test("an unreachable API never exits 0 and prints no password", () => {
  const r = run({ HASM_SETUP_ADMIN_PASSWORD: "Aa1-test-only-not-a-secret" });
  assert.notEqual(r.status, 0);
  assert.match(r.stdout, /\[FAIL\]/);
  assert.doesNotMatch(r.stdout, /Aa1-test-only/);
});

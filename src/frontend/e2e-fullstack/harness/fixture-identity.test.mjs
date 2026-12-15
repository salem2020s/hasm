import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { inspect } from "node:util";
import { codeFor } from "./totp.mjs";
import { FIXTURE_PERMISSION_ALLOWLIST, validateFixturePermissions } from "./fixture-permissions.mjs";
import { createAuthenticator, enrolFixtureIdentity, fixtureLogin, fixturePassword, signInFixtureIdentity } from "./fixture-identity.mjs";

const here = dirname(fileURLToPath(import.meta.url));
// RFC 6238 appendix B, SHA-1 secret "12345678901234567890", 8-digit values reduced to the last 6 digits that Hasm uses.
const RFC_SECRET = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
const RFC_VECTORS = [[59, "287082"], [1111111109, "081804"], [1111111111, "050471"], [1234567890, "005924"], [2000000000, "279037"], [20000000000, "353130"]];

test("TOTP generation matches the RFC 6238 vectors (6 digits)", () => {
  for (const [t, code] of RFC_VECTORS) assert.equal(codeFor(RFC_SECRET, Math.floor(t / 30)), code);
});

test("authenticator never repeats a step (replay guard) and waits for the next step", async () => {
  let t = 1_000_000_000_000; const sleeps = [];
  const a = createAuthenticator(RFC_SECRET, { now: () => t, sleep: async (ms) => { sleeps.push(ms); t += 15_000; } });
  const c1 = await a.next(); const c2 = await a.next();
  assert.equal(c1, codeFor(RFC_SECRET, Math.floor(1_000_000_000_000 / 30000)));
  assert.notEqual(c1, c2); assert.ok(sleeps.length >= 1);
});

/** In-memory fake of the real API contract: each enrol/begin issues a NEW random secret; verify checks the code against it. */
function fakeServer() {
  const users = new Map(); let sessionUser = null; const log = [];
  const rnd = () => Array.from({ length: 32 }, () => "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"[Math.floor(Math.random() * 32)]).join("");
  const post = async (path, body) => {
    log.push(path);
    if (path.endsWith("/auth/login")) { const u = users.get(body.login); if (!u || u.password !== body.password) return { status: 401 }; if (u.secret && u.mandatory) return { status: 200, json: { status: "mfa_required", challenge: body.login } }; sessionUser = u; return { status: 200, json: {} }; }
    if (path.endsWith("/enrol/begin")) { if (!sessionUser || body.password !== sessionUser.password) return { status: 401 }; sessionUser.pending = rnd(); return { status: 200, json: { secret: sessionUser.pending } }; }
    if (path.endsWith("/enrol/confirm")) { const ok = body.code === codeFor(sessionUser.pending, Math.floor(Date.now() / 30000)); if (ok) sessionUser.secret = sessionUser.pending; return { status: ok ? 200 : 400 }; }
    if (path.endsWith("/mfa/verify")) { const u = users.get(body.challenge); const st = Math.floor(Date.now() / 30000); const ok = [st, st + 1].some((x) => body.code === codeFor(u.secret, x)); return { status: ok ? 200 : 401 }; }
    return { status: 404 };
  };
  return { users, post, log };
}

test("identities get independent secrets, enrol and sign in through the real flow", async () => {
  const s = fakeServer();
  const ids = [];
  for (const r of ["reconciliation", "recurring"]) {
    const login = fixtureLogin(r), password = fixturePassword();
    s.users.set(login, { password });
    ids.push(await enrolFixtureIdentity(s.post, { login, password }, { now: () => Date.now(), sleep: async () => {} }));
  }
  const [a, b] = ids.map((i) => s.users.get(i.login).secret);
  assert.ok(a && b && a !== b, "per-identity secrets differ");
  s.users.get(ids[0].login).mandatory = true;   // privileged code seeded afterwards: MFA now mandatory
  assert.equal(await signInFixtureIdentity(s.post, { ...ids[0], authenticator: createAuthenticator(a, { now: () => Date.now() + 30_000 }) }), "mfa");
  assert.equal(await signInFixtureIdentity(s.post, ids[1]), "password");
});

test("logins and passwords are unique per call (per identity and per run) and never contain a fixed secret", () => {
  const l = new Set(Array.from({ length: 50 }, () => fixtureLogin("reconciliation"))); const p = new Set(Array.from({ length: 50 }, fixturePassword));
  assert.equal(l.size, 50); assert.equal(p.size, 50);
  assert.throws(() => fixtureLogin("Bad Name")); assert.ok([...l][0].startsWith("v4-reader-reconciliation-"));
});

test("authenticator does not leak its secret through JSON or inspect", () => {
  const a = createAuthenticator(RFC_SECRET);
  assert.ok(!JSON.stringify({ a }).includes(RFC_SECRET)); assert.ok(!inspect(a).includes(RFC_SECRET));
});

test("the module writes nothing to disk and holds no secret literal", () => {
  const src = readFileSync(join(here, "fixture-identity.mjs"), "utf8");
  assert.ok(!/writeFile|appendFile|createWriteStream|console\./.test(src));
  assert.ok(!/[A-Z2-7]{32}/.test(src));
});

test("role permission seeding is still allowlist-only", () => {
  assert.equal(validateFixturePermissions(["company.reconciliation.view", "company.admin.everything"]), null);
  assert.equal(validateFixturePermissions(["company.reconciliation.view"])?.length, 1);
  assert.equal(FIXTURE_PERMISSION_ALLOWLIST.length, 14);
  assert.ok(readdirSync(here).includes("fixture-permissions.test.mjs"));
});

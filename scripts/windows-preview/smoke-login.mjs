// INTERNAL smoke check of the packaged API (used by .github/workflows/windows-test-smoke.yml): password login, authenticator enrolment, password + TOTP login, company selection,
// one authorized read, and negative checks. It uses ONLY the public API contracts (same calls as src/frontend/e2e-fullstack): TLS is verified against the test CA (no bypass), no test-only
// endpoint exists, and no secret (password, TOTP seed, code, cookie, challenge) is ever printed. Output: one line per check "[PASS|FAIL|NOT RUN] name detail".
// Environment: HASM_SMOKE_CA (path to ca.pem), HASM_SMOKE_API (https base url), HASM_SMOKE_LOGIN, HASM_SETUP_ADMIN_PASSWORD.
import { request } from "node:https";
import { readFileSync } from "node:fs";
import { createHmac } from "node:crypto";

const API = new URL(process.env.HASM_SMOKE_API ?? "https://localhost:7241");
const CA = readFileSync(process.env.HASM_SMOKE_CA);
const LOGIN = process.env.HASM_SMOKE_LOGIN ?? "testadmin";
const PW = process.env.HASM_SETUP_ADMIN_PASSWORD ?? "";
const SESSION_COOKIE = "__Host-hasm_session";   // the named session cookie of the API; any other Set-Cookie does not count as a session
const ALPHA = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

function b32(text) {
  let bits = 0, v = 0;
  const out = [];
  for (const ch of text.replace(/[\s=-]/g, "").toUpperCase()) {
    const i = ALPHA.indexOf(ch);
    if (i < 0) throw new Error("bad base32");
    v = (v << 5) | i; bits += 5;
    if (bits >= 8) { out.push((v >>> (bits - 8)) & 255); bits -= 8; }
  }
  return Buffer.from(out);
}
function code(seed, step) {
  const c = Buffer.alloc(8);
  c.writeBigUInt64BE(BigInt(step));
  const m = createHmac("sha1", b32(seed)).update(c).digest();
  const o = m[m.length - 1] & 15;
  return String((((m[o] & 127) << 24) | (m[o + 1] << 16) | (m[o + 2] << 8) | m[o + 3]) % 1e6).padStart(6, "0");
}
const stepNow = () => Math.floor(Date.now() / 30000);
let lastStep = 0;
// the server refuses replays: every code presented is for a newer step than the previous one
async function freshCode(seed) {
  while (stepNow() <= lastStep) await new Promise((r) => setTimeout(r, 500));
  lastStep = stepNow();
  return code(seed, lastStep);
}

function http(method, path, { body, cookie } = {}) {
  const payload = body === undefined ? undefined : JSON.stringify(body);
  return new Promise((ok, fail) => {
    const headers = { accept: "application/json", "x-hasm-request": "1" };
    if (payload) { headers["content-type"] = "application/json"; headers["content-length"] = Buffer.byteLength(payload); }
    if (cookie) headers.cookie = cookie;
    const req = request({ method, host: API.hostname, port: API.port, path, ca: CA, rejectUnauthorized: true, headers }, (res) => {
      const ch = [];
      res.on("data", (c) => ch.push(c));
      res.on("end", () => {
        const text = Buffer.concat(ch).toString("utf8");
        let json = null;
        try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
        ok({ status: res.statusCode ?? 0, json, cookie: (res.headers["set-cookie"] ?? []).map((c) => c.split(";")[0]).filter((c) => c.startsWith(SESSION_COOKIE + "=")).join("; ") });
      });
    });
    req.on("error", fail);
    req.setTimeout(30000, () => req.destroy(new Error("timeout")));
    if (payload) req.write(payload);
    req.end();
  });
}

const results = [];
function rec(name, status, detail = "") {
  results.push(status);
  console.log(`[${status}] ${name} ${detail}`.trimEnd());
}
function expect(cond, msg) { if (!cond) throw new Error(msg); }
const NAMES = [
  "login: wrong password refused",
  "login: administrator password step",
  "MFA enrolment (begin + confirm)",
  "login: wrong TOTP refused",
  "login: password + TOTP, session issued",
  "company selection + authorized read",
  "unauthenticated read refused",
];
let done = 0;      // index of the next check to run
let started = -1;  // index of the check in progress, so any failure is recorded as FAIL for it
async function check(i, fn) {
  started = i;
  try { rec(NAMES[i], "PASS", (await fn()) ?? ""); }
  catch (e) { rec(NAMES[i], "FAIL", String(e.message).replace(/\s+/g, " ").slice(0, 200)); done = i + 1; throw e; }
  done = i + 1;
}

try {
  let cookie, seed;
  await check(0, async () => {
    expect(PW, "administrator password missing from the environment (HASM_SETUP_ADMIN_PASSWORD)");
    const r = await http("POST", "/api/v1/auth/login", { body: { login: LOGIN, password: PW + "x", client: "web" } });
    expect(r.status === 401, `status ${r.status}, expected 401`);
    return "401";
  });
  await check(1, async () => {
    const r = await http("POST", "/api/v1/auth/login", { body: { login: LOGIN, password: PW, client: "web" } });
    expect(r.status === 200 && r.cookie, `status ${r.status}`);
    cookie = r.cookie;
    return "200, session cookie issued";
  });
  await check(2, async () => {
    const b = await http("POST", "/api/v1/auth/mfa/enrol/begin", { cookie, body: { password: PW, client: "web" } });
    expect(b.status === 200 && b.json?.secret, `begin status ${b.status}`);
    seed = String(b.json.secret);
    const c = await http("POST", "/api/v1/auth/mfa/enrol/confirm", { cookie, body: { code: await freshCode(seed), client: "web" } });
    expect(c.status === 200 && c.cookie, `confirm status ${c.status}`);
    return "200/200, new MFA session issued";
  });
  await check(3, async () => {
    const l = await http("POST", "/api/v1/auth/login", { body: { login: LOGIN, password: PW, client: "web" } });
    expect(l.status === 200 && l.json?.status === "mfa_required", `login status ${l.status} / ${l.json?.status}`);
    // a correct code of a step 10 minutes old: outside any tolerance window, so a refusal proves the code is checked
    const bad = await http("POST", "/api/v1/auth/mfa/verify", { body: { challenge: l.json.challenge, code: code(seed, stepNow() - 20), client: "web" } });
    expect([400, 401, 403].includes(bad.status), `stale code: status ${bad.status}, expected a refusal`);
    expect(!bad.cookie, "a session was issued for a stale code");
    // a wrong code for the CURRENT time window: differs from the valid codes of the previous, current and next step (new login, so the first refusal cannot hide this one)
    const valid = new Set([-1, 0, 1].map((d) => code(seed, stepNow() + d)));
    let wrong = "000000";
    for (let n = 0; valid.has(wrong); n++) wrong = String(n).padStart(6, "0");
    const l2 = await http("POST", "/api/v1/auth/login", { body: { login: LOGIN, password: PW, client: "web" } });
    expect(l2.status === 200 && l2.json?.status === "mfa_required", `second login status ${l2.status}`);
    const bad2 = await http("POST", "/api/v1/auth/mfa/verify", { body: { challenge: l2.json.challenge, code: wrong, client: "web" } });
    expect([400, 401, 403].includes(bad2.status), `current-window wrong code: status ${bad2.status}, expected a refusal`);
    expect(!bad2.cookie, "a session was issued for a wrong current-window code");
    return `stale ${bad.status}, wrong current-window ${bad2.status}, no session`;
  });
  await check(4, async () => {
    const l = await http("POST", "/api/v1/auth/login", { body: { login: LOGIN, password: PW, client: "web" } });
    expect(l.status === 200 && l.json?.status === "mfa_required", `login status ${l.status} / ${l.json?.status}`);
    const v = await http("POST", "/api/v1/auth/mfa/verify", { body: { challenge: l.json.challenge, code: await freshCode(seed), client: "web" } });
    expect(v.status === 200 && v.cookie, `verify status ${v.status}`);
    cookie = v.cookie;
    return "200, session issued";
  });
  await check(5, async () => {
    const list = await http("GET", "/api/v1/companies", { cookie });
    expect(list.status === 200 && Array.isArray(list.json?.companies) && list.json.companies.length > 0, `companies status ${list.status}`);
    const sel = await http("POST", "/api/v1/session/company", { cookie, body: { companyId: list.json.companies[0].id } });
    expect(sel.status === 200, `select status ${sel.status}`);
    const read = await http("GET", "/api/v1/company/accounts", { cookie: sel.cookie || cookie });
    expect(read.status === 200, `accounts read status ${read.status}`);
    return `${list.json.companies.length} company(ies) listed, one selected, GET /api/v1/company/accounts 200`;
  });
  await check(6, async () => {
    const r = await http("GET", "/api/v1/company/accounts");
    expect(r.status === 401, `status ${r.status}, expected 401`);
    return "401";
  });
} catch (e) {
  if (!results.includes("FAIL")) rec("smoke-login", "FAIL", String(e?.message ?? e).slice(0, 200));   // a failure outside check() is still a FAIL, never silent
  for (const n of NAMES.slice(done)) rec(n, "NOT RUN", "an earlier check failed");
}
// green only when every check is PASS
process.exit(results.filter((r) => r === "PASS").length === NAMES.length ? 0 : 1);

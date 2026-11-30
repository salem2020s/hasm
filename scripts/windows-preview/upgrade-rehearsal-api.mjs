// INTERNAL TEST TOOLING for .github/workflows/windows-upgrade-rehearsal.yml (hosted runner, disposable data only; NOT for a real installation).
// Drives the REAL API over HTTPS (certificate verified against the test CA, no TLS or authentication bypass; the administrator enrols TOTP exactly like
// src/frontend/e2e-fullstack/harness/orchestrate.mjs) to create representative data and, after the upgrade, to read it back.
//   node upgrade-rehearsal-api.mjs seed   --api https://localhost:7241 --ca <ca.pem> --company <32-hex id> --login <admin login> --state <state.json>
//   node upgrade-rehearsal-api.mjs verify --api ...  (same arguments; reads the state file written by seed)
// The administrator password is read from the environment variable HASM_REHEARSAL_ADMIN_PASSWORD (never an argument, never printed).
// The state file (TOTP secret of the disposable test administrator, ids, the expected journal number) lives in the runner temp directory and is never uploaded.
// NOT VERIFIED until the workflow has run: the request shapes follow the integration tests (JournalAccessTests, FiscalAccessTests) and the e2e harness.
import { request } from "node:https";
import { readFileSync, writeFileSync, existsSync } from "node:fs";
import { nextCode } from "../../src/frontend/e2e-fullstack/harness/totp.mjs";

const args = Object.fromEntries(process.argv.slice(3).reduce((a, v, i, all) => (v.startsWith("--") ? [...a, [v.slice(2), all[i + 1]]] : a), []));
const mode = process.argv[2];
for (const k of ["api", "ca", "company", "login", "state"]) if (!args[k]) { console.error(`missing --${k}`); process.exit(2); }
// The API reads a company id as a hyphenated GUID (System.Text.Json): the workflow passes the 32-hex form of the credential file name.
const guid = (h) => { const x = String(h).replace(/-/g, "").toLowerCase(); if (!/^[0-9a-f]{32}$/.test(x)) { console.error("--company must be a 32-hex company id"); process.exit(2); } return `${x.slice(0, 8)}-${x.slice(8, 12)}-${x.slice(12, 16)}-${x.slice(16, 20)}-${x.slice(20)}`; };
args.company = guid(args.company);
const password = process.env.HASM_REHEARSAL_ADMIN_PASSWORD;
if (!password) { console.error("HASM_REHEARSAL_ADMIN_PASSWORD is not set"); process.exit(2); }
const CA = readFileSync(args.ca, "utf8");
const TOTP_STEP_FILE = args.state + ".step";

const redact = (t) => String(t ?? "").split(password).join("***").replace(/"(secret|challenge|token)"\s*:\s*"[^"]*"/gi, '"$1":"***"');

function http(method, path, { body, cookie, ifMatch } = {}) {
  const url = new URL(path, args.api);
  const payload = body === undefined ? undefined : JSON.stringify(body);
  return new Promise((ok, fail) => {
    const req = request({
      method, host: url.hostname, port: url.port, path: url.pathname + url.search, ca: CA, rejectUnauthorized: true,
      headers: { accept: "application/json", "x-hasm-request": "1", ...(payload ? { "content-type": "application/json", "content-length": Buffer.byteLength(payload) } : {}), ...(cookie ? { cookie } : {}), ...(ifMatch !== undefined ? { "if-match": `"${ifMatch}"` } : {}) },
    }, (res) => {
      const chunks = [];
      res.on("data", (c) => chunks.push(c));
      res.on("end", () => {
        const text = Buffer.concat(chunks).toString("utf8");
        let json = null; try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
        ok({ status: res.statusCode ?? 0, json, text, etag: res.headers.etag, setCookie: (res.headers["set-cookie"] ?? []).map((c) => c.split(";")[0]) });
      });
    });
    req.on("error", fail);
    req.setTimeout(30_000, () => req.destroy(new Error(`timeout ${method} ${path}`)));
    if (payload) req.write(payload);
    req.end();
  });
}
const sessionCookie = (r) => r.setCookie.find((c) => c.startsWith("__Host-hasm_session="));
function expect(r, status, what) {
  const ok = Array.isArray(status) ? status.includes(r.status) : r.status === status;
  if (!ok) throw new Error(`${what}: expected HTTP ${status}, got ${r.status} (${redact(r.text).slice(0, 300)})`);
  return r;
}
const etagRevision = (r, fallback) => { const m = /"?(\d+)"?/.exec(r.etag ?? ""); return m ? m[1] : fallback; };

async function seed() {
  const state = {};
  const login = expect(await http("POST", "/api/v1/auth/login", { body: { login: args.login, password, client: "web" } }), 200, "login");
  let cookie = sessionCookie(login);
  if (!cookie) throw new Error("login gave no session");
  const begin = expect(await http("POST", "/api/v1/auth/mfa/enrol/begin", { cookie, body: { password, client: "web" } }), 200, "MFA enrol begin");
  state.totpSecret = begin.json.secret;
  const confirm = expect(await http("POST", "/api/v1/auth/mfa/enrol/confirm", { cookie, body: { code: await nextCode(state.totpSecret, TOTP_STEP_FILE), client: "web" } }), 200, "MFA enrol confirm");
  cookie = sessionCookie(confirm);
  if (!cookie) throw new Error("MFA confirmation gave no new session");
  const call = (m, p, body, ifMatch) => http(m, p, { cookie, body, ifMatch });
  expect(await call("POST", "/api/v1/session/company", { companyId: args.company }), 200, "select company");
  state.companyName = "Al Noor Trading Company";
  expect(await call("PUT", "/api/v1/company/profile", { nameAr: "شركة النور للتجارة", nameEn: state.companyName, legalName: state.companyName, countryCode: "SY" }, 0), 200, "company profile");
  expect(await call("PUT", "/api/v1/company/settings", { defaultLanguage: "en", dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: "UTC" }, 0), 200, "company settings");
  expect(await call("PUT", "/api/v1/company/currencies/SYP", { enabled: true, isBase: true }, 0), 200, "base currency SYP");
  expect(await call("POST", "/api/v1/company/accounts/apply-template", { template: "generic" }), 201, "chart template");
  const accounts = expect(await call("GET", "/api/v1/company/accounts"), 200, "accounts").json.accounts;
  const postable = accounts.filter((a) => a.postable && a.isActive !== false && !a.isGroup && a.currencyPolicy !== "specific");
  if (postable.length < 2) throw new Error("fewer than two postable accounts after the template");
  state.accountCount = accounts.length;
  expect(await call("POST", "/api/v1/company/fiscal-years", { name: "FY2026", startDate: "2026-01-01", periodType: "monthly" }), 201, "fiscal year 2026");
  const branches = expect(await call("GET", "/api/v1/company/branches"), 200, "branches").json;
  const list = branches.branches ?? branches;
  const main = list.find((b) => b.isMain) ?? list[0];
  const created = expect(await call("POST", "/api/v1/company/journal", { entryDate: "2026-03-10", description: "Upgrade rehearsal opening entry", branchId: main.id,
    lines: [{ accountId: postable[0].id, debit: 10000000 }, { accountId: postable[1].id, credit: 10000000 }] }), 201, "create journal");
  const id = created.json.entry.id;
  const submitted = expect(await call("POST", `/api/v1/company/journal/${id}/submit`, undefined, etagRevision(created, "1")), 200, "submit journal");
  const posted = expect(await call("POST", `/api/v1/company/journal/${id}/post`, undefined, etagRevision(submitted, "1")), 200, "post journal");
  if (posted.json.entry.status !== "posted") throw new Error(`journal status is ${posted.json.entry.status}, expected posted`);
  state.journalId = id; state.journalNumber = posted.json.entry.number; state.baseDebitTotal = posted.json.baseDebitTotal;
  state.fiscalYears = expect(await call("GET", "/api/v1/company/fiscal-years"), 200, "fiscal years").json;
  writeFileSync(args.state, JSON.stringify(state), { mode: 0o600 });
  console.log(`seeded: company '${state.companyName}', ${state.accountCount} accounts, journal ${state.journalNumber} posted (${state.baseDebitTotal})`);
}

async function verify() {
  if (!existsSync(args.state)) throw new Error("no state file: seed did not run");
  const state = JSON.parse(readFileSync(args.state, "utf8"));
  const login = expect(await http("POST", "/api/v1/auth/login", { body: { login: args.login, password, client: "web" } }), 200, "login after upgrade");
  let cookie = sessionCookie(login);
  if (login.json?.status === "mfa_required") {
    const v = expect(await http("POST", "/api/v1/auth/mfa/verify", { cookie, body: { challenge: login.json.challenge, code: await nextCode(state.totpSecret, TOTP_STEP_FILE), client: "web" } }), 200, "second factor after upgrade");
    cookie = sessionCookie(v) ?? cookie;
  }
  const call = (m, p, body) => http(m, p, { cookie, body });
  expect(await call("POST", "/api/v1/session/company", { companyId: args.company }), 200, "select company after upgrade");
  const profile = expect(await call("GET", "/api/v1/company/profile"), 200, "profile after upgrade").json;
  if (JSON.stringify(profile).indexOf(state.companyName) < 0) throw new Error("the company name is no longer present");
  const journal = expect(await call("GET", `/api/v1/company/journal/${state.journalId}`), 200, "journal after upgrade").json;
  if (journal.entry.status !== "posted" || journal.entry.number !== state.journalNumber || journal.baseDebitTotal !== state.baseDebitTotal) throw new Error("the posted journal changed");
  const accounts = expect(await call("GET", "/api/v1/company/accounts"), 200, "accounts after upgrade").json.accounts;
  if (accounts.length !== state.accountCount) throw new Error(`account count changed: ${accounts.length} vs ${state.accountCount}`);
  const years = expect(await call("GET", "/api/v1/company/fiscal-years"), 200, "fiscal years after upgrade").json;
  if (JSON.stringify(years) !== JSON.stringify(state.fiscalYears)) throw new Error("the fiscal years changed");
  console.log(`verified: company '${state.companyName}', journal ${journal.entry.number} still posted (${journal.baseDebitTotal}), ${accounts.length} accounts, fiscal years unchanged`);
}

try { if (mode === "seed") await seed(); else if (mode === "verify") await verify(); else { console.error("usage: seed|verify"); process.exit(2); } }
catch (e) { console.error(redact(e.message)); process.exit(1); }

#!/usr/bin/env node
"use strict";
// PERF baseline orchestrator (docs/PERF-BASELINE.md). Started by scripts/perf/run-baseline.sh INSIDE a private network namespace, next to a freshly created disposable PostgreSQL
// cluster that listens on 127.0.0.1:5433 only inside that namespace. Nothing here ever connects to port 5432. It is measurement tooling: no threshold, no verdict, no CI use.
//
// Stages (each prints its name): database (official Hasm.Admin tool) -> api (real Hasm.Api over loopback HTTP) -> company set-up through the real API (profile, chart template,
// currency, fiscal year, one warehouse (the Trial entitlement allows only one), inventory accounting, a maker and an approver user) -> seed (tools/loadtest `seed`) -> post the approved stock receipts (so the stock balance
// read has rows) -> perf (tools/loadtest `perf`, all read scenarios incl. stock balances) -> run (tools/loadtest `run`, which includes save-and-post of a journal entry).
// Results are written to HASM_PERF_OUT (default ./loadtest-results/baseline-<time>/), which is git-ignored.
const { spawn, spawnSync } = require("node:child_process");
const { randomBytes } = require("node:crypto");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");

const need = (n) => { const v = process.env[n]; if (!v) { console.error(`[perf] ${n} is required (run scripts/perf/run-baseline.sh)`); process.exit(2); } return v; };
const RUN = need("HASM_PERF_RUN_DIR"), ADMIN_DLL = need("HASM_PERF_ADMIN_DLL"), API_DLL = need("HASM_PERF_API_DLL");
const API_PORT = Number(process.env.HASM_PERF_API_PORT || 18453);
const API = `http://127.0.0.1:${API_PORT}`;
const OUT = path.resolve(process.env.HASM_PERF_OUT || path.join("loadtest-results", `baseline-${new Date().toISOString().replace(/[:.]/g, "-")}`));
const PROFILE = process.env.HASM_PERF_PROFILE || "baseline";
const PROFILES = {   // seed counts; `smoke` only proves the mechanics
  smoke: { items: 100, parties: 50, journals: 40, stockDocs: 20, iterations: 15, warmup: 3, runIterations: 20 },
  baseline: { items: 5000, parties: 2000, journals: 3000, stockDocs: 500, iterations: 100, warmup: 10, runIterations: 1000 },
  large: { items: 20000, parties: 10000, journals: 20000, stockDocs: 5000, iterations: 100, warmup: 10, runIterations: 200 },
};
const P = PROFILES[PROFILE];
if (!P) { console.error(`[perf] unknown profile ${PROFILE}; known: ${Object.keys(PROFILES).join(", ")}`); process.exit(2); }
const YEAR = 2026, CONCURRENCY = Number(process.env.HASM_PERF_SEED_CONCURRENCY || 4);

const secrets = new Set();
const secret = (v) => { if (v && v.length >= 6) secrets.add(v); return v; };
const redact = (t) => { let o = String(t); for (const s of secrets) o = o.split(s).join("[redacted]"); return o.replace(/(Password|Pwd)=[^;\s"']+/gi, "$1=[redacted]"); };
const log = (m) => console.log(`[perf] ${redact(m)}`);
const rnd = (n = 24) => randomBytes(n).toString("base64url");
const hex = (n = 16) => randomBytes(n).toString("hex");
const LOGS = path.join(RUN, "logs");
fs.mkdirSync(LOGS, { recursive: true, mode: 0o700 });
fs.mkdirSync(OUT, { recursive: true });

const PASS = ["PATH", "LANG", "LC_ALL", "TZ", "TMPDIR", "DOTNET_ROOT", "DOTNET_CLI_TELEMETRY_OPTOUT", "DOTNET_NOLOGO"];
const baseEnv = () => Object.fromEntries(PASS.filter((k) => process.env[k] !== undefined).map((k) => [k, process.env[k]]));
const children = [];

function connection(name) {
  const text = need(name); const get = (k) => new RegExp(`(?:^|;)\\s*${k}=([^;]*)`, "i").exec(text)?.[1];
  return { host: get("Host"), port: get("Port"), user: get("Username"), password: secret(get("Password")) };
}
function run(cmd, args, { env, input, name }) {
  const r = spawnSync(cmd, args, { env, input, encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });
  fs.writeFileSync(path.join(LOGS, `${name}.log`), redact(`$ ${cmd} ${args.map((a) => (a.length > 40 ? "..." : a)).join(" ")}\n${r.stdout}\n${r.stderr}\n`), { flag: "a", mode: 0o600 });
  return r;
}

async function http(method, url, { body, token, ifMatch } = {}) {
  const headers = { Accept: "application/json" };
  if (method !== "GET") headers["X-Hasm-Request"] = "1";
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (ifMatch !== undefined) headers["If-Match"] = `"${ifMatch}"`;
  if (token) headers.Authorization = `Bearer ${token}`;
  const res = await fetch(API + url, { method, headers, body: body === undefined ? undefined : JSON.stringify(body), signal: AbortSignal.timeout(60000) });
  const text = await res.text(); let json = null; try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
  const et = res.headers.get("etag");
  return { status: res.status, json, text, etag: et ? Number(et.replace(/"/g, "")) : null };
}
const must = (r, status, what) => { if (r.status !== status) throw new Error(`${what}: expected ${status}, got ${r.status} ${redact(r.text).slice(0, 300)}`); return r; };

async function stage(name, fn) { log(`stage ${name} ...`); const t = Date.now(); try { const r = await fn(); log(`stage ${name} ok (${Math.round((Date.now() - t) / 1000)} s)`); return r; } catch (e) { throw new Error(`stage ${name}: ${redact(e.message)}`); } }

function childNode(args, env, name) {   // runs a loadtest command, streams its stderr progress to the console, returns stdout
  return new Promise((ok, fail) => {
    const c = spawn(process.execPath, [path.join(__dirname, "loadtest.js"), ...args], { env, stdio: ["ignore", "pipe", "pipe"] });
    children.push(c);
    let out = ""; c.stdout.on("data", (d) => { out += d; process.stdout.write(redact(d)); });
    c.stderr.on("data", (d) => process.stderr.write(redact(d)));
    c.on("close", (code) => (code === 0 ? ok(out) : fail(new Error(`${name} exited with ${code}`))));
  });
}

async function main() {
  const loadAvgStart = os.loadavg();
  const pgAdmin = connection("HASM_TEST_PG_ADMIN_CONNECTION"), pgRole = connection("HASM_TEST_PG_ROLE_ADMIN_CONNECTION");
  if (pgAdmin.port !== "5433") throw new Error(`refused: the database port is ${pgAdmin.port}, only the isolated cluster on 5433 is accepted`);
  const S = { sysDb: "d" + hex(16), role: "hasm_perf_rt_" + hex(4), rolePw: secret(rnd()), admin: "perf.admin", adminPw: secret(rnd(18) + "-Aa1"),
    maker: "perf.maker", makerPw: secret(rnd(18) + "-Bb2"), approver: "perf.approver", approverPw: secret(rnd(18) + "-Cc3") };
  for (const d of ["credentials", "audit-keys", "audit-checkpoints", "enc-keys", "attachments", "imports"]) fs.mkdirSync(path.join(RUN, d), { recursive: true, mode: 0o700 });
  const hasmEnv = (extra = {}) => ({ ...baseEnv(), Hasm__Database__Host: pgAdmin.host, Hasm__Database__Port: pgAdmin.port, Hasm__Database__SystemDatabaseName: S.sysDb,
    Hasm__Database__Username: S.role, Hasm__Database__Password: S.rolePw, Hasm__Database__SslMode: "Disable", Hasm__Database__AllowInsecureTransport: "true",
    Hasm__Database__CompanyCredentialDirectory: path.join(RUN, "credentials"), Hasm__Audit__KeyDirectory: path.join(RUN, "audit-keys"), Hasm__Audit__ActiveKeyId: "perf-1",
    Hasm__Audit__CheckpointDirectory: path.join(RUN, "audit-checkpoints"), Hasm__Encryption__KeyDirectory: path.join(RUN, "enc-keys"), Hasm__Encryption__ActiveKeyId: "perf-1",
    Hasm__Attachments__StorageDirectory: path.join(RUN, "attachments"), Hasm__Imports__StorageDirectory: path.join(RUN, "imports"), Hasm__Auth__Pbkdf2Iterations: "100000", ...extra });
  const tool = (args, extra) => {
    const r = run("dotnet", [ADMIN_DLL, ...args], { env: hasmEnv({ Hasm__Database__AdminUsername: pgAdmin.user, Hasm__Database__AdminPassword: pgAdmin.password,
      Hasm__Database__RoleAdminUsername: pgRole.user, Hasm__Database__RoleAdminPassword: pgRole.password, ...extra }), name: "admin-tool" });
    if (r.status !== 0) throw new Error(`Hasm.Admin ${args[0]} failed (${r.status}): ${redact(r.stderr || r.stdout).slice(-400)}`);
    return r.stdout;
  };

  const companyId = await stage("database", async () => {
    const r = run("psql", ["-h", pgRole.host, "-p", pgRole.port, "-U", pgRole.user, "-d", "postgres", "-v", "ON_ERROR_STOP=1", "-X", "-q"], { env: { PATH: process.env.PATH, PGPASSWORD: pgRole.password },
      input: `CREATE ROLE ${S.role} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '${S.rolePw}';\n`, name: "psql" });
    if (r.status !== 0) throw new Error("could not create the runtime role");
    tool(["audit-keygen", "perf-1"]); tool(["encryption-keygen", "perf-1"]); tool(["init-system-db"]); tool(["grant-system-runtime"]);
    tool(["bootstrap-admin", S.admin, "Perf Administrator"], { HASM_BOOTSTRAP_ADMIN_PASSWORD: S.adminPw });
    const id = /([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/i.exec(tool(["register-company"]))?.[1];
    if (!id) throw new Error("register-company printed no company id");
    tool(["provision-company", id]); tool(["grant-company-runtime", id]); tool(["grant-company-admin", S.admin, id]);
    return id;
  });

  await stage("api", async () => {
    const fd = fs.openSync(path.join(LOGS, "api.log"), "a", 0o600);
    const c = spawn("dotnet", [API_DLL], { env: { ...hasmEnv(), ASPNETCORE_ENVIRONMENT: "Production", Kestrel__Endpoints__Http__Url: API, HOME: RUN, DOTNET_CLI_HOME: RUN },
      cwd: path.dirname(API_DLL), stdio: ["ignore", fd, fd] });
    children.push(c);
    const until = Date.now() + 90000;
    while (Date.now() < until) {
      if (c.exitCode !== null) throw new Error(`the API exited with ${c.exitCode} (see api.log)`);
      try { const r = await http("GET", "/api/v1/health"); if (r.status === 200 && r.json?.status === "healthy") return; } catch { /* not up yet */ }
      await new Promise((r) => setTimeout(r, 500));
    }
    throw new Error("the API did not become healthy within 90 s");
  });

  const T = {};   // sessions
  await stage("company set-up", async () => {
    const login = must(await http("POST", "/api/v1/auth/login", { body: { login: S.admin, password: S.adminPw, client: "desktop" } }), 200, "administrator login");
    const tk = login.json.token; if (!tk) throw new Error("no desktop token for the administrator (second factor required?)");
    const a = (m, u, b, i) => http(m, u, { body: b, token: tk, ifMatch: i });
    must(await a("POST", "/api/v1/session/company", { companyId }), 200, "select company");
    must(await a("PUT", "/api/v1/company/profile", { nameAr: "شركة قياس الأداء", nameEn: "Perf Baseline Co", legalName: "Perf Baseline Company", countryCode: "SA" }, 0), 200, "profile");
    must(await a("POST", "/api/v1/company/accounts/apply-template", { template: "generic" }), 201, "chart template");
    const st = must(await a("GET", "/api/v1/company/settings"), 200, "settings").json;
    if (!st.settings.timeZone) must(await a("PUT", "/api/v1/company/settings", { ...st.settings, timeZone: "UTC" }, st.revision), 200, "time zone");
    const cur = must(await a("GET", "/api/v1/company/currencies"), 200, "currencies").json;
    if (!cur.baseCurrencySelected) must(await a("PUT", "/api/v1/company/currencies/SAR", { enabled: true, isBase: true }, cur.currencies.find((c) => c.code === "SAR")?.revision ?? 0), 200, "base currency");
    must(await a("POST", "/api/v1/company/fiscal-years", { name: `FY${YEAR}`, startDate: `${YEAR}-01-01`, periodType: "monthly" }), 201, "fiscal year");
    const branches = must(await a("GET", "/api/v1/company/branches"), 200, "branches").json.branches; const branchId = (branches.find((b) => b.isMain) || branches[0]).id;
    for (const n of [1]) must(await a("POST", "/api/v1/company/warehouses", { code: `PERFW${n}`, branchId, nameEn: `Perf warehouse ${n}`, nameAr: `مستودع ${n}` }), 201, `warehouse ${n}`);
    must(await a("PUT", "/api/v1/company/inventory/settings", { defaultValuation: 2 }, 0), 200, "inventory default valuation (moving average)");
    const accounts = must(await a("GET", "/api/v1/company/accounts"), 200, "accounts").json.accounts;
    const pick = (type) => accounts.find((x) => x.type === type && !x.isGroup && x.isActive !== false && (x.currencyPolicy === undefined || ["base", "any"].includes(x.currencyPolicy)));
    const [inv, rc, ic] = [pick("asset"), pick("liability"), pick("expense")];
    if (!inv || !rc || !ic) throw new Error("the generic chart has no postable asset, liability and expense account");
    must(await a("PUT", "/api/v1/company/inventory/accounting", { defaultInventoryAccountId: inv.id, receiptCounterAccountId: rc.id, issueCounterAccountId: ic.id, groups: [], note: "perf baseline" }, 0), 200, "inventory accounting");
    const role = async (name, permissions) => must(await a("POST", "/api/v1/access/roles", { name, permissions }), 201, `role ${name}`).json.id;
    const user = async (login, displayName, password, roleId) => {
      const u = must(await a("POST", "/api/v1/admin/users", { login, displayName, password, isIdentityAdministrator: false }), 201, `user ${login}`).json;
      must(await a("POST", "/api/v1/access/members", { login }), 201, `member ${login}`);
      must(await a("POST", "/api/v1/access/assignments", { userId: u.user?.id ?? u.id, roleId, scope: "company" }), 201, `assignment ${login}`);
    };
    const makerRole = await role("Perf Maker", ["company.branches.view", "company.warehouses.view", "company.units.view", "company.units.create", "company.itemgroups.view", "company.itemgroups.create", "company.items.view", "company.items.create",
      "company.parties.view", "company.parties.create", "company.partyroles.view", "company.partyroles.configure", "company.accounts.view", "company.journal.view", "company.journal.create",
      "company.journal.update", "company.journal.submit", "company.journal.post", "company.stockdocs.view", "company.stockdocs.create", "company.stockdocs.update", "company.stockdocs.submit",
      "company.stockdocs.post", "company.stockbalance.view", "company.ledgerreports.view"]);
    const approverRole = await role("Perf Approver", ["company.stockdocs.view", "company.stockdocs.approve", "company.items.view", "company.accounts.view", "company.warehouses.view"]);
    await user(S.maker, "Perf Maker", S.makerPw, makerRole); await user(S.approver, "Perf Approver", S.approverPw, approverRole);
  });

  const lt = { ...baseEnv(), HASM_LOADTEST_DISPOSABLE: "this-installation-is-disposable", PGPORT: "5433", HASM_LT_LOGIN: S.maker, HASM_LT_PASSWORD: S.makerPw, HASM_LT_APPROVER_LOGIN: S.approver, HASM_LT_APPROVER_PASSWORD: S.approverPw };
  const common = ["--api", API, "--company", companyId, "--database-port", "5433", "--year", String(YEAR)];
  const counts = ["--items", String(P.items), "--parties", String(P.parties), "--journals", String(P.journals), "--stock-docs", String(P.stockDocs)];

  const seedStart = Date.now();
  const manifest = await stage("seed", () => childNode(["seed", ...common, ...counts, "--concurrency", String(CONCURRENCY)], lt, "seed"));
  const seedSeconds = Math.round((Date.now() - seedStart) / 1000);
  fs.writeFileSync(path.join(OUT, "seed-manifest.json"), manifest);

  const posted = await stage("post stock receipts", async () => {
    const login = must(await http("POST", "/api/v1/auth/login", { body: { login: S.maker, password: S.makerPw, client: "desktop" } }), 200, "maker login").json.token;
    must(await http("POST", "/api/v1/session/company", { body: { companyId }, token: login }), 200, "select company");
    let n = 0, failed = 0, offset = 0, total = Infinity; const docs = [];
    while (offset < total) {
      const r = must(await http("GET", `/api/v1/company/stock-documents?limit=200&offset=${offset}`, { token: login }), 200, "list documents").json; total = r.total;
      docs.push(...r.documents.filter((d) => d.docType === 1)); offset += r.documents.length; if (!r.documents.length) break;
    }
    docs.sort((x, y) => String(x.documentDate).localeCompare(String(y.documentDate)) || String(x.number).localeCompare(String(y.number)));   // back-dated stock posting is refused: post in date order, one at a time
    let next = 0;
    const worker = async () => {
      for (;;) {
        const d = docs[next++]; if (!d) return;
        const full = (await http("GET", `/api/v1/company/stock-documents/${d.id}`, { token: login })).json;
        const lines = (full.lines || []).map((l, i) => ({ lineNo: l.lineNo ?? i + 1, amount: 10 * Number(l.quantity) }));
        const r = await http("POST", `/api/v1/company/stock-documents/${d.id}/posting`, { token: login, ifMatch: (await http("GET", `/api/v1/company/stock-documents/${d.id}`, { token: login })).etag, body: { lines } });
        if (r.status >= 200 && r.status < 300) n++; else { failed++; if (failed <= 3) log(`posting ${d.id}: ${r.status} ${redact(r.text).slice(0, 160)}`); }
      }
    };
    await worker();
    return { receiptsFound: docs.length, posted: n, failed };
  });
  fs.writeFileSync(path.join(OUT, "stock-receipt-posting.json"), JSON.stringify(posted, null, 2));

  await stage("perf", () => childNode(["perf", ...common, "--iterations", String(P.iterations), "--warmup", String(P.warmup), "--out", path.join(OUT, "perf.json")], lt, "perf"));
  await stage("run (mixed scenarios incl. journal save+post)", () => childNode(["run", ...common, ...counts, "--iterations", String(P.runIterations), "--concurrency", "1", "--out", path.join(OUT, "run.json")], lt, "run"));

  const pg = run("psql", ["-h", pgAdmin.host, "-p", pgAdmin.port, "-U", pgAdmin.user, "-d", "postgres", "-X", "-A", "-t", "-c", "show server_version"], { env: { PATH: process.env.PATH, PGPASSWORD: pgAdmin.password }, name: "psql" });
  fs.writeFileSync(path.join(OUT, "environment.json"), JSON.stringify({ profile: PROFILE, counts: P, seedSeconds, stockReceiptPosting: posted, postgresServerVersion: (pg.stdout || "").trim(), databasePort: pgAdmin.port,
    loadAverage1m5m15m: { atStart: loadAvgStart, atEnd: os.loadavg(), note: "other processes shared this machine; a load above the CPU count inflates every timing" },
    host: { platform: os.platform(), arch: os.arch(), cpus: os.cpus().length, cpuModel: (os.cpus()[0] || {}).model, totalMemGb: Math.round(os.totalmem() / 2 ** 30), node: process.version },
    note: "API, PostgreSQL, load generator and seeding share one machine; PostgreSQL is a default-configured disposable test cluster." }, null, 2));
  log(`results in ${OUT}`);
}

const stopAll = () => { for (const c of children) { try { if (c.exitCode === null) c.kill("SIGTERM"); } catch { /* gone */ } } };
for (const s of ["SIGINT", "SIGTERM", "SIGHUP"]) process.on(s, () => { stopAll(); process.exit(130); });
main().then(() => { stopAll(); process.exit(0); }).catch((e) => { console.error(`[perf] FAILED: ${redact(e.message)}`); try { console.error(redact(fs.readFileSync(path.join(LOGS, "api.log"), "utf8").split("\n").slice(-15).join("\n"))); } catch { /* none */ } stopAll(); process.exit(1); });

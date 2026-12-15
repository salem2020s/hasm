// Full-stack E2E orchestrator (Browser -> React bundle -> HTTPS API -> ASP.NET Core -> PostgreSQL). Started by scripts/e2e-fullstack/run.sh.
//
// What it does, in order (each stage prints its name; a failing stage prints the redacted tail of the log that explains it and exits non-zero):
//   1. secrets            random passwords, database names and key ids for THIS run; kept in memory and in the owner-only run directory, never printed.
//   2. tls                an ephemeral local CA and a server certificate (SAN 127.0.0.1 / localhost); the CA is imported into a throw-away NSS database that Chromium reads
//                         (HOME=<run>/home), and is the only extra trust anchor of Node (NODE_EXTRA_CA_CERTS). No certificate check is disabled anywhere.
//   3. database           the least-privilege PostgreSQL runtime login (created with the CREATEROLE test account), then the OFFICIAL administrative tool (Hasm.Admin):
//                         audit-keygen, encryption-keygen, init-system-db, grant-system-runtime, bootstrap-admin, register-company, provision-company,
//                         grant-company-runtime, grant-company-admin. The company databases are created by the official migrations.
//   4. api                the real Hasm.Api (Kestrel, HTTPS, no administrative credential in its environment).
//   5. web                the production bundle (vite build) behind a small HTTPS static server.
//   6. seed               through the real API only, as the seeded administrator (password, then the authenticator enrolment of the supported procedure, then a MFA session):
//                         company profile and the approved generic chart-of-accounts template, a second user without any company access, and (E2E-005/006) the approver, dual-role and no-role users
//                         provisioned through the access API and the offline tool, the approver and dual-role users with their own enrolled authenticator. Their import-approver grant is a PRIVILEGED grant of the
//                         independent-approval framework (Phase 4.1 S4a): a second identity administrator is created once by the OQ-9 option A bootstrap (bootstrap-second-admin, the first administrator's TOTP, then the second
//                         administrator's own authenticator enrolment through the API), and every grant is an approval-request by one named administrator, an approval-approve by the OTHER, and grant-import-approver --approval.
//   7. playwright         the specs of e2e-fullstack/specs, with the state file that names the URLs and the throw-away credentials.
// Teardown always runs (API, static server). The PostgreSQL cluster and the run directory are removed by run.sh.
import { spawn, spawnSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { chmodSync, closeSync, existsSync, mkdirSync, openSync, readFileSync, readSync, statSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { request } from "node:https";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { nextCode } from "./totp.mjs";
import { permissionsSqlArray, validateFixturePermissions } from "./fixture-permissions.mjs";
import { startStaticServer } from "./static-server.mjs";

const HERE = dirname(fileURLToPath(import.meta.url));
const FRONTEND = resolve(HERE, "../..");
const need = (name) => { const v = process.env[name]; if (!v) { console.error(`[e2e] ${name} is required (run scripts/e2e-fullstack/run.sh)`); process.exit(2); } return v; };

const RUN = need("HASM_E2E_RUN_DIR");
const ADMIN_DLL = need("HASM_E2E_ADMIN_DLL");
const API_DLL = need("HASM_E2E_API_DLL");
const WEB_DIST = need("HASM_E2E_WEB_DIST");
const API_PORT = Number(process.env.HASM_E2E_API_PORT ?? 18443);
const WEB_PORT = Number(process.env.HASM_E2E_WEB_PORT ?? 18444);
const HOST = "127.0.0.1";
const API_URL = `https://${HOST}:${API_PORT}`;
const WEB_URL = `https://${HOST}:${WEB_PORT}`;
const LOGS = join(RUN, "logs");
const STATE_FILE = join(RUN, "state.json");
const TOTP_FILE = join(RUN, "totp-last-step");
const ARTIFACTS = process.env.HASM_E2E_ARTIFACT_DIR ?? join(RUN, "artifacts");

// ---------------------------------------------------------------- redaction: nothing secret reaches the console or a log tail
const secrets = new Set();
const secret = (value) => { if (value && value.length >= 6) secrets.add(value); return value; };
const redact = (text) => {
  let out = String(text);
  for (const s of secrets) out = out.split(s).join("[redacted]");
  return out.replace(/(Password|Pwd)=[^;\s"']+/gi, "$1=[redacted]").replace(/(__Host-hasm_session=)[^;\s"']+/g, "$1[redacted]");
};
const log = (msg) => console.log(`[e2e] ${redact(msg)}`);
const rnd = (bytes = 24) => randomBytes(bytes).toString("base64url");
const hex = (bytes = 16) => randomBytes(bytes).toString("hex");

class StageError extends Error { constructor(stage, message, logFile) { super(message); this.stage = stage; this.logFile = logFile; } }
function tail(file, lines = 40) {
  if (!file || !existsSync(file)) return "(no log)";
  const size = statSync(file).size, take = Math.min(size, 24_000), buf = Buffer.alloc(take);
  const fd = openSync(file, "r"); try { readSync(fd, buf, 0, take, size - take); } finally { closeSync(fd); }
  return redact(buf.toString("utf8").split("\n").slice(-lines).join("\n"));
}
async function stage(name, fn, logFile) {
  log(`stage ${name} ...`);
  try { const r = await fn(); log(`stage ${name} ok`); return r; }
  catch (e) { throw e instanceof StageError ? e : new StageError(name, e?.message ?? String(e), logFile); }
}

// ---------------------------------------------------------------- minimal environments (allow-list)
// The API, the browser and the test runner receive ONLY these variables from the parent environment (never HASM_TEST_PG_*, PG*, proxies or anything else that may hold an
// administrative credential). The administrative tool additionally receives its own explicit credentials (adminEnv below), and nothing else.
const PASS = ["PATH", "LANG", "LC_ALL", "LC_CTYPE", "TZ", "TMPDIR", "CI", "GITHUB_ACTIONS", "DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_CLI_TELEMETRY_OPTOUT", "DOTNET_NOLOGO",
  "DISPLAY", "XDG_RUNTIME_DIR", "E2E_CHANNEL", "HASM_E2E_REAL_HOME", "PLAYWRIGHT_BROWSERS_PATH"];
const baseEnv = () => Object.fromEntries(PASS.filter((k) => process.env[k] !== undefined).map((k) => [k, process.env[k]]));
// Names (case-insensitive) that must never appear in the environment of the API or of the browser/test runner.
const FORBIDDEN_NAME = /^(HASM_TEST_PG_|PG[A-Z]*$|HASM_BOOTSTRAP_|HASM__DATABASE__(ADMIN|ROLEADMIN))|ADMINPASSWORD|ROLEADMINPASSWORD|PASSWORD$/i;
const forbiddenIn = (env, values) => Object.entries(env).filter(([k, v]) => (FORBIDDEN_NAME.test(k) && !/^Hasm__Database__Password$/i.test(k)) || values.some((x) => x && String(v).includes(x))).map(([k]) => k);

// ---------------------------------------------------------------- child processes
const children = [];
let pwChild = null;
function run(cmd, args, { env, input, logName, cwd } = {}) {
  const logFile = join(LOGS, `${logName ?? "cmd"}.log`);
  const r = spawnSync(cmd, args, { env: env ?? baseEnv(), input, cwd, encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });
  const printed = /enrolment code[^:]*:\s*([A-Z2-7]{16})/i.exec(r.stdout ?? "");   // a one-time enrolment code printed by the admin tool is registered for redaction BEFORE the log is written
  if (printed) secret(printed[1]);
  writeFileSync(logFile, redact(`$ ${cmd} ${args.map((a) => (a.length > 40 ? "..." : a)).join(" ")}\n${r.stdout ?? ""}\n${r.stderr ?? ""}\n`), { flag: "a", mode: 0o600 });
  return { status: r.status, stdout: r.stdout ?? "", stderr: r.stderr ?? "", logFile };
}
function spawnLogged(cmd, args, { env, logName, cwd }) {
  const logFile = join(LOGS, `${logName}.log`);
  const fd = openSync(logFile, "a", 0o600);
  const child = spawn(cmd, args, { env, cwd, detached: true, stdio: ["ignore", fd, fd] });
  children.push(child);
  return { child, logFile };
}
const stopChildren = async () => {
  if (pwChild && pwChild.exitCode === null) { try { process.kill(-pwChild.pid, "SIGTERM"); } catch { /* already gone */ } children.push(pwChild); }
  for (const c of children) { try { if (c.exitCode === null) process.kill(-c.pid, "SIGTERM"); } catch { /* already gone */ } }
  const until = Date.now() + 10_000;
  while (children.some((c) => c.exitCode === null && c.signalCode === null) && Date.now() < until) await new Promise((r) => setTimeout(r, 200));
  for (const c of children) { try { if (c.exitCode === null && c.signalCode === null) process.kill(-c.pid, "SIGKILL"); } catch { /* already gone */ } }
};

// ---------------------------------------------------------------- HTTPS client that VERIFIES the certificate against the run's CA
let CA_PEM = "";
function http(method, path, { body, cookie, headers = {}, base = API_URL } = {}) {
  const url = new URL(path, base);
  const payload = body === undefined ? undefined : JSON.stringify(body);
  return new Promise((ok, fail) => {
    const req = request({ method, host: url.hostname, port: url.port, path: url.pathname + url.search, ca: CA_PEM, rejectUnauthorized: true,
      headers: { accept: "application/json", "x-hasm-request": "1", ...(payload ? { "content-type": "application/json", "content-length": Buffer.byteLength(payload) } : {}), ...(cookie ? { cookie } : {}), ...headers } }, (res) => {
      const chunks = [];
      res.on("data", (c) => chunks.push(c));
      res.on("end", () => {
        const text = Buffer.concat(chunks).toString("utf8");
        let json = null; try { json = text ? JSON.parse(text) : null; } catch { /* not JSON */ }
        const setCookie = (res.headers["set-cookie"] ?? []).map((c) => c.split(";")[0]);
        ok({ status: res.statusCode ?? 0, json, text, setCookie, headers: res.headers });
      });
    });
    req.on("error", fail);
    req.setTimeout(30_000, () => req.destroy(new Error(`timeout calling ${method} ${path}`)));
    if (payload) req.write(payload);
    req.end();
  });
}
const sessionCookie = (r) => r.setCookie.find((c) => c.startsWith("__Host-hasm_session="));
function expectStatus(r, status, what) {
  if (r.status !== status) throw new Error(`${what}: expected HTTP ${status}, got ${r.status} (${redact(r.text).slice(0, 300)})`);
  return r;
}

// ================================================================ main
let exitCode = 1;
let webServerRef = null;
let approvalBroker = null;   // the loopback approval broker of the fixture stage (audit 5.2 SA-01), closed after the specs
// SIGINT/SIGTERM/SIGHUP (run.sh forwards them): stop the API, the static server, Playwright and the browser (each in its own process group), then exit; run.sh then releases
// the capacity token and removes the cluster and the run directory. An interrupted run is never reported as passed.
let interrupting = false;
for (const [sig, code] of [["SIGINT", 130], ["SIGTERM", 143], ["SIGHUP", 129]]) {
  process.on(sig, () => {
    if (interrupting) return;
    interrupting = true;
    console.error(`[e2e] ${sig} received: stopping every child process`);
    try { webServerRef?.close(); } catch { /* ignore */ }
    try { approvalBroker?.close(); } catch { /* ignore */ }
    stopChildren().finally(() => process.exit(code));
  });
}
try {
  mkdirSync(LOGS, { recursive: true, mode: 0o700 });
  mkdirSync(ARTIFACTS, { recursive: true, mode: 0o700 });
  const connection = (name) => {
    const text = need(name);
    const get = (k) => new RegExp(`(?:^|;)\\s*${k}=([^;]*)`, "i").exec(text)?.[1];
    return { host: get("Host"), port: get("Port"), user: get("Username"), password: secret(get("Password")) };
  };
  const pgAdmin = connection("HASM_TEST_PG_ADMIN_CONNECTION");
  const pgRoleAdmin = connection("HASM_TEST_PG_ROLE_ADMIN_CONNECTION");
  if (!pgAdmin.host || !pgAdmin.port || !pgAdmin.user || !pgAdmin.password || !pgRoleAdmin.user || !pgRoleAdmin.password) throw new StageError("secrets", "the PostgreSQL connection variables are incomplete");

  // ---- 1. secrets
  const S = await stage("secrets", () => {
    const s = {
      sysDb: "d" + hex(16),
      runtimeRole: "hasm_e2e_rt_" + hex(4),
      runtimePassword: secret(rnd()),
      adminLogin: "e2e.admin",
      adminPassword: secret(rnd(18) + "-Aa1"),
      admin2Login: "e2e.admin2", admin2Password: secret(rnd(18) + "-Ff6"),
      viewerLogin: "e2e.viewer",
      viewerPassword: secret(rnd(18) + "-Bb2"),
      approverLogin: "e2e.approver", approverPassword: secret(rnd(18) + "-Cc3"),
      dualLogin: "e2e.dual", dualPassword: secret(rnd(18) + "-Dd4"),
      nobodyLogin: "e2e.nobody", nobodyPassword: secret(rnd(18) + "-Ee5"),
    };
    for (const d of ["credentials", "audit-keys", "audit-checkpoints", "enc-keys", "attachments", "imports", "tls", "home"]) mkdirSync(join(RUN, d), { recursive: true, mode: 0o700 });
    return s;
  });

  // ---- 2. tls
  const tls = await stage("tls", () => {
    const dir = join(RUN, "tls");
    const f = (n) => join(dir, n);
    const ossl = (args, input) => { const r = run("openssl", args, { input, logName: "openssl" }); if (r.status !== 0) throw new StageError("tls", `openssl ${args[0]} failed`, r.logFile); };
    ossl(["ecparam", "-name", "prime256v1", "-genkey", "-noout", "-out", f("ca.key")]);
    writeFileSync(f("ca.cnf"), "[req]\ndistinguished_name=dn\nprompt=no\nx509_extensions=v3\n[dn]\nCN=HASM E2E ephemeral CA\n[v3]\nbasicConstraints=critical,CA:TRUE,pathlen:0\nkeyUsage=critical,keyCertSign,cRLSign\nsubjectKeyIdentifier=hash\n");
    ossl(["req", "-x509", "-new", "-key", f("ca.key"), "-sha256", "-days", "2", "-config", f("ca.cnf"), "-out", f("ca.pem")]);
    ossl(["ecparam", "-name", "prime256v1", "-genkey", "-noout", "-out", f("server.key")]);
    writeFileSync(f("server.cnf"), "[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=127.0.0.1\n");
    ossl(["req", "-new", "-key", f("server.key"), "-config", f("server.cnf"), "-out", f("server.csr")]);
    writeFileSync(f("server.ext"), "basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=serverAuth\nsubjectAltName=IP:127.0.0.1,DNS:localhost\nsubjectKeyIdentifier=hash\nauthorityKeyIdentifier=keyid\n");
    ossl(["x509", "-req", "-in", f("server.csr"), "-CA", f("ca.pem"), "-CAkey", f("ca.key"), "-CAcreateserial", "-sha256", "-days", "2", "-extfile", f("server.ext"), "-out", f("server.pem")]);
    for (const n of ["ca.key", "server.key"]) chmodSync(f(n), 0o600);
    // Chromium (Linux) reads trust anchors from the NSS database of $HOME/.pki/nssdb: a private one, holding only this run's CA.
    const nss = join(RUN, "home", ".pki", "nssdb");
    mkdirSync(nss, { recursive: true, mode: 0o700 });
    const c1 = run("certutil", ["-d", `sql:${nss}`, "-N", "--empty-password"], { logName: "certutil" });
    const c2 = run("certutil", ["-d", `sql:${nss}`, "-A", "-n", "hasm-e2e-ca", "-t", "C,,", "-i", f("ca.pem")], { logName: "certutil" });
    if (c1.status !== 0 || c2.status !== 0) throw new StageError("tls", "certutil could not create the browser trust store (package libnss3-tools)", c2.logFile);
    CA_PEM = readFileSync(f("ca.pem"), "utf8");
    return { ca: f("ca.pem"), cert: f("server.pem"), key: f("server.key") };
  }, join(LOGS, "openssl.log"));

  // ---- 3. database (official administrative tool)
  const hasmEnv = (extra = {}) => ({
    ...baseEnv(),
    Hasm__Database__Host: pgAdmin.host, Hasm__Database__Port: pgAdmin.port, Hasm__Database__SystemDatabaseName: S.sysDb,
    Hasm__Database__Username: S.runtimeRole, Hasm__Database__Password: S.runtimePassword,
    Hasm__Database__SslMode: "Disable", Hasm__Database__AllowInsecureTransport: "true",       // disposable loopback server only (the test cluster has no TLS)
    Hasm__Database__CompanyCredentialDirectory: join(RUN, "credentials"),
    Hasm__Audit__KeyDirectory: join(RUN, "audit-keys"), Hasm__Audit__ActiveKeyId: "e2e-1", Hasm__Audit__CheckpointDirectory: join(RUN, "audit-checkpoints"),
    Hasm__Encryption__KeyDirectory: join(RUN, "enc-keys"), Hasm__Encryption__ActiveKeyId: "e2e-1",
    Hasm__Attachments__StorageDirectory: join(RUN, "attachments"),
    Hasm__Imports__StorageDirectory: join(RUN, "imports"),                                   // encrypted import files (E2E-005); absent => uploads answer 503 import_storage_not_configured
    Hasm__Auth__Pbkdf2Iterations: "100000",
    ...extra,
  });
  const adminEnv = (extra = {}) => hasmEnv({
    Hasm__Database__AdminUsername: pgAdmin.user, Hasm__Database__AdminPassword: pgAdmin.password,
    Hasm__Database__RoleAdminUsername: pgRoleAdmin.user, Hasm__Database__RoleAdminPassword: pgRoleAdmin.password, ...extra,
  });
  const tool = (args, extra) => {
    const r = run("dotnet", [ADMIN_DLL, ...args], { env: adminEnv(extra), logName: "admin-tool" });
    if (r.status !== 0) throw new StageError("database", `Hasm.Admin ${args[0]} failed with exit code ${r.status}`, r.logFile);
    return r.stdout;
  };

  const companies = await stage("database", () => {
    const psql = run("psql", ["-h", pgRoleAdmin.host, "-p", pgRoleAdmin.port, "-U", pgRoleAdmin.user, "-d", "postgres", "-v", "ON_ERROR_STOP=1", "-X", "-q"], {
      env: { PATH: process.env.PATH, PGPASSWORD: pgRoleAdmin.password },
      input: `CREATE ROLE ${S.runtimeRole} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '${S.runtimePassword}';\n`, logName: "psql" });
    if (psql.status !== 0) throw new StageError("database", "could not create the runtime login role", psql.logFile);
    tool(["audit-keygen", "e2e-1"]);
    tool(["encryption-keygen", "e2e-1"]);
    tool(["init-system-db"]);
    tool(["grant-system-runtime"]);
    tool(["bootstrap-admin", S.adminLogin, "E2E Administrator"], { HASM_BOOTSTRAP_ADMIN_PASSWORD: S.adminPassword });
    const make = () => {
      const id = /([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/i.exec(tool(["register-company"]))?.[1];
      if (!id) throw new StageError("database", "register-company printed no company id", join(LOGS, "admin-tool.log"));
      tool(["provision-company", id]);
      tool(["grant-company-runtime", id]);
      return id;
    };
    const a = make();
    const b = make();           // the company the seeded administrator is NOT a member of (E2E-003)
    tool(["grant-company-admin", S.adminLogin, a]);
    return { a, b };
  }, join(LOGS, "admin-tool.log"));

  // ---- 4. api
  await stage("api", async () => {
    const env = hasmEnv({
      HOME: join(RUN, "home"), DOTNET_CLI_HOME: join(RUN, "home"),
      ASPNETCORE_ENVIRONMENT: "Production", DOTNET_ENVIRONMENT: "Production",
      Kestrel__Endpoints__Https__Url: API_URL, Kestrel__Certificates__Default__Path: tls.cert, Kestrel__Certificates__Default__KeyPath: tls.key,
      Cors__AllowedOrigins__0: WEB_URL,
    });
    const bad = forbiddenIn(env, [pgAdmin.password, pgRoleAdmin.password]);
    if (bad.length) throw new StageError("api", `harness self-check: the API environment would contain administrative variables: ${bad.join(", ")}`);
    const { child, logFile } = spawnLogged("dotnet", [API_DLL], { env, logName: "api", cwd: dirname(API_DLL) });
    const until = Date.now() + 90_000;
    let last = "no answer yet";
    while (Date.now() < until) {
      if (child.exitCode !== null) throw new StageError("api", `the API process exited with code ${child.exitCode}`, logFile);
      try {
        const r = await http("GET", "/api/v1/health");
        if (r.status === 200 && r.json?.status === "healthy") {
          // Self-check of the RUNNING process (Linux): its real environment holds no administrative credential and no variable of the admin tool.
          const environ = readFileSync(`/proc/${child.pid}/environ`, "utf8").split("\0").filter(Boolean).map((kv) => [kv.slice(0, kv.indexOf("=")), kv.slice(kv.indexOf("=") + 1)]);
          const leaked = forbiddenIn(Object.fromEntries(environ), [pgAdmin.password, pgRoleAdmin.password]);
          if (leaked.length) throw new StageError("api", `harness self-check failed: the running API process has administrative variables: ${leaked.join(", ")}`, logFile);
          log(`self-check ok: the API process environment (${environ.length} variables) holds no administrative credential`);
          return;
        }
        last = `HTTP ${r.status}`;
      } catch (e) { if (e instanceof StageError) throw e; last = e.message; }
      await new Promise((r) => setTimeout(r, 500));
    }
    throw new StageError("api", `the API did not become healthy within 90 s (${last})`, logFile);
  }, join(LOGS, "api.log"));

  // ---- 5. web
  const webServer = await stage("web", async () => {
    if (!existsSync(join(WEB_DIST, "index.html"))) throw new Error("the production bundle is missing (run.sh builds it)");
    const server = await startStaticServer({ root: WEB_DIST, port: WEB_PORT, host: HOST, keyFile: tls.key, certFile: tls.cert });
    const r = await http("GET", "/", { base: WEB_URL, headers: { accept: "text/html" } });
    expectStatus(r, 200, "static bundle");
    webServerRef = server;
    return server;
  });

  // ---- 6. seed (real API only)
  const state = await stage("seed", async () => {
    // The supported procedure: password login, then the user enrols the authenticator themselves in their live session (password re-confirmed), then confirms with a code.
    const login = await http("POST", "/api/v1/auth/login", { body: { login: S.adminLogin, password: S.adminPassword, client: "web" } });
    expectStatus(login, 200, "administrator login");
    let cookie = sessionCookie(login);
    if (!cookie) throw new Error(`administrator login gave no session (${redact(login.text).slice(0, 200)})`);
    const begin = expectStatus(await http("POST", "/api/v1/auth/mfa/enrol/begin", { cookie, body: { password: S.adminPassword, client: "web" } }), 200, "MFA enrol begin");
    const totpSecret = secret(begin.json.secret);
    const confirm = expectStatus(await http("POST", "/api/v1/auth/mfa/enrol/confirm", { cookie, body: { code: await nextCode(totpSecret, TOTP_FILE), client: "web" } }), 200, "MFA enrol confirm");
    cookie = sessionCookie(confirm);
    if (!cookie) throw new Error("MFA enrolment confirmation gave no new session");
    const call = async (method, path, body, ifMatch) => http(method, path, { cookie, body, headers: ifMatch !== undefined ? { "if-match": `"${ifMatch}"` } : {} });

    expectStatus(await call("POST", "/api/v1/session/company", { companyId: companies.a }), 200, "select company A");
    expectStatus(await call("PUT", "/api/v1/company/profile", { nameAr: "شركة الاختبار الشامل", nameEn: "E2E Trading Co", legalName: "E2E Trading Company", countryCode: "SA" }, 0), 200, "company profile");
    const tpl = await call("POST", "/api/v1/company/accounts/apply-template", { template: "generic" });
    expectStatus(tpl, 201, "approved generic chart template");
    // second company: named so the list shows both; nothing else is seeded (the administrator has no access to it)
    const viewer = expectStatus(await call("POST", "/api/v1/admin/users", { login: S.viewerLogin, displayName: "E2E Viewer", password: S.viewerPassword, isIdentityAdministrator: false }), 201, "second user");
    const accounts = (await call("GET", "/api/v1/company/accounts")).json;

    // ---- E2E-005 / E2E-006 fixture: three more users, provisioned ONLY through supported procedures (no database write, no code change, no bypass of authentication, TOTP or RBAC):
    //   approver  member + preset role "Import Approver" (granted by the offline tool Hasm.Admin grant-import-approver, the only way to hold company.imports.approve) + the custom role
    //             "E2E Accounts Reader" (company.accounts.view, created and assigned by the company administrator through the access API: the approver must also be allowed to see the data it approves)
    //   dual      member + preset "Import Approver" + the custom role "E2E Import Operator" (can create, submit and apply too): the user the separation-of-duties rule is measured on
    //   nobody    member with NO role at all: the "unauthorized user"
    // approver and dual enrol their own authenticator through the supported API procedure (own live session, password re-confirmed), exactly like the administrator.
    const makeUser = async (login, displayName, password) => {
      const r = expectStatus(await call("POST", "/api/v1/admin/users", { login, displayName, password, isIdentityAdministrator: false }), 201, `user ${login}`);
      const id = r.json?.user?.id ?? r.json?.id ?? null;
      if (!id) throw new Error(`user ${login}: no id in the answer`);
      expectStatus(await call("POST", "/api/v1/access/members", { login }), 201, `membership ${login}`);
      return id;
    };
    const makeRole = async (name, permissions) => expectStatus(await call("POST", "/api/v1/access/roles", { name, permissions }), 201, `role ${name}`).json.id;
    const assign = async (userId, roleId) => expectStatus(await call("POST", "/api/v1/access/assignments", { userId, roleId, scope: "company" }), 201, "role assignment");
    const approverId = await makeUser(S.approverLogin, "E2E Import Approver", S.approverPassword);
    const dualId = await makeUser(S.dualLogin, "E2E Dual Role User", S.dualPassword);
    const nobodyId = await makeUser(S.nobodyLogin, "E2E No Role User", S.nobodyPassword);
    const readerRole = await makeRole("E2E Accounts Reader", ["company.accounts.view"]);
    const operatorRole = await makeRole("E2E Import Operator", ["company.imports.view", "company.imports.upload", "company.imports.submit", "company.imports.apply", "company.accounts.view", "company.accounts.create"]);
    await assign(approverId, readerRole);
    await assign(dualId, operatorRole);
    // The independent-approval framework (S4a): the second identity administrator exists once, through the OQ-9 option A bootstrap (the first administrator proves their authenticator; the new administrator must enrol their own).
    const admin2 = expectStatus(await call("POST", "/api/v1/admin/users", { login: S.admin2Login, displayName: "E2E Second Administrator", password: S.admin2Password, isIdentityAdministrator: false }), 201, "second administrator user");
    const bootstrapOut = tool(["bootstrap-second-admin", S.admin2Login, "--operator", S.adminLogin], { HASM_BOOTSTRAP_OPERATOR_MFA_CODE: await nextCode(totpSecret, TOTP_FILE) });
    const enrolmentCode = secret(/enrolment code[^:]*:\s*([A-Z2-7]{16})\s*$/im.exec(bootstrapOut)?.[1]);
    if (!enrolmentCode) throw new Error("bootstrap-second-admin printed no enrolment code");
    const admin2Login = expectStatus(await http("POST", "/api/v1/auth/login", { body: { login: S.admin2Login, password: S.admin2Password, client: "web" } }), 200, "second administrator login");
    if (admin2Login.json?.status !== "mfa_enrolment_required") throw new Error(`the second administrator must be asked to enrol (${admin2Login.json?.status})`);
    const admin2Begin = expectStatus(await http("POST", "/api/v1/auth/mfa/enrol/begin", { body: { challenge: admin2Login.json.challenge, enrolmentCode, client: "web" } }), 200, "second administrator MFA enrol begin");
    const admin2Totp = secret(admin2Begin.json.secret);
    const admin2File = `${TOTP_FILE}-admin2`;
    expectStatus(await http("POST", "/api/v1/auth/mfa/enrol/confirm", { body: { challenge: admin2Login.json.challenge, code: await nextCode(admin2Totp, admin2File), client: "web" } }), 200, "second administrator MFA enrol confirm");
    // audit 5.2 review H-1: the approver first SEES the request (approval-show prints it with its payload SHA-256) and approves with that full hash (--confirm-hash); the piped stdin of the harness cannot answer a prompt
    const approveAsSecond = async (requestId) => {
      const shown = tool(["approval-show", requestId]);
      const hash = /Payload SHA-256:\s+([0-9a-f]{64})\s*$/im.exec(shown)?.[1];
      if (!hash) throw new Error(`approval-show printed no payload hash for ${requestId}`);
      tool(["approval-approve", requestId, "--operator", S.admin2Login, "--confirm-hash", hash], { HASM_OPERATOR_MFA_CODE: await nextCode(admin2Totp, admin2File) });
    };
    // every privileged grant: request by one named administrator, approval by the OTHER, then the grant command consumes the approval
    const grantImportApprover = async (login) => {
      const filed = tool(["approval-request", login, companies.a, "--role", "import-approver", "--operator", S.adminLogin], { HASM_OPERATOR_MFA_CODE: await nextCode(totpSecret, TOTP_FILE) });
      const requestId = /([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/i.exec(filed)?.[1];
      if (!requestId) throw new Error(`approval-request for ${login} printed no request id`);
      await approveAsSecond(requestId);
      tool(["grant-import-approver", login, companies.a, "--approval", requestId]);
    };
    await grantImportApprover(S.approverLogin);
    await grantImportApprover(S.dualLogin);
    // Audit 5.2 SA-01 (D-574): a PRIVILEGED access change through the API (a role with a privileged permission, a privileged role assignment, ...) consumes an Approved request. A spec cannot run the
    // administrative tool (its environment carries no administrative credential, see the playwright stage self-check), so the harness offers a loopback-only APPROVAL BROKER: the spec names the change
    // (approval-request-access arguments, company A only), the broker files it as the first identity administrator and approves it as the SECOND (both prove their own TOTP), and returns the request id.
    // Nothing is approved that the spec did not name; the spec then performs exactly that change through the API with approvalRequestId. The token is per run and redacted.
    const brokerToken = secret(hex(24));
    const brokerKinds = new Set(["role-create", "role-permissions", "membership", "role-assignment", "mfa-policy-downgrade"]);
    let brokerQueue = Promise.resolve();
    const approveAccess = async (args) => {
      const filed = tool(["approval-request-access", ...args, "--operator", S.adminLogin], { HASM_OPERATOR_MFA_CODE: await nextCode(totpSecret, TOTP_FILE) });
      const requestId = /Approval request ([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/i.exec(filed)?.[1];
      if (!requestId) throw new Error("approval-request-access printed no request id");
      await approveAsSecond(requestId);
      return requestId;
    };
    approvalBroker = createServer((req, res) => {
      const answer = (status, body) => { res.writeHead(status, { "content-type": "application/json" }); res.end(JSON.stringify(body)); };
      if (req.method !== "POST" || !["/approve", "/seed-fixture-role-permissions"].includes(req.url) || req.headers["x-broker-token"] !== brokerToken) return answer(403, { error: "forbidden" });
      if (req.url === "/seed-fixture-role-permissions") {
        // TEST-ONLY fixture seeding (E2E-017). company.cheques.view / company.receivables.view are in NO preset (not even Company Administrator, fail-closed) and the API refuses to create or edit a role
        // with a permission its actor does not hold company-wide (cannot_grant_permission), so no API path can ever grant them. The harness - the disposable-database owner, never the API or the specs -
        // adds exactly these two codes to a NON-PRESET role of company A that the spec already created and assigned through the real API (so the assignment, scope epoch and membership are genuine).
        // No production guard, endpoint or permission is touched; the production runtime role stays unprivileged.
        let rawSeed = "";
        // Optional `permissions` (default: those two codes) must be a subset of the FIXED allowlist in harness/fixture-permissions.mjs; unknown codes answer 400 (V4 phases, docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md).
        req.on("data", (d) => { rawSeed += d; if (rawSeed.length > 1024) req.destroy(); });
        req.on("end", () => {
          let roleId, requested;
          try { const body = JSON.parse(rawSeed); roleId = body.roleId; requested = body.permissions; } catch { return answer(400, { error: "invalid_json" }); }
          if (typeof roleId !== "string" || !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(roleId)) return answer(400, { error: "invalid_request" });
          const codes = validateFixturePermissions(requested);
          if (!codes) return answer(400, { error: "invalid_permissions" });
          const sql = `WITH r AS (SELECT c_59b19fa5 AS id FROM t_359332ac WHERE c_59b19fa5 = '${roleId}' AND c_0f3f541d = '${companies.a}' AND c_65735af7 IS NULL),\n`
            + `ins AS (INSERT INTO t_3e3d4119 (c_0258a1a8, c_27be2f9e) SELECT r.id, p FROM r, unnest(${permissionsSqlArray(codes)}) AS p ON CONFLICT DO NOTHING RETURNING 1)\n`
            + `SELECT count(*) FROM r;\n`;
          const r = run("psql", ["-h", pgAdmin.host, "-p", pgAdmin.port, "-U", pgAdmin.user, "-d", S.sysDb, "-v", "ON_ERROR_STOP=1", "-X", "-q", "-t", "-A"], {
            env: { PATH: process.env.PATH, PGPASSWORD: pgAdmin.password }, input: sql, logName: "psql" });
          if (r.status !== 0) return answer(500, { error: "seed_failed" });
          return r.stdout.trim() === "1" ? answer(200, { seeded: true }) : answer(404, { error: "role_not_found" });
        });
        return;
      }
      let raw = "";
      req.on("data", (d) => { raw += d; if (raw.length > 8192) req.destroy(); });
      req.on("end", () => {
        let args;
        try { args = JSON.parse(raw).args; } catch { return answer(400, { error: "invalid_json" }); }
        if (!Array.isArray(args) || args.length < 4 || args.length > 20 || !args.every((a) => typeof a === "string" && a.length > 0 && a.length <= 600)
          || !brokerKinds.has(args[0]) || args[1] !== companies.a || args.includes("--operator")) return answer(400, { error: "invalid_request" });
        brokerQueue = brokerQueue.then(() => approveAccess(args)).then((id) => answer(200, { id }), (e) => answer(500, { error: redact(e?.message ?? e) }));
      });
    });
    await new Promise((ok) => approvalBroker.listen(0, HOST, ok));
    const enrol = async (login, password, file) => {
      const l = expectStatus(await http("POST", "/api/v1/auth/login", { body: { login, password, client: "web" } }), 200, `${login} login`);
      let c = sessionCookie(l);
      if (!c) throw new Error(`${login} login gave no session`);
      const b = expectStatus(await http("POST", "/api/v1/auth/mfa/enrol/begin", { cookie: c, body: { password, client: "web" } }), 200, `${login} MFA enrol begin`);
      const seed = secret(b.json.secret);
      const k = expectStatus(await http("POST", "/api/v1/auth/mfa/enrol/confirm", { cookie: c, body: { code: await nextCode(seed, file), client: "web" } }), 200, `${login} MFA enrol confirm`);
      if (!sessionCookie(k)) throw new Error(`${login} MFA enrolment gave no new session`);
      return seed;
    };
    const approverTotp = await enrol(S.approverLogin, S.approverPassword, `${TOTP_FILE}-approver`);
    const dualTotp = await enrol(S.dualLogin, S.dualPassword, `${TOTP_FILE}-dual`);
    const st = {
      webUrl: WEB_URL, apiUrl: API_URL, caFile: tls.ca, totpFile: TOTP_FILE,
      admin: { login: S.adminLogin, password: S.adminPassword, totpSecret },
      viewer: { login: S.viewerLogin, password: S.viewerPassword, id: viewer.json?.user?.id ?? viewer.json?.id ?? null },
      approver: { login: S.approverLogin, password: S.approverPassword, totpSecret: approverTotp, id: approverId },
      dual: { login: S.dualLogin, password: S.dualPassword, totpSecret: dualTotp, id: dualId },
      nobody: { login: S.nobodyLogin, password: S.nobodyPassword, id: nobodyId },
      companyA: { id: companies.a, nameEn: "E2E Trading Co", nameAr: "شركة الاختبار الشامل" },
      companyB: { id: companies.b },
      seededAccountCount: Array.isArray(accounts?.accounts) ? accounts.accounts.length : null,
      template: "generic",
      approvalBroker: { url: `http://${HOST}:${approvalBroker.address().port}`, token: brokerToken },
    };
    writeFileSync(STATE_FILE, JSON.stringify(st), { mode: 0o600 });
    return st;
  }, join(LOGS, "api.log"));

  // ---- 7. playwright
  exitCode = await stage("playwright", () => new Promise((ok, fail) => {
    const env = { ...baseEnv(), HOME: join(RUN, "home"), NODE_EXTRA_CA_CERTS: tls.ca, HASM_E2E_STATE_FILE: STATE_FILE, HASM_E2E_ARTIFACT_DIR: ARTIFACTS,
      PLAYWRIGHT_BROWSERS_PATH: process.env.PLAYWRIGHT_BROWSERS_PATH ?? join(process.env.HASM_E2E_REAL_HOME ?? process.env.HOME ?? "", ".cache", "ms-playwright"),
      NO_PROXY: "127.0.0.1,localhost", no_proxy: "127.0.0.1,localhost" };
    const bad = forbiddenIn(env, [pgAdmin.password, pgRoleAdmin.password]);
    if (bad.length) throw new StageError("playwright", `harness self-check: the browser/test environment would contain administrative variables: ${bad.join(", ")}`);
    const pw = spawn("npx", ["playwright", "test", "-c", "playwright.fullstack.config.ts", ...process.argv.slice(2)], { cwd: FRONTEND, env, detached: true, stdio: ["ignore", "pipe", "pipe"] });
    pwChild = pw;
    pw.stdout.on("data", (d) => process.stdout.write(redact(d)));
    pw.stderr.on("data", (d) => process.stderr.write(redact(d)));
    pw.on("error", fail);
    pw.on("close", (code) => ok(code ?? 1));
  }));
  webServer.close();
  approvalBroker?.close();
} catch (e) {
  const stageName = e instanceof StageError ? e.stage : "unexpected";
  console.error(`[e2e] FAILED in stage "${stageName}": ${redact(e?.message ?? e)}`);
  if (e instanceof StageError && e.logFile) console.error(`[e2e] last lines of ${e.logFile.replace(RUN, "<run>")}:\n${tail(e.logFile)}`);
  if (existsSync(join(LOGS, "api.log")) && stageName !== "api") console.error(`[e2e] last lines of the API log:\n${tail(join(LOGS, "api.log"), 15)}`);
  exitCode = 1;
} finally {
  try { approvalBroker?.close(); } catch { /* ignore */ }
  await stopChildren();
  if (exitCode !== 0) {
    // failure artifacts only: redacted copies of the logs (the API log is written by the child process, so it is redacted here)
    try {
      const out = join(ARTIFACTS, "logs");
      mkdirSync(out, { recursive: true, mode: 0o700 });
      for (const n of ["api.log", "admin-tool.log", "psql.log", "openssl.log", "certutil.log"]) if (existsSync(join(LOGS, n))) writeFileSync(join(out, n), redact(readFileSync(join(LOGS, n), "utf8")), { mode: 0o600 });
    } catch { /* best effort */ }
  }
}
process.exit(exitCode);

"use strict";
// Shared pieces of the stage 3 commands: argument parsing, the safety gate that runs BEFORE the first measured request, report writing with a secret scan.
const fs = require("fs");
const path = require("path");
const { Client } = require("../client");
const { assertDisposableTarget } = require("../guard");
const { assertLoadTestOnly } = require("../company");

function fail(code, msg) { const e = new Error(msg); e.code = code; return e; }

function parseArgs(argv) {
  const out = {};
  for (let i = 0; i < argv.length; i++) if (argv[i].startsWith("--")) { const k = argv[i].slice(2); out[k] = argv[i + 1] && !argv[i + 1].startsWith("--") ? argv[++i] : "true"; }
  return out;
}

function intArg(a, name, d, lo, hi) {
  const v = a[name]; if (v === undefined) return d;
  const n = Number(v); if (!Number.isInteger(n) || n < lo || n > hi) throw fail("bad_argument", `--${name} must be an integer from ${lo} to ${hi}`);
  return n;
}

/** Reads credentials ONLY from the environment. Returns null when absent. */
function credentials(env = process.env) { return env.HASM_LT_LOGIN && env.HASM_LT_PASSWORD ? { login: env.HASM_LT_LOGIN, password: env.HASM_LT_PASSWORD } : null; }

/**
 * The safety gate of every stage 3 command, in this order and BEFORE any measured request: required arguments, the stage 1 disposable-target guard,
 * the port 5432 refusal (also in the API address), credentials from the environment, bad options. Throws errors with code target_not_disposable / bad_argument.
 */
function gate({ a, env = process.env, readEnvironmentFile = (f) => JSON.parse(fs.readFileSync(f, "utf8")), validateOptions = () => {} }) {
  if (!a.api || !a.company) throw fail("bad_argument", "--api and --company are required");
  const envFile = a.environment ? readEnvironmentFile(a.environment) : null;
  assertDisposableTarget({ apiUrl: a.api, env, databasePort: a["database-port"], environmentFile: envFile });
  let u; try { u = new URL(a.api); } catch { /* reported by the guard */ }
  if (u && u.port === "5432") throw fail("target_not_disposable", "refused: port 5432 is never a target");
  const creds = credentials(env);
  if (!creds) throw fail("bad_argument", "set HASM_LT_LOGIN and HASM_LT_PASSWORD");
  validateOptions(a);
  return creds;
}

/** A factory of signed-in clients: one independent session per call. */
function clientFactoryFor(a, { login, password }, ClientClass = Client, fetchImpl) {
  return async () => { const c = new ClientClass({ baseUrl: a.api, ...(fetchImpl ? { fetchImpl } : {}) }); await c.login(login, password); await c.selectCompany(a.company); return c; };
}

/** The load-test-only company check (stage 1): refuses a company holding data that is not load-test data. Returns the measured counts. */
async function loadTestOnly(client) { return assertLoadTestOnly(client); }

/** Throws when any of the secrets appears in the text (a canary against leaking credentials or tokens into a report). */
function assertNoSecrets(text, secrets) {
  for (const s of secrets.filter((x) => x && String(x).length >= 4)) if (text.includes(String(s))) throw fail("secret_in_output", "refused to write output containing a secret value");
}

function writeReport({ dir, name, stamp, report, markdown, secrets = [] }) {
  const json = JSON.stringify(report, null, 2) + "\n";
  assertNoSecrets(json, secrets); assertNoSecrets(markdown, secrets);
  fs.mkdirSync(dir, { recursive: true });
  const files = { json: path.join(dir, `${name}-${stamp}.json`), md: path.join(dir, `${name}-${stamp}.md`) };
  fs.writeFileSync(files.json, json); fs.writeFileSync(files.md, markdown);
  return files;
}

const yearRange = (year) => ({ from: `${year}-01-01`, to: `${year}-12-31` });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

module.exports = { fail, parseArgs, intArg, credentials, gate, clientFactoryFor, loadTestOnly, assertNoSecrets, writeReport, yearRange, sleep };

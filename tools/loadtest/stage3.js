#!/usr/bin/env node
"use strict";
// HASM load-test harness, stage 3 (LW-M12 M-C): write mix, mixed workload, contention, step load, volume measurement, invariant checks and API bulk seeding.
// MEASUREMENT ONLY: no threshold, no verdict (OD-PERF). Writes only THROUGH THE REAL API into a disposable load-test company; never direct SQL; never port 5432.
//   node tools/loadtest/stage3.js <command> --api URL --company ID [options]
//   commands: volumes | invariants | writes | mixed | contention | step | endurance | growth | bulkseed
// Credentials only from the environment: HASM_LT_LOGIN, HASM_LT_PASSWORD (and HASM_LT_APPROVER_LOGIN / HASM_LT_APPROVER_PASSWORD where a second user approves).
// Safety order, BEFORE the first measured request: disposable acknowledgement, port 5432 refusal, https for a non-loopback host, bad options, load-test-only company.
// See docs/PERF-LOAD-STAGE3.md.
const cp = require("child_process");
const { Client } = require("./lib/client");
const { COMMANDS } = require("./lib/stage3/commands");
const { toMarkdown } = require("./lib/stage3/report");
const { parseArgs, gate, clientFactoryFor, loadTestOnly, writeReport, fail } = require("./lib/stage3/common");

const log = (m) => process.stderr.write(m + "\n");

/** Everything after the process-level guards. Injectable for tests (fetchImpl, env, writeFiles, clock). */
async function execute({ command, a, env = process.env, fetchImpl, ClientClass = Client, signal, clock, now = () => new Date(), commit = "unknown", onLog = log, writeFiles = true }) {
  const cmd = COMMANDS[command];
  if (!cmd) throw fail("bad_argument", `unknown command ${command || "(none)"}; one of: ${Object.keys(COMMANDS).join(", ")}`);
  const creds = gate({ a, env, validateOptions: (x) => cmd.validate(x) });
  const seed = a.seed ?? "hasm-loadtest-1"; const year = a.year === undefined ? 2026 : Number(a.year);
  const clientFactory = clientFactoryFor(a, creds, ClientClass, fetchImpl);
  const first = await clientFactory();
  const measured = await loadTestOnly(first);   // refuses a company holding data that is not load-test data, before anything is measured or written
  // an optional SECOND user (separation of duties: stock documents are approved by someone other than the maker), credentials from the environment only
  const approverCreds = env.HASM_LT_APPROVER_LOGIN && env.HASM_LT_APPROVER_PASSWORD ? { login: env.HASM_LT_APPROVER_LOGIN, password: env.HASM_LT_APPROVER_PASSWORD } : null;
  const approverFactory = approverCreds ? clientFactoryFor(a, approverCreds, ClientClass, fetchImpl) : null;
  const out = await cmd.run({ a, env, seed, year, first, measured, clientFactory, approverFactory, signal, clock, now, commit, onLog, creds });
  const markdown = toMarkdown(out.report, out.sections || []);
  let files = null;
  if (writeFiles) files = writeReport({ dir: a["out-dir"] || "loadtest-results", name: `stage3-${command}`, stamp: out.report.startedAtUtc.replace(/[:.]/g, "-"), report: out.report, markdown, secrets: [creds.password, creds.login, env.HASM_LT_APPROVER_PASSWORD, env.HASM_LT_APPROVER_LOGIN] });
  return { report: out.report, markdown, files };
}

async function main() {
  const command = process.argv[2]; const a = parseArgs(process.argv.slice(3));
  const controller = new AbortController(); const stop = () => controller.abort(); process.once("SIGINT", stop); process.once("SIGTERM", stop);
  let commit = "unknown"; try { commit = cp.execFileSync("git", ["rev-parse", "HEAD"], { cwd: __dirname, encoding: "utf8" }).trim(); } catch { /* not a git checkout */ }
  const r = await execute({ command, a, signal: controller.signal, commit });
  process.stdout.write(r.markdown + "\n");
  if (r.files) process.stdout.write(`report: ${r.files.json}\nsummary: ${r.files.md}\n`);
}
if (require.main === module) main().catch((e) => { log(e.message || String(e)); process.exit(e.code === "target_not_disposable" ? 3 : e.code === "bad_argument" ? 2 : 1); });
module.exports = { execute };

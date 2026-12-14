"use strict";
// Stage 3 report skeleton: JSON plus markdown, deterministic for the same inputs (clock, host facts and commit are INPUTS). Never a verdict, never a credential.
const { NO_THRESHOLD, hostFacts } = require("../soakreport");

const SCHEMA = "hasm-loadtest-stage3/1";

function baseReport({ command, commit = "unknown", seed, startedAtUtc, finishedAtUtc, environment = hostFacts(), volumes = null, validity = null, notVerified = [], extra = {} }) {
  return {
    schema: SCHEMA,
    note: `Measurement only. ${NO_THRESHOLD}. Every threshold is a PROPOSAL (OD-PERF); nothing here is a verdict.`,
    thresholdApplied: false,
    verdict: null,
    tool: { name: "hasm-loadtest", stage: 3, command, commit },
    environment, seed, startedAtUtc, finishedAtUtc,
    volumes, validity,
    ...extra,
    notVerified: [...notVerified, "NOT VERIFIED: any performance conclusion (no reference-hardware run was made by this tool)", `NOT VERIFIED: ${NO_THRESHOLD}`],
  };
}

const f = (v) => (v === null || v === undefined ? "-" : String(v));

function validityLines(v) {
  if (!v) return [];
  return ["## Run validity (reported flags, not a verdict)", "", `- all flags ok: ${v.valid}`, ...v.flags.map((x) => `- ${x.id}: ${x.status}${x.note ? " (" + x.note + ")" : ""}${x.violations ? " " + JSON.stringify(x.violations) : ""}`), ""];
}

function volumeLines(v) {
  if (!v) return [];
  const row = (k) => `- ${k}: ${v[k].count}${v[k].complete === false ? " (lower bound: " + v[k].error + ")" : ""}`;
  return ["## Volumes present (measured through the API at run start)", "", row("items"), row("parties"), row("journalEntries"), row("stockDocuments"), `- invoices: not readable (${v.invoices.reason})`, ""];
}

function toMarkdown(r, sections = []) {
  const e = r.environment || {};
  const L = [`# HASM load report (stage 3, ${r.tool.command})`, "", `**${NO_THRESHOLD}.** This report records measurements only; it gives no verdict.`, "",
    "## Environment", "", `- Host: ${f(e.platform)} ${f(e.arch)}, ${f(e.cpus)} CPUs, ${f(e.totalMemGb)} GB RAM; Node ${f(e.node)}`, `- Commit: ${r.tool.commit}; seed: ${r.seed}`, `- Started: ${r.startedAtUtc}; finished: ${r.finishedAtUtc}`, "",
    ...volumeLines(r.volumes), ...validityLines(r.validity), ...sections];
  L.push("## Not verified", "", ...r.notVerified.map((x) => `- ${x}`), "");
  return L.join("\n");
}

module.exports = { baseReport, toMarkdown, SCHEMA, volumeLines, validityLines };

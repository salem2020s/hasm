import { execFileSync } from "node:child_process";
import { readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { FRAGMENTS, OUT, type ManifestEntry } from "./capture";

const git = (...a: string[]): string => { try { return execFileSync("git", a, { encoding: "utf8" }).trim(); } catch { return ""; } };

/** Merges the per-screenshot fragments (written by parallel workers) into manifest.json, stamped with the git commit under test. */
export default function globalTeardown(): void {
  let files: string[] = [];
  try { files = readdirSync(FRAGMENTS).filter((f) => f.endsWith(".json")); } catch { return; }
  const entries = files.map((f) => JSON.parse(readFileSync(join(FRAGMENTS, f), "utf8")) as ManifestEntry)
    .sort((a, b) => (a.locale + a.viewport + a.screen + a.state).localeCompare(b.locale + b.viewport + b.screen + b.state));
  const sha = git("rev-parse", "HEAD");
  const dirty = git("status", "--porcelain", "--", ".", ":!qa-artifacts").length > 0;
  const manifest = { schema: 1, commit: sha, workingTreeDirty: dirty, generatedBy: "npm run qa:screens", mock: "e2e/mockApi.ts (synthetic data)", fixedClock: "2026-03-31T09:00:00Z", timezone: "UTC", count: entries.length, screenshots: entries.map((e) => ({ ...e, commit: sha })) };
  writeFileSync(join(OUT, "manifest.json"), JSON.stringify(manifest, null, 2) + "\n");
  rmSync(FRAGMENTS, { recursive: true, force: true });
  console.log(`qa:screens: ${entries.length} screenshots, manifest at ${join(OUT, "manifest.json")} (commit ${sha || "unknown"}${dirty ? ", working tree has uncommitted changes" : ""})`);
}

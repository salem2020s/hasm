import { execFileSync } from "node:child_process";
import { mkdirSync, rmSync } from "node:fs";
import { FRAGMENTS, OUT } from "./capture";

/** Clears the previous run and, on Linux, refuses to run without an Arabic-capable font (otherwise every Arabic screenshot would show empty boxes and the audit would be meaningless). */
export default function globalSetup(): void {
  rmSync(OUT, { recursive: true, force: true });
  mkdirSync(FRAGMENTS, { recursive: true });
  if (process.platform === "linux") {
    let ar = "";
    try { ar = execFileSync("fc-list", [":lang=ar", "family"], { encoding: "utf8" }).trim(); } catch { /* fontconfig missing: reported below */ }
    if (!ar) throw new Error("No Arabic-capable font found (fc-list :lang=ar is empty). Install one, e.g. `apt-get install -y fonts-noto-core fonts-dejavu-core fontconfig`, then re-run (docs/QA/SETUP.md).");
  }
}

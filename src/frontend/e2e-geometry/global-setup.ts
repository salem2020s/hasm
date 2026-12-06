import { execFileSync } from "node:child_process";
import { mkdirSync, rmSync } from "node:fs";
import { join } from "node:path";

/** Clears the previous screenshots and, on Linux, refuses to run without an Arabic-capable font (Arabic text metrics, and so every Arabic number, would otherwise come from a fallback font). */
export default function globalSetup(): void {
  const out = join(__dirname, "../qa-artifacts/geometry");
  rmSync(out, { recursive: true, force: true });
  mkdirSync(out, { recursive: true });
  if (process.platform === "linux") {
    let ar = "";
    try { ar = execFileSync("fc-list", [":lang=ar", "family"], { encoding: "utf8" }).trim(); } catch { /* fontconfig missing: reported below */ }
    if (!ar) throw new Error("No Arabic-capable font found (fc-list :lang=ar is empty). Install one, e.g. `apt-get install -y fonts-noto-core fonts-dejavu-core fontconfig`.");
  }
}

import { readFileSync } from "node:fs";
import { defineConfig, devices } from "@playwright/test";

// Full-stack E2E (Browser -> production bundle -> HTTPS API -> ASP.NET Core -> PostgreSQL). A SEPARATE category from the fast mocked suite (playwright.config.ts, e2e/):
// that suite keeps its own config, test directory and behaviour. This config is started only by scripts/e2e-fullstack/run.sh, which builds the bundle, provisions the
// disposable database through the official tools, starts the real API over HTTPS and writes the state file named by HASM_E2E_STATE_FILE. Nothing here mocks a response
// and the HTTPS certificate is verified for real: the run's ephemeral CA is trusted through the browser's NSS store (HOME=<run>/home) and NODE_EXTRA_CA_CERTS.
// There is deliberately NO ignoreHTTPSErrors and no certificate-related launch flag.
let webUrl = process.env.HASM_E2E_WEB_URL ?? "https://127.0.0.1:18444";
try { if (process.env.HASM_E2E_STATE_FILE) webUrl = JSON.parse(readFileSync(process.env.HASM_E2E_STATE_FILE, "utf8")).webUrl ?? webUrl; } catch { /* list mode without a run */ }
const artifacts = process.env.HASM_E2E_ARTIFACT_DIR ?? "e2e-fullstack-results";

export default defineConfig({
  testDir: "./e2e-fullstack/specs",
  // The database is shared and a TOTP code can be used once per 30 s step: scenarios run serially, in file order.
  workers: 1,
  fullyParallel: false,
  timeout: 120_000,
  expect: { timeout: 15_000 },
  retries: 0,
  forbidOnly: !!process.env.CI,
  captureGitInfo: { commit: false, diff: false },
  reporter: [["list"]],
  // Screenshots and traces ONLY for a failed test (throw-away credentials of the run may appear in a trace; they die with the run, see docs/E2E-FULLSTACK.md).
  outputDir: `${artifacts}/test-results`,
  use: {
    baseURL: webUrl,
    actionTimeout: 15_000,
    navigationTimeout: 30_000,
    ...devices["Desktop Chrome"],
    channel: process.env.E2E_CHANNEL ?? "chromium",
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
    video: "off",
  },
});

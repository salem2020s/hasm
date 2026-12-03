import { defineConfig, devices } from "@playwright/test";

// Visual QA screenshot run (`npm run qa:screens`). Provider-independent: it builds the production bundle, serves it with vite preview and drives it through the in-memory mock API
// (e2e/mockApi.ts, synthetic demonstration data only). No backend, no database, no secrets, no network beyond npm. Output: qa-artifacts/<locale>/<viewport>/<screen>--<state>.png + manifest.json
// (git-ignored; nothing it produces is an approved visual baseline). Determinism: fixed clock, UTC, en-US browser locale, reduced motion, animations and caret disabled, one device scale factor.
const { defaultBrowserType: _d, ...chrome } = devices["Desktop Chrome"]!;
export default defineConfig({
  testDir: "./e2e-qa",
  globalSetup: "./e2e-qa/global-setup.ts",
  globalTeardown: "./e2e-qa/global-teardown.ts",
  timeout: 90_000,
  retries: 0,
  captureGitInfo: { commit: false, diff: false },
  forbidOnly: !!process.env.CI,
  workers: Number(process.env.QA_WORKERS ?? 2),
  reporter: [["list"]],
  use: {
    baseURL: "http://127.0.0.1:4173", ...chrome, channel: process.env.E2E_CHANNEL ?? "chromium",
    contextOptions: { reducedMotion: "reduce" },
    launchOptions: process.env.QA_CHROMIUM_PATH ? { executablePath: process.env.QA_CHROMIUM_PATH } : {},
    locale: "en-US", timezoneId: "UTC", colorScheme: "light", deviceScaleFactor: 1,
  },
  webServer: {
    command: "npm run build && npm run preview -w @hasm/web -- --host 127.0.0.1 --port 4173 --strictPort",
    url: "http://127.0.0.1:4173",
    timeout: 240_000,
    reuseExistingServer: false,
    env: { VITE_API_BASE_URL: "http://127.0.0.1:9", VITE_E2E_WORKSPACE: "1", VITE_E2E_LOCATE: "1" },
  },
});

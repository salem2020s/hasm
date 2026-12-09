import { expect, test, signedInContext, API_HEADERS, apiUrl, apiContext } from "../support";

/**
 * E2E-011 backup fail-closed surface through the REAL API. Company backup exists ONLY as the offline operator tool (`Hasm.Admin backup-company`, `backup-run`, `backup-recovery-test`, key and
 * retention commands, Phase 4.3): the API exposes NO backup, restore, export-set or retention route. This scenario therefore asserts what the API can honestly show and nothing more: no backup or
 * restore route answers for the signed-in Company Administrator (every probe is 404 `not found`, never 2xx and never a 405 that would reveal a route), a request without a session gets the same 404 (a route that does not exist is not
 * authenticated first, so there is nothing to refuse), and no probe changed anything (the company answers as before). UNREACHABLE at e2e level, by design: taking a backup, its encryption/signing, verification and
 * restore. They need the administrative database credentials, which the harness hands only to the offline tool and never to the test runner or the API (docs/E2E-FULLSTACK.md); they stay covered
 * by the backend unit and integration suites (CompanyBackupService, BackupRun, RecoveryTest). Nothing is invented: no route is created or assumed.
 */
const PROBES = [
  "/api/v1/backup", "/api/v1/backups", "/api/v1/company/backup", "/api/v1/company/backups", "/api/v1/company/backup/status", "/api/v1/company/backup/preflight",
  "/api/v1/admin/backup", "/api/v1/admin/backups", "/api/v1/admin/restore", "/api/v1/company/restore", "/api/v1/company/export-set", "/api/v1/company/backup/retention",
];

test("E2E-011 no backup or restore route exists in the API (offline tool only): 404 without and with a session, nothing changes", async ({ context }) => {
  // ---- without a session: the same 404 (no route to authenticate), with and without a body
  const anon = await apiContext();
  for (const path of PROBES) {
    for (const method of ["GET", "POST"] as const) {
      const r = await anon.fetch(apiUrl(path), { method, headers: API_HEADERS, data: method === "POST" ? {} : undefined });
      expect(r.status(), `anonymous ${method} ${path}`).toBe(404);
    }
  }
  await anon.dispose();

  // ---- signed in as the Company Administrator: no route, whatever the method
  await signedInContext(context);
  const admin = context.request;
  const before = await (await admin.get(apiUrl("/api/v1/company/profile"))).text();
  for (const path of PROBES) {
    for (const method of ["GET", "POST", "PUT", "DELETE"] as const) {
      const r = await admin.fetch(apiUrl(path), { method, headers: API_HEADERS, data: method === "GET" || method === "DELETE" ? undefined : {} });
      expect(r.status(), `admin ${method} ${path}`).toBe(404);
    }
  }
  expect(await (await admin.get(apiUrl("/api/v1/company/profile"))).text(), "the probes changed nothing").toBe(before);
});

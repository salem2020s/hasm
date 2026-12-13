import type { Page } from "@playwright/test";
import { expect, state, test, signedInContext, openEnglish, go, E, API_HEADERS, apiUrl } from "../support";

/**
 * E2E-005 a complete NON-POSTING business-document workflow with an independent approver: the chart-of-accounts import (upload -> read -> map -> dry run -> submit -> approve -> apply).
 *
 * Why this workflow and not the commercial documents of Phase 3.13: production registers no commercial document type (GET .../commercial-documents/types is empty, see E2E-006), so no
 * commercial draft can be created, and the Commercial Approver role has no command in the offline tool Hasm.Admin (only AccessService has the method); the Import Approver does (grant-import-approver).
 *
 * Users (seeded by the harness through the supported procedures only): the administrator creates, submits and applies (it lacks company.imports.approve by design), `approver` holds the
 * preset Import Approver + a read role, `dual` holds the preset Import Approver AND may create/submit (so the separation-of-duties rule, not a missing permission, is what stops it),
 * `nobody` is a company member with no role. The whole flow is driven through the UI; the checks of state, events and absence of ledger/stock effects go through the real API.
 */
const csv = (tag: string) => `Code,English name,Type\n${tag}1,E2E Imported Asset ${tag},asset\n${tag}2,E2E Imported Liability ${tag},liability\n`;
const shared: { adminBatch?: string; dualBatch?: string; controlBatch?: string; revisionAtSubmit?: number; before?: { journalEntries: number } } = {};

/** The status badge of the OPEN batch (the list of batches has its own badges). */
const st = (p: Page) => p.getByTestId("imp-facts").getByTestId("imp-status");
const bodyOf = async (r: { json(): Promise<unknown> }) => (await r.json()) as Record<string, any>;
/**
 * The ledger as the API shows it (the journal list: 200 and empty). Stock is NOT probed: every stock endpoint is warehouse-scoped, the seed has no warehouse, and the Company Administrator
 * answers 403 on them (measured), so a stock read would prove nothing. A chart-of-accounts import writes no stock by construction (docs/E2E-FULLSTACK.md, gaps).
 */
async function effects(api: import("@playwright/test").APIRequestContext) {
  const r = await api.get(apiUrl("/api/v1/company/journal"));
  expect(r.status(), "the journal list answers").toBe(200);
  const journal = await bodyOf(r);
  expect(Array.isArray(journal.entries), "the journal list has its real shape").toBe(true);
  return { journalEntries: (journal.entries as unknown[]).length };
}
async function accountCodes(api: import("@playwright/test").APIRequestContext) {
  return ((await bodyOf(await api.get(apiUrl("/api/v1/company/accounts")))).accounts as { code: string }[]).map((a) => a.code);
}
async function validateThroughUi(page: Page, fileName: string, contents: string) {
  await openEnglish(page);
  await go(page, "#/company/imports");
  await expect(page.getByRole("heading", { name: E("imp.title"), level: 1 })).toBeVisible();
  await page.getByRole("button", { name: E("imp.new_title") }).click();
  await page.getByRole("button", { name: E("imp.stage.continue"), exact: true }).click();
  await page.getByLabel(new RegExp(`^${E("imp.file")}`)).and(page.locator("input[type=file]")).setInputFiles({ name: fileName, mimeType: "text/csv", buffer: Buffer.from(contents) });
  await page.getByRole("button", { name: E("imp.upload"), exact: true }).click();
  await expect(st(page)).toHaveText(E("imp.status.uploaded"));
  await page.getByTestId("imp-stage").click();
  await expect(st(page)).toHaveText(E("imp.status.staged"));
  await expect(page.getByTestId("imp-mapping")).toBeVisible();
  await page.getByTestId("imp-map-save").click();
  await expect(st(page)).toHaveText(E("imp.status.mapped"));
  await page.getByRole("button", { name: E("imp.validate_button") }).click();
  await expect(st(page)).toHaveText(E("imp.status.validated"));
}

/** Drive the batch to "submitted" and return its id from the API. */
async function submitThroughUi(page: Page, who: string, tag: string): Promise<string> {
  await validateThroughUi(page, `${tag}.csv`, csv(tag));
  await expect(page.getByTestId("imp-summary-operations")).toHaveText("2");                       // two accounts will be created: nothing invalid, nothing in conflict
  await page.getByRole("button", { name: E("imp.stage.continue"), exact: true }).click();
  await page.getByTestId("imp-submit").click();
  await expect(st(page)).toHaveText(E("imp.status.submitted"));
  const list = await bodyOf(await page.context().request.get(apiUrl("/api/v1/company/imports")));
  const mine = (list.imports as { id: string; fileName: string }[]).filter((b) => b.fileName === `${tag}.csv`);
  expect(mine, `${who}'s batch is listed once`).toHaveLength(1);
  return mine[0]!.id;
}

test.describe.configure({ mode: "serial" });

test("E2E-005a the administrator creates a chart-of-accounts import in the UI and submits it for approval; state and events are read back from the API", async ({ page, context }) => {
  await signedInContext(context);
  shared.before = await effects(context.request);
  shared.adminBatch = await submitThroughUi(page, "admin", "E2EA");
  const batch = await bodyOf(await context.request.get(apiUrl(`/api/v1/company/imports/${shared.adminBatch}`)));
  expect(batch.status).toBe("submitted");
  expect(batch.submittedBy).toBe(batch.createdBy);                                                  // the administrator is both creator and submitter: it can never approve this batch
  expect(batch.rowCount).toBe(2);
  shared.revisionAtSubmit = batch.revision as number;
  const events = (await bodyOf(await context.request.get(apiUrl(`/api/v1/company/imports/${shared.adminBatch}/events`)))).events as { kind: string; actorUserId: string }[];
  expect(events.map((e) => e.kind)).toEqual(["uploaded", "staged", "mapped", "validated", "submitted"]);
  expect(events.every((e) => e.actorUserId === batch.createdBy)).toBe(true);
  expect(await accountCodes(context.request)).not.toContain("E2EA1");                               // a submitted batch has changed no business data
  expect(await effects(context.request)).toEqual(shared.before);
});

test("E2E-005b the unauthorized user, the creator and the dual-role submitter are all refused, with exact statuses, and nothing changes", async ({ page, browser, context }) => {
  const id = shared.adminBatch!;
  const rev = shared.revisionAtSubmit!;
  const approve = (api: import("@playwright/test").APIRequestContext, batchId: string, revision: number | null) =>
    api.post(apiUrl(`/api/v1/company/imports/${batchId}/approve`), { headers: { ...API_HEADERS, ...(revision === null ? {} : { "if-match": `"${revision}"` }) }, data: { comment: null } });

  // (1) a company member with NO role: no menu entry, no data, no decision (UI and API)
  const nobody = await browser.newContext();
  const np = await nobody.newPage();
  await signedInContext(nobody, "nobody");
  await openEnglish(np);
  await expect(np.getByRole("menuitem", { name: E("nav.company"), exact: true }), "no company-management entry without any permission").toHaveCount(0);
  await go(np, "#/company/imports");
  await expect(np.getByText(E("error.forbidden")).first()).toBeVisible();
  for (const [what, r] of [["list", await nobody.request.get(apiUrl("/api/v1/company/imports"))], ["read", await nobody.request.get(apiUrl(`/api/v1/company/imports/${id}`))],
    ["approve", await approve(nobody.request, id, rev)]] as const) {
    expect(r.status(), `no-role user: ${what}`).toBe(403);
    expect(await r.json(), `no-role user: ${what}`).toEqual({ error: "forbidden" });
  }
  await nobody.close();

  // (2) the creator/submitter (the administrator) lacks the approve permission by design: the UI offers no decision and the API says forbidden
  await signedInContext(context);
  const adminApprove = await approve(context.request, id, rev);
  expect(adminApprove.status()).toBe(403);
  expect(await adminApprove.json()).toEqual({ error: "forbidden" });
  await openEnglish(page);
  await go(page, "#/company/imports");
  await page.getByTestId(`imp-row-${id}`).getByRole("button", { name: E("imp.open") }).click();
  await expect(st(page)).toHaveText(E("imp.status.submitted"));
  await expect(page.getByTestId("imp-approve")).toHaveCount(0);

  // (3) separation of duties. The API answers every refusal with the same 403 {"error":"forbidden"} (it never says WHY), so the cause is proved by a control: `dual` demonstrably holds the approval
  // permission and the right to see the data, is refused on a batch it created and submitted itself (UI and API), and in the same session is ALLOWED on a batch of the administrator.
  const dualCtx = await browser.newContext();
  const dp = await dualCtx.newPage();
  await signedInContext(dualCtx, "dual");
  const held = ((await bodyOf(await dualCtx.request.get(apiUrl("/api/v1/access/me")))).grants as { permissions: string[] }[]).flatMap((g) => g.permissions);
  expect(held).toEqual(expect.arrayContaining(["company.imports.approve", "company.imports.upload", "company.imports.submit", "company.accounts.view"]));
  shared.dualBatch = await submitThroughUi(dp, "dual", "E2EB");
  await expect(dp.getByTestId("imp-sod")).toHaveText(E("imp.sod_note"));                           // the UI explains instead of offering the decision
  await expect(dp.getByTestId("imp-approve")).toHaveCount(0);
  const dualBatch = await bodyOf(await dualCtx.request.get(apiUrl(`/api/v1/company/imports/${shared.dualBatch}`)));
  const sod = await approve(dualCtx.request, shared.dualBatch, dualBatch.revision as number);
  expect(sod.status()).toBe(403);
  expect(await sod.json()).toEqual({ error: "forbidden" });
  const after = await bodyOf(await dualCtx.request.get(apiUrl(`/api/v1/company/imports/${shared.dualBatch}`)));
  expect(after.status).toBe("submitted");                                                           // the refused decision changed nothing
  expect(after.revision).toBe(dualBatch.revision);
  expect((await bodyOf(await dualCtx.request.get(apiUrl(`/api/v1/company/imports/${shared.dualBatch}/decisions`)))).decisions).toEqual([]);
  // protocol errors of the real endpoint, on the administrator's batch (so only the protocol is at fault): missing If-Match -> 428, stale revision -> 412
  const missing = await approve(dualCtx.request, id, null);
  expect(missing.status()).toBe(428);
  expect(await missing.json()).toEqual({ error: "precondition_required" });
  const stale = await approve(dualCtx.request, id, rev - 1);
  expect(stale.status()).toBe(412);
  expect(await stale.json()).toMatchObject({ error: "revision_conflict" });
  // the control: the same user approves a batch of the administrator (created and submitted through the UI) in the UI: the permission works, the rule is about WHO created the batch
  shared.controlBatch = await submitThroughUi(page, "admin", "E2EC");
  await openEnglish(dp);
  await go(dp, "#/company/imports");
  await dp.getByTestId(`imp-row-${shared.controlBatch}`).getByRole("button", { name: E("imp.open") }).click();
  await expect(dp.getByTestId("imp-sod")).toHaveCount(0);
  await dp.getByTestId("imp-approve").click();
  await expect(st(dp)).toHaveText(E("imp.status.approved"));
  await dualCtx.close();
  expect(await accountCodes(context.request)).not.toContain("E2EB1");
  expect(await accountCodes(context.request)).not.toContain("E2EC1");                               // approving did not create the accounts
});

test("E2E-005c the independent approver approves in the UI; approval alone creates no account or ledger effect; the administrator then applies it", async ({ page, browser, context }) => {
  const id = shared.adminBatch!;
  const ap = await browser.newContext();
  const apPage = await ap.newPage();
  await signedInContext(ap, "approver");
  await openEnglish(apPage);
  const inbox = await ap.request.get(apiUrl("/api/v1/company/inbox?source=import"));
  expect(inbox.status()).toBe(200);
  expect((await inbox.json()).items).toEqual(expect.arrayContaining([expect.objectContaining({ id, source: "import", state: "pending" })]));
  await apPage.getByTestId("nc-trigger").click();
  const panel = apPage.getByTestId("nc-dialog");
  await panel.getByLabel(E("nc.source")).selectOption("import");
  await panel.getByTestId(`nc-approval-import-${id}`).getByRole("button", { name: E("nc.open") }).click();
  await expect(apPage).toHaveURL(new RegExp(`/company/imports/${id}$`));
  await expect(st(apPage)).toHaveText(E("imp.status.submitted"));
  await expect(apPage.getByTestId("imp-sod")).toHaveCount(0);
  await apPage.getByTestId("imp-approve").click();
  await expect(st(apPage)).toHaveText(E("imp.status.approved"));
  await expect(apPage.getByTestId("imp-decisions")).toContainText(E("imp.decision.approved"));
  // the import wizard is a modal dialog and inert-blocks the page behind it: the user closes it (header Close) before using the Notification Center
  await apPage.getByTestId("imp-wizard").getByRole("button", { name: E("common.close"), exact: true }).click();
  await expect(apPage.getByTestId("imp-wizard")).toHaveCount(0);
  await expect(apPage).toHaveURL(/#\/company\/imports$/);
  await apPage.getByTestId("nc-trigger").click();
  await panel.getByLabel(E("nc.source")).selectOption("import");
  await expect(panel.getByTestId("nc-list")).not.toHaveAttribute("aria-busy", "true");
  await expect(panel.getByTestId(`nc-approval-import-${id}`)).toHaveCount(0);
  await panel.getByRole("button", { name: E("common.close") }).click();

  await signedInContext(context);
  const batch = await bodyOf(await context.request.get(apiUrl(`/api/v1/company/imports/${id}`)));
  expect(batch.status).toBe("approved");
  const decisions = (await bodyOf(await context.request.get(apiUrl(`/api/v1/company/imports/${id}/decisions`)))).decisions as { approved: boolean; approver: string }[];
  expect(decisions).toHaveLength(1);
  expect(decisions[0]).toMatchObject({ approved: true, approver: state.approver.id, comment: null });
  const events = (await bodyOf(await context.request.get(apiUrl(`/api/v1/company/imports/${id}/events`)))).events as { kind: string; actorUserId: string }[];
  expect(events.map((e) => e.kind)).toEqual(["uploaded", "staged", "mapped", "validated", "submitted", "approved"]);
  const approved = events.find((e) => e.kind === "approved");
  expect(approved, "an approved event is recorded").toBeDefined();
  expect(approved!.actorUserId).not.toBe(batch.createdBy);                                          // by someone other than the creator/submitter
  expect(approved!.actorUserId).toBe(state.approver.id);                                            // and it is the seeded approver

  // the approver's role came from the supported offline delegation, which the access audit records without an actor user
  const audit = (await bodyOf(await context.request.get(apiUrl("/api/v1/access/audit?limit=200")))).entries as { event: string; targetUserId: string | null; actorUserId: string | null; detail: string | null }[];
  expect(audit.filter((e) => e.event === "RoleAssigned" && e.targetUserId === state.approver.id && e.actorUserId === null && /offline import approver delegation/.test(e.detail ?? ""))).toHaveLength(1);

  // approval alone has no business effect: no account, no journal entry
  expect(await accountCodes(context.request)).not.toContain("E2EA1");
  expect(await effects(context.request)).toEqual(shared.before);
  // a second decision by the same approver is refused by the real endpoint
  const again = await ap.request.post(apiUrl(`/api/v1/company/imports/${id}/approve`), { headers: { ...API_HEADERS, "if-match": `"${batch.revision}"` }, data: { comment: null } });
  expect(again.status()).toBe(409);                                                                  // the batch is no longer awaiting a decision
  expect(await again.json()).toEqual({ error: "batch_not_submitted" });
  await ap.close();

  // the administrator applies the approved batch through the UI: the two accounts appear; still no journal entry
  await openEnglish(page);
  await go(page, "#/company/imports");
  await page.getByTestId(`imp-row-${id}`).getByRole("button", { name: E("imp.open") }).click();
  await page.getByTestId("imp-apply").click();
  await page.getByTestId("imp-wizard").getByRole("dialog").getByRole("button", { name: E("imp.apply") }).click();
  await expect(st(page)).toHaveText(E("imp.status.applied"));
  const codes = await accountCodes(context.request);
  expect(codes).toContain("E2EA1");
  expect(codes).toContain("E2EA2");
  expect(await effects(context.request)).toEqual(shared.before);
});

test("E2E-005d the data error report shows a real validation issue and changes no business data", async ({ page, context }) => {
  await signedInContext(context);
  const before = await effects(context.request);
  await validateThroughUi(page, "E2E-ERROR.csv", "Code,English name,Type\n,Missing account code,asset\nE2EERR2,Valid row beside the issue,liability\n");
  await expect(page.getByTestId("imp-summary-invalid")).toHaveText("1");
  const rows = page.getByRole("tab", { name: E("imp.rows_title") });
  const queried = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return url.pathname.match(/^\/api\/v1\/company\/imports\/[^/]+\/rows$/) !== null && url.searchParams.get("status") === "3";
  });
  await rows.press("ArrowRight");
  expect((await queried).status()).toBe(200);
  const report = page.getByRole("tabpanel", { name: E("imp.error_report") });
  await expect(report.getByTestId("imp-rows").locator("tbody tr")).toHaveCount(1);
  await expect(report.getByText(E("imp.issue.required"))).toBeVisible();
  await expect(report.getByText("Valid row beside the issue")).toHaveCount(0);
  await expect(report.getByTestId("imp-decide")).toHaveCount(0);
  expect(await accountCodes(context.request)).not.toContain("E2EERR2");
  expect(await effects(context.request)).toEqual(before);
});

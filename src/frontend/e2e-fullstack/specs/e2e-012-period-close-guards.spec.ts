import { expect, test, signedInContext, signInApi, selectCompany, API_HEADERS, apiUrl, apiContext, state, createNextFiscalYear } from "../support";
import type { APIRequestContext } from "@playwright/test";

/**
 * E2E-012 fiscal period close and reopen guard paths through the REAL API (no mocked response). Supported routes only; company A, its own its own fiscal year, created contiguous BEFORE the earliest existing year (works alone and in any suite order; other scenarios leave documents pending in their own later years, which would block closing a period after them with `period_close_blocked`).
 * Walks the state machine open -> soft_closed -> open -> soft_closed -> final_closed and proves the refusals on the way: a missing If-Match is 428, a stale revision is 412 `revision_conflict`,
 * a repeated close, a reopen of an open period and a final close of an open period are 409 `invalid_period_state`, a company member without any role is refused 403 `forbidden`, the routine
 * reopen of a final-closed period is refused `invalid_period_state` (only the approval workflow can reopen it), a reopen request for an OPEN period is refused, a request for the final-closed one is
 * created pending and cannot be approved by its own requester (403); the period stays final_closed.
 */
const ifMatch = (rev: number | string) => ({ ...API_HEADERS, "if-match": `"${rev}"` });

async function ok(r: Awaited<ReturnType<APIRequestContext["get"]>>, what: string, status = 200) {
  expect(r.status(), `${what}: ${await r.text()}`).toBe(status);
  return r;
}

test("E2E-012 period close/reopen guards: state machine, missing/stale revision, no permission, final-closed stays closed, self-approval of a reopen request refused", async ({ context }) => {
  await signedInContext(context);
  const admin = context.request;
  const get = (p: string) => admin.get(apiUrl(p));
  const act = (id: string, action: string, rev: number | string) => admin.post(apiUrl(`/api/v1/company/fiscal-periods/${id}/${action}`), { headers: ifMatch(rev) });

  const settings = await (await ok(await get("/api/v1/company/settings"), "settings")).json();
  if (!settings.settings.timeZone) await ok(await admin.put(apiUrl("/api/v1/company/settings"), { headers: ifMatch(settings.revision), data: { ...settings.settings, timeZone: "UTC" } }), "set time zone");
  const cur = await (await ok(await get("/api/v1/company/currencies"), "currencies")).json();
  if (!cur.baseCurrencySelected) {
    const sar = (cur.currencies as { code: string; revision: number }[]).find((c) => c.code === "SAR");
    await ok(await admin.put(apiUrl("/api/v1/company/currencies/SAR"), { headers: ifMatch(sar?.revision ?? 0), data: { enabled: true, isBase: true } }), "set base currency");
  }
  const year = await createNextFiscalYear(admin, "FY-E2E-012", "2033-01-01", "before");
  const periods = year.periods;
  const jun = periods.find((p) => p.number === 6)!, jul = periods.find((p) => p.number === 7)!;
  expect([jun.status, jul.status]).toEqual(["open", "open"]);

  // ---- guards on an OPEN period
  const noHeader = await admin.post(apiUrl(`/api/v1/company/fiscal-periods/${jun.id}/soft-close`), { headers: API_HEADERS });
  expect(noHeader.status(), "If-Match is required").toBe(428);
  const stale = await act(jun.id, "soft-close", jun.revision + 7);
  expect(stale.status(), "a stale revision is refused").toBe(412);
  expect(await stale.json()).toMatchObject({ error: "revision_conflict", currentRevision: jun.revision });
  for (const action of ["reopen", "final-close"]) {
    const r = await act(jun.id, action, jun.revision);
    expect(r.status(), `${action} of an open period`).toBe(409);
    expect(await r.json()).toMatchObject({ error: "invalid_period_state" });
  }
  const openRequest = await admin.post(apiUrl(`/api/v1/company/fiscal-periods/${jun.id}/reopen-requests`), { headers: ifMatch(jun.revision), data: { reason: "E2E-012 nothing to reopen" } });
  expect(openRequest.status(), "an exceptional reopen request needs a final-closed period").toBe(409);
  expect(await openRequest.json()).toMatchObject({ error: "invalid_period_state" });

  // ---- a company member without any role may not close
  const nobody = await apiContext();
  await signInApi(nobody, "nobody");
  expect((await selectCompany(nobody, state.companyA.id)).status(), "nobody selects company A").toBe(200);
  const denied = await nobody.post(apiUrl(`/api/v1/company/fiscal-periods/${jun.id}/soft-close`), { headers: ifMatch(jun.revision) });
  expect(denied.status()).toBe(403);
  expect(await denied.json()).toMatchObject({ error: "forbidden" });
  await nobody.dispose();

  // ---- open -> soft_closed -> open (routine reopen) -> soft_closed; a repeated close is refused
  const soft1 = await (await ok(await act(jun.id, "soft-close", jun.revision), "soft-close")).json();
  expect(soft1.status).toBe("soft_closed");
  const repeat = await act(jun.id, "soft-close", soft1.revision);
  expect(repeat.status()).toBe(409);
  expect(await repeat.json()).toMatchObject({ error: "invalid_period_state" });
  const reopened = await (await ok(await act(jun.id, "reopen", soft1.revision), "routine reopen")).json();
  expect(reopened.status).toBe("open");
  const soft2 = await (await ok(await act(jun.id, "soft-close", reopened.revision), "soft-close again")).json();
  expect(soft2.status).toBe("soft_closed");

  // ---- soft_closed -> final_closed; the routine reopen is no longer possible, only the approval workflow
  const fin = await (await ok(await act(jun.id, "final-close", soft2.revision), "final close")).json();
  expect(fin.status).toBe("final_closed");
  const reopenFinal = await act(jun.id, "reopen", fin.revision);
  expect(reopenFinal.status(), "a final-closed period has no routine reopen").toBe(409);
  expect(await reopenFinal.json()).toMatchObject({ error: "invalid_period_state" });
  expect((await act(jun.id, "soft-close", fin.revision)).status()).toBe(409);

  const req = await (await ok(await admin.post(apiUrl(`/api/v1/company/fiscal-periods/${jun.id}/reopen-requests`), { headers: ifMatch(fin.revision), data: { reason: "E2E-012 exceptional reopen" } }), "reopen request", 201)).json();
  expect(req).toMatchObject({ target: "period", targetId: jun.id, status: "pending", mine: true, canApprove: false });
  const dup = await admin.post(apiUrl(`/api/v1/company/fiscal-periods/${jun.id}/reopen-requests`), { headers: ifMatch(fin.revision), data: { reason: "E2E-012 second request" } });
  expect(dup.status(), "one pending request per target").toBe(409);
  expect(await dup.json()).toMatchObject({ error: "reopen_request_pending" });
  const self = await admin.post(apiUrl(`/api/v1/company/fiscal-reopen-requests/${req.id}/approve`), { headers: ifMatch(req.revision) });
  // the approval permission is checked first: the Company Administrator preset does not hold `company.fiscalreopen.approve`, so the refusal is `forbidden` (the domain rule `self_approval_forbidden` is covered by backend tests)
  expect(self.status(), "the requester cannot approve their own request").toBe(403);
  expect(["forbidden", "self_approval_forbidden"]).toContain((await self.json()).error);
  const pending = (await (await ok(await get("/api/v1/company/fiscal-reopen-requests"), "list requests")).json()).requests as { id: string; status: string }[];
  expect(pending.find((r) => r.id === req.id)?.status, "the request stays pending").toBe("pending");

  // ---- nothing changed: June is still final_closed, July (never touched) is still open
  const after = (await (await ok(await get(`/api/v1/company/fiscal-years/${year.id}`), "read year")).json()).periods as { id: string; number: number; status: string }[];
  expect(after.find((p) => p.number === 6)!.status).toBe("final_closed");
  expect(after.find((p) => p.number === 7)!.status).toBe("open");
});

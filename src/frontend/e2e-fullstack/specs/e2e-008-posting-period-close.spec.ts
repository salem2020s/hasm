import { expect, test, signedInContext, API_HEADERS, apiUrl, apiContext, state } from "../support";
import type { APIRequestContext } from "@playwright/test";

/**
 * E2E-008 journal posting and period soft-close through the REAL API (no mocked response). A ledger user WITHOUT the soft-closed-posting permission posts an entry, the period is soft-closed by
 * the administrator, and a later posting into that closed period is refused with the documented code `fiscal_period_soft_closed` (HTTP 409); the posted entry is unchanged and the refused
 * entry stays unposted. Supported routes only (company settings, currencies, fiscal years and periods, journal); the poster is created through the access API (own role, own user), nothing
 * is written to the database and no existing user or role of the other scenarios is touched. Company A is the seeded company; its fiscal year 2031 is created here (a year no other scenario uses).
 */
const YEAR_START = "2031-01-01";
const POSTER = { login: "e2e.poster", password: "E2e-Poster-Pw-2031!x", name: "E2E Journal Poster" };

const ifMatch = (rev: number | string) => ({ ...API_HEADERS, "if-match": `"${rev}"` });
const revOf = (r: { headers(): Record<string, string> }) => Number((r.headers()["etag"] ?? "").replace(/"/g, ""));

async function ok(r: Awaited<ReturnType<APIRequestContext["get"]>>, what: string, status = 200) {
  expect(r.status(), `${what}: ${await r.text()}`).toBe(status);
  return r;
}

test("E2E-008 a posted journal entry survives a soft-close; a later posting into the closed period is refused (fiscal_period_soft_closed)", async ({ context }) => {
  await signedInContext(context);
  const admin = context.request;
  const get = (p: string) => admin.get(apiUrl(p));

  // ---- fixture, supported routes only: business time zone, base currency, fiscal year (monthly), a poster role and user
  const settings = await (await ok(await get("/api/v1/company/settings"), "settings")).json();
  if (!settings.settings.timeZone) {
    await ok(await admin.put(apiUrl("/api/v1/company/settings"), { headers: ifMatch(settings.revision), data: { ...settings.settings, timeZone: "UTC" } }), "set time zone");
  }
  const cur = await (await ok(await get("/api/v1/company/currencies"), "currencies")).json();
  if (!cur.baseCurrencySelected) {
    const sar = (cur.currencies as { code: string; revision: number }[]).find((c) => c.code === "SAR");
    await ok(await admin.put(apiUrl("/api/v1/company/currencies/SAR"), { headers: ifMatch(sar?.revision ?? 0), data: { enabled: true, isBase: true } }), "set base currency");
  }
  const created = await ok(await admin.post(apiUrl("/api/v1/company/fiscal-years"), { headers: API_HEADERS, data: { name: "FY2031", startDate: YEAR_START, periodType: "monthly" } }), "create fiscal year", 201);
  const year = await created.json();
  const periods = year.periods as { id: string; number: number; startDate: string; endDate: string; status: string; revision: number }[];
  expect(periods).toHaveLength(12);
  const mar = periods.find((p) => p.number === 3)!;
  expect(mar).toMatchObject({ startDate: "2031-03-01", endDate: "2031-03-31", status: "open" });

  const accounts = (await (await get("/api/v1/company/accounts")).json()).accounts as { id: string; type: string; isGroup: boolean; isActive?: boolean; currencyPolicy?: string }[];
  const postable = (type: string) => accounts.find((a) => a.type === type && !a.isGroup && a.isActive !== false && (a.currencyPolicy === undefined || ["base", "any"].includes(a.currencyPolicy)));
  const debit = postable("asset"), credit = postable("revenue");
  expect(debit && credit, "the generic chart offers a postable asset and revenue account").toBeTruthy();

  const branches = (await (await ok(await get("/api/v1/company/branches"), "branches")).json()).branches as { id: string; isMain: boolean }[];
  const branchId = (branches.find((b) => b.isMain) ?? branches[0])!.id;

  const roleId = (await (await ok(await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: "E2E Journal Poster", permissions: ["company.journal.view", "company.journal.create", "company.journal.update", "company.journal.submit", "company.journal.post", "company.accounts.view", "company.fiscalyears.view"] } }), "poster role", 201)).json()).id as string;
  // the refusal below must be attributable to the period, not to a permission: read the role back and prove the soft-closed-posting code is absent while posting itself is held
  const roles = (await (await ok(await get("/api/v1/access/roles"), "roles")).json()).roles as { id: string; permissions: string[] }[];
  const held = roles.find((r) => r.id === roleId)?.permissions ?? [];
  expect(held, "the poster role may post").toContain("company.journal.post");
  expect(held, "the poster role lacks the soft-closed posting permission").not.toContain("company.journalsoftclosed.post");
  const userBody = (await (await ok(await admin.post(apiUrl("/api/v1/admin/users"), { headers: API_HEADERS, data: { login: POSTER.login, displayName: POSTER.name, password: POSTER.password, isIdentityAdministrator: false } }), "poster user", 201)).json());
  const userId = (userBody.user?.id ?? userBody.id) as string | undefined;
  expect(userId, "poster user id").toBeTruthy();
  await ok(await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login: POSTER.login } }), "poster membership", 201);
  await ok(await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: { userId, roleId, scope: "company" } }), "poster role assignment", 201);

  // ---- the poster signs in through the real API (own cookie jar) and drafts, submits and posts entry A (March 2031, open period)
  const poster = await apiContext();
  const creds = { login: POSTER.login, password: POSTER.password };
  const login = await poster.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { ...creds, client: "web" } });
  expect(login.status(), "poster password step").toBe(200);
  expect((await poster.post(apiUrl("/api/v1/session/company"), { headers: API_HEADERS, data: { companyId: state.companyA.id } })).status(), "poster selects company A").toBe(200);
  const input = (date: string, amount: string, text: string) => ({ entryDate: date, description: text, branchId, lines: [{ accountId: debit!.id, debit: amount }, { accountId: credit!.id, credit: amount }] });
  const draftSubmitted = async (date: string, amount: string, text: string) => {
    const d = await ok(await poster.post(apiUrl("/api/v1/company/journal"), { headers: API_HEADERS, data: input(date, amount, text) }), `create ${text}`, 201);
    const sub = await ok(await poster.post(apiUrl(`/api/v1/company/journal/${(await d.json()).entry.id}/submit`), { headers: ifMatch(revOf(d)) }), `submit ${text}`);
    return { id: (await sub.json()).entry.id as string, revision: revOf(sub) };
  };
  const a = await draftSubmitted("2031-03-10", "125.0000", "E2E-008 entry A");
  const postedA = await (await ok(await poster.post(apiUrl(`/api/v1/company/journal/${a.id}/post`), { headers: ifMatch(a.revision) }), "post A")).json();
  expect(postedA.entry).toMatchObject({ status: "posted", baseTotal: "125.0000", postedInSoftClosedPeriod: false, periodId: mar.id });
  expect(postedA.entry.number, "an official number was assigned").toBeTruthy();
  expect(postedA.balanced).toBe(true);

  // ---- the administrator soft-closes March; it is then reported as soft_closed
  const closed = await (await ok(await admin.post(apiUrl(`/api/v1/company/fiscal-periods/${mar.id}/soft-close`), { headers: ifMatch(mar.revision) }), "soft-close March")).json();
  expect(closed.status).toBe("soft_closed");

  // ---- entry B is dated inside the now soft-closed period (an entry still pending in the period would have blocked the close itself, period_close_blocked): posting it is refused with the
  //      documented code, consumes no number and changes nothing
  const b = await draftSubmitted("2031-03-20", "40.0000", "E2E-008 entry B");
  const refused = await poster.post(apiUrl(`/api/v1/company/journal/${b.id}/post`), { headers: ifMatch(b.revision) });
  expect(refused.status(), "refused with a conflict").toBe(409);
  expect(await refused.json()).toMatchObject({ error: "fiscal_period_soft_closed" });
  const bAfter = await (await ok(await poster.get(apiUrl(`/api/v1/company/journal/${b.id}`)), "read B")).json();
  expect(bAfter.entry.status, "B is not posted").toBe("approved");
  expect(bAfter.entry.number, "B has no official number").toBeFalsy();

  // ---- the posted entry A is exactly as before (status, number, totals, revision)
  const aAfter = await (await ok(await poster.get(apiUrl(`/api/v1/company/journal/${a.id}`)), "read A")).json();
  expect(aAfter.entry).toMatchObject({ status: "posted", number: postedA.entry.number, baseTotal: "125.0000", revision: postedA.entry.revision, postedAtUtc: postedA.entry.postedAtUtc });
  expect(aAfter.lines.map((l: { debit: string; credit: string }) => `${l.debit}/${l.credit}`)).toEqual(postedA.lines.map((l: { debit: string; credit: string }) => `${l.debit}/${l.credit}`));
  await poster.dispose();
});
